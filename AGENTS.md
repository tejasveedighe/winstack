# Repository Guidelines

## Project Structure

WinStack is a single-user accomplishment tracker built with .NET 10, Blazor Interactive Server, EF Core, and SQLite. The solution is `WinStack.slnx`. Find UI code in `WinStack/Components/`, static assets in `WinStack/wwwroot/`, application logic in `WinStack/Services/`, migrations in `WinStack/Data/Migrations/`, and xUnit tests in `WinStack.Tests/`. The root `Containerfile` builds the app and test images. `deploy-pod.sh` runs the native Podman deployment, and `compose.yaml` defines the Compose workflow.

## Build Workflow and Proof of Work

Record evidence for each applicable step in the pull request or handoff. Include the command and observed result for each check, and identify checks skipped or blocked with the reason. Use commit hashes, file paths, screenshots, or run links where they help a reviewer verify the work.

1. **Understand.** Describe the requested outcome or observed behavior and identify the affected entry points. For the regression in `91d1a9d`, the page rendered while the missing Blazor script left Add, Edit, and Delete disabled. The script request and browser behavior are the evidence to capture.
2. **Plan.** State the intended changes and acceptance checks before editing. For a change like `91d1a9d`, cover the container restore and publish order, script availability in the published output, HTTP 200 in the running container, and working Add, Edit, and Delete in the browser.
3. **Build.** Follow adjacent code conventions and report the files changed and commands run. With the .NET 10 SDK, run `dotnet restore` and `dotnet build --no-restore` from the repository root. Commit `2007d58` introduced the Blazor app and SQLite storage. Commit `91d1a9d` moved the full project copy before restore in the `Containerfile`.
4. **Test.** Run `dotnet test --no-build` after building and record the result. The xUnit suite from `2007d58` uses migrated SQLite databases to cover validation, ordering, edits, deletes, persistence, and pagination. For UI changes, use the browser smoke test in the [README](README.md). For container build changes, also run the asset and browser checks below and record the observed results.
5. **Review.** Inspect the diff against the acceptance checks and run `git diff --check`. Record significant findings and how they were resolved. For `91d1a9d`, the diff provides direct evidence that `COPY WinStack/ WinStack/` precedes restore. Runtime evidence comes from the published files and the running app.
6. **Document.** Update the [README](README.md) when setup, verification, or operational behavior changes. Record the sections updated. Commit `91d1a9d` documented the script and proxy checks, persistent container logs, and IIS Release logging.
7. **Ship.** Use a short, descriptive commit subject. In the PR, describe the change and its purpose, include verification results, and link relevant issues and screenshots. For an authorized container deployment, preserve the named data volume, run the relevant smoke checks against the deployed instance, and record the commit or image and observed results. The repository history records the changes in `2007d58` and `91d1a9d`. Deployment status requires a deployment record.
8. **Automate.** Reuse the xUnit suite and container build definitions for repeatable checks. The initial commit introduced both, and `91d1a9d` added the persistent logs volume and IIS Release logging configuration. When recurring manual verification warrants automation, record the check, when it runs, and its first observed result. The repository has no checked-in CI workflow.

## Native Podman Deployment

Run `./deploy-pod.sh` for a test-gated deployment. The script creates the `winstack` pod on the `winstack` network, publishes `8080:8080`, and builds the app and test images from `Containerfile`. The test init container writes TRX reports to `/test-results`. A passing suite allows the app container to start. The script prints `Deployment successful` after the Blazor script responds. A failed test blocks app startup, returns a nonzero exit status, and leaves the reports in the named volume after pod cleanup.

Preserve the database, logs, and report volumes during redeployment. The default volumes are `winstack-data` at `/data`, `winstack-logs` at `/logs`, and `winstack-test-results` at `/test-results`. The live Podman deployment uses the existing database volume `winstack-vol`. Set `WINSTACK_DATA_VOLUME=winstack-vol` when redeploying that instance. Check actual mounts before a cutover. Export the default report volume with `podman volume export winstack-test-results --output winstack-test-results.tar`. See the [README](README.md#native-pod-with-a-test-gate) for deployment options and report retrieval.

When changing the deploy script or test gate, run `bash -n deploy-pod.sh` and verify both paths with an isolated pod name and host port. With passing tests, check the deployment message, running pod state, HTTP 200 for the home page and Blazor script, and a readable TRX report. In a disposable checkout, make one test fail and verify a nonzero deployment exit, no running app, and a readable TRX report containing the failure after pod cleanup. Record the commands, image IDs, and observed results in the handoff.

## Blazor Assets in Container Builds

Copy the full `WinStack/` project into the build stage before running `dotnet restore`. On .NET 10, restoring with only the project file can omit `Microsoft.AspNetCore.App.Internal.Assets` because the SDK has not seen the `.razor` files. Publishing with `--no-restore` then reuses that incomplete dependency graph. The page renders, but `/_framework/blazor.web.js` returns 404 and Add, Edit, and Delete stay disabled.

After changing the build stage, check that the publish output contains `wwwroot/_framework/blazor.web.js` and that the running container serves the script with HTTP 200. See [ASP.NET Core issue #69341](https://github.com/dotnet/aspnetcore/issues/69341).
