<#
.SYNOPSIS
    Resolves every metadata reference in the model against the Dynamics 365 application.

.DESCRIPTION
    The pull-request workflow can only check the repository itself. This script checks the things
    that need the application to be present, and which the X++ compiler would otherwise report one
    at a time:

      * every fieldNum / fieldStr pair, including inherited fields, map fields and fields added by
        table extensions in any model
      * every EnumName::Value pair, including values added by enum extensions
      * every method on a [ExtensionOf] class, which must match a method on the target
      * every tableMethodStr / methodStr / staticMethodStr pair
      * methods chained off a static call, which resolve against the DECLARED return type

    Kernel types such as FormObjectSet have no XML metadata, so the chained-call check cannot cover
    them. The known pitfall there - chaining FormDataSource members off
    FormDataUtil::getFormDataSource - is checked by validate-model.sh instead.

    Run it before committing. It takes a couple of minutes on the first run because it indexes the
    application metadata.

.PARAMETER PackagesPath
    The PackagesLocalDirectory of the development environment. Defaults to the one containing this
    repository.

.EXAMPLE
    pwsh .github/scripts/validate-references.ps1
#>
[CmdletBinding()]
param(
    [string] $PackagesPath,
    [string] $ModelPath
)

$ErrorActionPreference = 'Stop'

# .github\scripts -> .github -> repository root -> PackagesLocalDirectory
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $ModelPath)    { $ModelPath    = Join-Path $repoRoot 'AAX Warehouse Dimension Link' }
if (-not $PackagesPath) { $PackagesPath = Split-Path -Parent $repoRoot }

if (-not (Test-Path $ModelPath))    { throw "Model not found at $ModelPath" }
if (-not (Test-Path $PackagesPath)) { throw "PackagesLocalDirectory not found at $PackagesPath" }

Write-Host "Model    : $ModelPath"
Write-Host "Packages : $PackagesPath"
Write-Host 'Indexing application metadata...'

$tableFile = @{}; $mapFile = @{}; $classFile = @{}; $formFile = @{}
$extFiles  = @{}; $enumFiles = @{}

Get-ChildItem -Path $PackagesPath -Filter *.xml -Recurse -File -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -notlike '*\XppMetadata\*' -and $_.FullName -notlike '*\bin\*' } |
    ForEach-Object {
        $p = $_.FullName; $n = $_.BaseName
        switch -Wildcard ($p) {
            '*\AxTable\*'          { if (-not $tableFile.ContainsKey($n)) { $tableFile[$n] = $p } }
            '*\AxMap\*'            { if (-not $mapFile.ContainsKey($n))   { $mapFile[$n]   = $p } }
            '*\AxClass\*'          { if (-not $classFile.ContainsKey($n)) { $classFile[$n] = $p } }
            '*\AxForm\*'           { if (-not $formFile.ContainsKey($n))  { $formFile[$n]  = $p } }
            '*\AxTableExtension\*' { $b = ($n -split '\.')[0]
                                     if (-not $extFiles.ContainsKey($b)) { $extFiles[$b] = @() }
                                     $extFiles[$b] += $p }
            '*\AxEnum\*'           { $b = ($n -split '\.')[0]
                                     if (-not $enumFiles.ContainsKey($b)) { $enumFiles[$b] = @() }
                                     $enumFiles[$b] += $p }
            '*\AxEnumExtension\*'  { $b = ($n -split '\.')[0]
                                     if (-not $enumFiles.ContainsKey($b)) { $enumFiles[$b] = @() }
                                     $enumFiles[$b] += $p }
        }
    }

Write-Host "  $($tableFile.Count) tables, $($mapFile.Count) maps, $($classFile.Count) classes, $($enumFiles.Count) enums"

function Get-ChildNames([string]$Path, [string]$Container) {
    $x = [xml](Get-Content -Raw -LiteralPath $Path)
    $names = @()
    foreach ($n in $x.SelectNodes("//*[local-name()='$Container']/*")) { if ($n.Name) { $names += $n.Name } }
    return $names
}

function Get-BaseName([string]$Path) {
    $x = [xml](Get-Content -Raw -LiteralPath $Path)
    $ext = $x.SelectSingleNode("//*[local-name()='Extends']")
    if ($ext -and $ext.InnerText) { return $ext.InnerText }
    $d = $x.SelectSingleNode("//*[local-name()='Declaration']")
    if ($d -and $d.InnerText -match '(?:class|interface)\s+\w+\s+extends\s+(\w+)') {
        if ($matches[1] -ieq 'common') { return $null }
        return $matches[1]
    }
    return $null
}

function Get-Fields([string]$Object) {
    $set = New-Object System.Collections.Generic.HashSet[string]
    $cur = $Object; $guard = 0
    while ($cur -and $guard -lt 12) {
        $guard++
        $p = if ($tableFile.ContainsKey($cur)) { $tableFile[$cur] } elseif ($mapFile.ContainsKey($cur)) { $mapFile[$cur] } else { $null }
        if (-not $p) { break }
        Get-ChildNames $p 'Fields' | ForEach-Object { [void]$set.Add($_) }
        $cur = Get-BaseName $p
    }
    if ($extFiles.ContainsKey($Object)) {
        foreach ($e in $extFiles[$Object]) { Get-ChildNames $e 'Fields' | ForEach-Object { [void]$set.Add($_) } }
    }
    return $set
}

function Get-EnumValues([string]$Enum) {
    $set = New-Object System.Collections.Generic.HashSet[string]
    foreach ($p in $enumFiles[$Enum]) { Get-ChildNames $p 'EnumValues' | ForEach-Object { [void]$set.Add($_) } }
    return $set
}

function Get-MethodNames([string]$Object, [hashtable]$Index) {
    $set = New-Object System.Collections.Generic.HashSet[string]
    $cur = $Object; $guard = 0
    while ($cur -and $Index.ContainsKey($cur) -and $guard -lt 12) {
        $guard++
        $p = $Index[$cur]
        $x = [xml](Get-Content -Raw -LiteralPath $p)
        foreach ($n in $x.SelectNodes("//*[local-name()='Method']/*[local-name()='Name']")) { [void]$set.Add($n.InnerText) }
        $cur = Get-BaseName $p
    }
    return $set
}

function Test-Contains($Set, [string]$Value) {
    foreach ($v in $Set) { if ($v -ieq $Value) { return $true } }
    return $false
}

$failures = New-Object System.Collections.Generic.List[string]
$counts   = @{ Field = 0; Enum = 0; Coc = 0; Method = 0; Chain = 0 }
$modelFiles = Get-ChildItem -Path $ModelPath -Filter *.xml -Recurse -File

Write-Host 'Checking field references...'
$fieldCache = @{}
foreach ($f in $modelFiles) {
    $text = Get-Content -Raw -LiteralPath $f.FullName
    foreach ($m in [regex]::Matches($text, '\bfield(?:Num|Str)\s*\(\s*(\w+)\s*,\s*(\w+)\s*\)')) {
        $counts.Field++
        $obj = $m.Groups[1].Value; $fld = $m.Groups[2].Value
        if (-not $fieldCache.ContainsKey($obj)) { $fieldCache[$obj] = Get-Fields $obj }
        if ($fieldCache[$obj].Count -eq 0) {
            $failures.Add("unresolved type '$obj' referenced by $($f.Name)")
        }
        elseif (-not (Test-Contains $fieldCache[$obj] $fld)) {
            $failures.Add("$obj has no field '$fld'  ($($f.Name))")
        }
    }
}

Write-Host 'Checking enum values...'
$enumCache = @{}
foreach ($f in $modelFiles) {
    $text = Get-Content -Raw -LiteralPath $f.FullName
    foreach ($m in [regex]::Matches($text, '\b([A-Z]\w*)::([A-Za-z_]\w*)\b')) {
        $en = $m.Groups[1].Value
        if (-not $enumFiles.ContainsKey($en)) { continue }
        $counts.Enum++
        if (-not $enumCache.ContainsKey($en)) { $enumCache[$en] = Get-EnumValues $en }
        if (-not (Test-Contains $enumCache[$en] $m.Groups[2].Value)) {
            $failures.Add("$en has no value '$($m.Groups[2].Value)'  ($($f.Name))")
        }
    }
}

Write-Host 'Checking chain-of-command methods...'
foreach ($f in (Get-ChildItem -Path (Join-Path $ModelPath 'AxClass') -Filter *.xml -File)) {
    $x = [xml](Get-Content -Raw -LiteralPath $f.FullName)
    $declNode = $x.SelectSingleNode("//*[local-name()='Declaration']")
    if (-not $declNode) { continue }
    $decl = $declNode.InnerText
    if ($decl -notmatch 'ExtensionOf\((table|class|form)Str\((\w+)\)\)') { continue }
    $kind = $matches[1]; $target = $matches[2]
    $index = switch ($kind) { 'table' { $tableFile } 'form' { $formFile } default { $classFile } }
    $available = Get-MethodNames $target $index
    if ($available.Count -eq 0) { $failures.Add("could not resolve $kind '$target'  ($($f.Name))"); continue }
    foreach ($n in $x.SelectNodes("//*[local-name()='Method']/*[local-name()='Name']")) {
        $name = $n.InnerText
        if ($name -like 'AAX_*') { continue }   # a new method, not a wrapper
        $counts.Coc++
        if (-not (Test-Contains $available $name)) {
            $failures.Add("$target has no method '$name' to wrap  ($($f.Name))")
        }
    }
}

Write-Host 'Checking methods chained off a static call...'
# A chained call resolves against the DECLARED return type, not the runtime type. FormDataUtil's
# getFormDataSource, for example, is declared to return FormObjectSet, so .executeQuery() - which
# lives on the derived FormDataSource - does not compile without assigning to a typed variable first.
$returnTypeCache = @{}
function Get-StaticReturnType([string]$Class, [string]$Method) {
    $k = "$Class|$Method"
    if ($returnTypeCache.ContainsKey($k)) { return $returnTypeCache[$k] }
    $result = $null
    $cur = $Class; $guard = 0
    while ($cur -and $classFile.ContainsKey($cur) -and $guard -lt 12) {
        $guard++
        $p = $classFile[$cur]
        $x = [xml](Get-Content -Raw -LiteralPath $p)
        foreach ($mn in $x.SelectNodes("//*[local-name()='Method']")) {
            $nameNode = $mn.SelectSingleNode("*[local-name()='Name']")
            if (-not $nameNode -or $nameNode.InnerText -ine $Method) { continue }
            $src = $mn.SelectSingleNode("*[local-name()='Source']")
            if ($src -and $src.InnerText -match '(?m)^\s*(?:public|protected|private|internal)?\s*static\s+(?:server\s+|client\s+)?([A-Za-z_]\w*)\s+' + [regex]::Escape($Method) + '\s*\(') {
                $result = $matches[1]
            }
            break
        }
        if ($result) { break }
        $cur = Get-BaseName $p
    }
    $returnTypeCache[$k] = $result
    return $result
}
foreach ($f in $modelFiles) {
    $text = Get-Content -Raw -LiteralPath $f.FullName
    foreach ($m in [regex]::Matches($text, '\b([A-Z]\w*)::(\w+)\s*\((?>[^()]|\((?<d>)|\)(?<-d>))*(?(d)(?!))\)\s*\.\s*(\w+)\s*\(')) {
        $cls = $m.Groups[1].Value; $sm = $m.Groups[2].Value; $chained = $m.Groups[3].Value
        if (-not $classFile.ContainsKey($cls)) { continue }
        $rt = Get-StaticReturnType $cls $sm
        if (-not $rt) { continue }
        # only meaningful when the return type is a class we can resolve
        if (-not $classFile.ContainsKey($rt)) { continue }
        $counts.Chain++
        $available = Get-MethodNames $rt $classFile
        if ($available.Count -eq 0) { continue }
        if (-not (Test-Contains $available $chained)) {
            $failures.Add("$cls::$sm() is declared to return $rt, which has no method '$chained' - assign to a typed variable first  ($($f.Name))")
        }
    }
}

Write-Host 'Checking method-name references...'
foreach ($f in $modelFiles) {
    $text = Get-Content -Raw -LiteralPath $f.FullName
    foreach ($m in [regex]::Matches($text, '\b(tableMethodStr|methodStr|staticMethodStr)\s*\(\s*(\w+)\s*,\s*(\w+)\s*\)')) {
        $counts.Method++
        $index = if ($m.Groups[1].Value -eq 'tableMethodStr') { $tableFile } else { $classFile }
        $available = Get-MethodNames $m.Groups[2].Value $index
        if ($available.Count -eq 0) {
            $failures.Add("unresolved '$($m.Groups[2].Value)'  ($($f.Name))")
        }
        elseif (-not (Test-Contains $available $m.Groups[3].Value)) {
            $failures.Add("$($m.Groups[2].Value) has no method '$($m.Groups[3].Value)'  ($($f.Name))")
        }
    }
}

Write-Host ''
Write-Host "fields $($counts.Field)   enum values $($counts.Enum)   wrapped methods $($counts.Coc)   chained calls $($counts.Chain)   method names $($counts.Method)"
Write-Host ''

if ($failures.Count -gt 0) {
    foreach ($x in ($failures | Sort-Object -Unique)) { Write-Host "  FAIL  $x" }
    Write-Host ''
    Write-Host "$($failures.Count) reference(s) could not be resolved."
    exit 1
}

Write-Host 'All metadata references resolve.'
