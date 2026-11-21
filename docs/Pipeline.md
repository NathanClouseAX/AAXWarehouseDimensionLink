# AAX Warehouse Dimension Link — Pipeline

The repository carries an Azure DevOps pipeline that builds the model from GitHub on a Microsoft-hosted agent, tests it in a developer environment and then in a sandbox. Both environments are managed in the Power Platform admin center. It is built from the same parts as the AAXWarehouseTools pipelines and uses the same feed, variable group and deployment steps.

| Stage | What it does | When it runs |
|---|---|---|
| **Build** | Compiles the model and the X++ test package, and creates two unified packages: the model alone, and the model with its tests. | Every run |
| **UDE** | Deploys the model with its tests to the developer environment, then runs every X++ test there. | Every run except pull request builds |
| **Sandbox** | Deploys the model alone to the sandbox, then runs the C# tests against it over OData. | Runs of `master` only |

Each stage needs the one before it to succeed, so nothing reaches the sandbox that failed its X++ tests. The test package is never deployed to the sandbox.

The pipeline runs on pushes to `master` and `develop` and on pull requests to `master`, skipping changes that only touch documentation.

## What is in the repository

| File | Purpose |
|---|---|
| `azure-pipelines.yml` | The pipeline: the three stages, and the names and addresses of the two environments. |
| `pipeline/restore-build-packages.yml` | The steps that restore the X++ build packages, reusing a cached copy while `packages.config` is unchanged. |
| `pipeline/build-packages.yml` | The steps that compile each package and check that every model of each package was compiled. |
| `pipeline/deploy-package.yml` | The steps that deploy a unified package: check the service connection, wait until the environment is ready, deploy, and check the outcome. |
| `pipeline/packages.config` | The X++ build packages and their versions. |
| `pipeline/nuget.config` | The Azure Artifacts feed the build packages are restored from. |
| `pipeline/Test-FeedAccess.ps1`, `pipeline/Test-PackageModels.ps1` | The checks the steps above run. |
| `tests/AAXWarehouseDimensionLinkTests/Projects` | The X++ project that builds the test package. It lists no objects; the X++ build compiles the whole package of the model a project names. |

The two scripts, `packages.config` and `nuget.config` are copies of those in the AAXWarehouseTools repository. `restore-build-packages.yml` and `build-packages.yml` hold the steps of its build, and `deploy-package.yml` those of its `pipeline/deploy-uat.yml`, as templates. A change there doesn't reach this pipeline until it is copied here.

## The environments

`azure-pipelines.yml` names each environment three times, in its variables: the Power Platform service connection, the Azure DevOps environment, and the environment's Dataverse address. The sandbox also needs the address of its finance and operations application, which is where the C# tests send their requests.

| Variable | Developer environment | Sandbox |
|---|---|---|
| Service connection | `UdeServiceConnection` | `SandboxServiceConnection` |
| Azure DevOps environment | `UdeEnvironment` | `SandboxEnvironment` |
| Dataverse address | `UdeEnvironmentUrl` | `SandboxEnvironmentUrl` |
| Finance and operations address | | `SandboxFinOpsUrl` |

What each environment must have before the first run:

- **Both: the warehouse dimension link configured in USMF and not in USSI.** The tests are written for that. A company in the wrong state fails every test of its class with a message that says so.
- **Developer environment: the service connection's application user is a System Administrator.** The X++ test step checks this before it sends anything, and it only works against a developer environment that is running.
- **Sandbox: the service connection's application is registered in the application.** The C# tests sign in as that application, so it must be listed under *System administration > Setup > Microsoft Entra applications* with a user that may create and delete sales orders, purchase orders and quotations. The warehouse dimension must also be part of the default dimension format under *General ledger > Chart of accounts > Dimensions > Financial dimension configuration for integrating applications*, because that format is how an entity shows the dimensions of a document.
- **Both service connections sign in with a client secret.** The X++ test step and the C# tests take the secret from the connection. A connection that uses workload identity federation has none to give.

## One-time setup in Azure DevOps

The pipeline must be in the project that holds the Azure DevOps environments it deploys to. A pipeline can only deploy to an environment in its own project, and `Nclouse-uat` is in **MVP-FO**.

1. **Build tasks.** The organization needs the **Dynamics 365 Finance and Operations Tools** extension at a version that provides *Create Deployable Package* version 3 (`XppCreatePackage@3`) and *Execute Unit Tests in Unified Environment* (`RunCloudRuntimeUnitTest@1`), and the **Power Platform Build Tools** extension.
2. **Build packages feed.** `pipeline/nuget.config` points at the feed the AAXWarehouseTools build uses, and `pipeline/packages.config` lists the same versions. The build identity needs **Reader** access on the feed; the *Check feed access* step names the identity and the permission when it is missing.
3. **Developer environment.** Create a Power Platform service connection for it and an Azure DevOps environment, and put their names and the environment's Dataverse address in `azure-pipelines.yml`.
4. **Create the pipeline.** Pipelines > New pipeline > **GitHub** > select the repository > **Existing Azure Pipelines YAML file** > `/azure-pipelines.yml`.
5. **Resource access.** The pipeline needs permission to use both environments, both service connections and the `PowerPlatform-Auth` variable group. Grant it on each resource's **Security > Pipeline permissions**, or approve the prompts on the first run.
6. **Branch control.** An environment whose branch control check allows only `main` blocks this repository, whose branch is `master`. Add `refs/heads/master` to the allowed branches of the sandbox's environment.

## How the tests report

- **X++ tests.** The step fails when a test fails, and prints the first lines of each outcome. The complete results are on the run's **Tests** tab, as *X++ tests - developer environment*. It runs the tests of both packages: the six in the model, which need no company data, and those of the test package.
- **C# tests.** On the **Tests** tab as *C# tests - sandbox*. Without their settings these tests are skipped rather than failed, so that a build with no environment stays green. In the pipeline a skipped test fails the job, because it means the sandbox was not tested.

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| *A task is missing … XppCreatePackage* or *RunCloudRuntimeUnitTest* | The Dynamics 365 Finance and Operations Tools extension is not installed in the organization, or its version doesn't provide that task version. See setup step 1. |
| *Unable to find version* during restore, or 401 or 403 | As for the AAXWarehouseTools build: a version in `pipeline/packages.config` is not in the feed, or the build identity cannot read it. |
| *Build X++ package AAXWarehouseDimensionLinkTests* fails | Read the compile log in the `drop` artifact's `Logs` folder. If the project itself is refused, open `tests/AAXWarehouseDimensionLinkTests/Projects/AAXWarehouseDimensionLinkTests/AAXWarehouseDimensionLinkTests.rnrproj` in Visual Studio and save it. |
| *Request aborted. User is not connected to an Online environment for development* | The X++ test step was pointed at an environment that is not a developer environment. Check `UdeServiceConnection`. |
| *Request aborted. Retry operation after connecting to the environment with appropriate privilege* | The developer environment's application user is not a System Administrator. |
| Every `_USMF` X++ test fails with *must have the warehouse dimension link configured* | The link is not configured in USMF in the developer environment. |
| *n C# test(s) were skipped* | `SandboxFinOpsUrl` is empty, or the sandbox's service connection has no client secret. |
| The C# tests fail with 401 or 403 | The service connection's application is not registered in the sandbox under *Microsoft Entra applications*, or its user lacks the rights. |
| The run is blocked by the branch control check | See setup step 6. |
| *Environment not found in PPAC* | An environment address in `azure-pipelines.yml` doesn't match the environment, or the service principal in `PowerPlatform-Auth` can't see it. |
