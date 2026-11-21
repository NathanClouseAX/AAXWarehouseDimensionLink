#!/usr/bin/env bash
#
# Static checks for the AAX Warehouse Dimension Link model.
#
# X++ cannot be compiled without a Dynamics 365 development environment, so these checks cover the
# mistakes that a compiler would not catch anyway: malformed metadata, object names that collide with
# another publisher, an element whose name does not match its file, a map binding that points two map
# fields at the same table field, and a label reference with no label behind it.

set -uo pipefail

MODEL="AAX Warehouse Dimension Link"
LABEL_FILE="$MODEL/AxLabelFile/LabelResources/en-US/AAX_InventLocationDimLink.en-US.label.txt"
LABEL_ID="AAX_InventLocationDimLink"

failures=0

fail () {
    printf '  FAIL  %s\n' "$1"
    failures=$((failures + 1))
}

section () {
    printf '\n== %s\n' "$1"
}

# ---------------------------------------------------------------- well-formed XML
section "XML is well formed"
if command -v xmllint >/dev/null 2>&1; then
    while IFS= read -r -d '' file; do
        if ! xmllint --noout "$file" 2>/dev/null; then
            fail "$file is not well-formed XML"
        fi
    done < <(find "$MODEL" Descriptor Projects -name '*.xml' -print0 2>/dev/null)
else
    printf '  skip  xmllint is not installed; run "powershell -c ''Get-ChildItem -Recurse -Filter *.xml | ForEach-Object { [xml](Get-Content -Raw $_.FullName) }''" locally instead
'
fi

# ------------------------------------------------------- names are publisher prefixed
section "Object names carry the AAX_ prefix (report only)"
while IFS= read -r -d '' file; do
    name="$(basename "$file" .xml)"
    case "$name" in
        AAX_*|*.Extension_AAX|*.DimensionIntegration) ;;
        *) printf '  note  %s is not prefixed; an unprefixed name can collide with another publisher
' "$file" ;;
    esac
done < <(find "$MODEL" -mindepth 2 -maxdepth 2 -name '*.xml' -print0)

# --------------------------------------------------- element name matches file name
section "Element names match their file names"
while IFS= read -r -d '' file; do
    name="$(basename "$file" .xml)"
    declared="$(grep -m1 -oE '<Name>[^<]+</Name>' "$file" | sed 's/<Name>//; s|</Name>||')"
    if [ "$declared" != "$name" ]; then
        fail "$file declares <Name>$declared</Name>"
    fi
done < <(find "$MODEL" -mindepth 2 -maxdepth 2 -name '*.xml' -print0)

# ------------------------------------------------------------- map bindings are 1:1
section "Map bindings do not point two map fields at one table field"
while IFS= read -r -d '' file; do
    duplicates="$(grep -oE '<MapFieldTo>[^<]+</MapFieldTo>' "$file" \
        | sed 's/<MapFieldTo>//; s|</MapFieldTo>||' \
        | sort | uniq -d)"
    if [ -n "$duplicates" ]; then
        fail "$file binds more than one map field to: $(echo "$duplicates" | tr '\n' ' ')"
    fi
done < <(find "$MODEL/AxTableExtension" -name '*.xml' -print0 2>/dev/null)

# ------------------------------------------------- known chained-call pitfalls
section "No method is chained off a call that returns a base type"
# FormDataUtil::getFormDataSource is declared to return FormObjectSet, so only members of that base
# type can be chained off it. The standard application chains refresh, research, reread, formRun,
# record, cursor and active, which proves those are on FormObjectSet; it never chains executeQuery,
# which lives on the derived FormDataSource and needs a typed variable first. Kernel types have no
# metadata, so this list is derived from evidence - extend it only when a compiler error proves a
# member is FormDataSource-only.
while IFS= read -r -d '' file; do
    if grep -qE 'getFormDataSource\([^)]*\)[[:space:]]*\.(executeQuery)\b' "$file"; then
        fail "$file chains a method off FormDataUtil::getFormDataSource; assign to a FormDataSource variable first"
    fi
done < <(find "$MODEL" -name '*.xml' -print0)

# ------------------------------------------------------------ label references exist
section "Label references resolve"
refs="$(grep -rhoE "@$LABEL_ID:[A-Za-z0-9_]+" "$MODEL" | sed "s/@$LABEL_ID://" | sort -u)"
for ref in $refs; do
    if ! grep -qE "^$ref=" "$LABEL_FILE"; then
        fail "label @$LABEL_ID:$ref is referenced but not defined"
    fi
done

# ----------------------------------------------------------- unused labels (report only)
section "Labels that are defined but never referenced (report only)"
while IFS= read -r label; do
    if ! grep -rqE "@$LABEL_ID:$label\b" "$MODEL"; then
        printf '  note  %s is defined but not referenced\n' "$label"
    fi
done < <(grep -oE '^[A-Za-z0-9_]+=' "$LABEL_FILE" | sed 's/=$//' | grep -v '^NewLabel0$')

printf '\n'
if [ "$failures" -gt 0 ]; then
    printf '%s check(s) failed.\n' "$failures"
    exit 1
fi

printf 'All checks passed.\n'
