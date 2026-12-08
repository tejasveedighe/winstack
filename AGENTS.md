# Repository Guidelines

## Project Structure

This workspace currently exposes no project source, tests, assets, or build manifests. When adding the first module, choose a layout that follows the selected language's conventions and document where contributors can find source files, tests, and assets. For later changes, follow the layout of the module you are editing.

## Build, Test, and Development

The current workspace has no verified setup, build, test, or local run commands. When introducing tooling, document the required runtime version, dependency installation command, and commands for building, running locally, and running checks. Run each documented command from the stated directory before submitting the change.

## Coding Style and Naming

Match the indentation, naming, and file organization of adjacent code. If a module has formatter or linter configuration, use it for the files you change. For the first module, use the language's standard conventions and document any project-specific choices when they are introduced.

## Testing

No test framework, naming convention, or coverage threshold is visible in this workspace. When changing behavior, cover the affected scenario using the module's existing test conventions once they are established. Report the tests you ran and identify any checks you could not run.

## Commits and Pull Requests

Git history is unavailable in this workspace, so a project-specific commit format could not be verified. Use a short, descriptive subject such as `Document local setup`. In the pull request, describe the change and its purpose, list the checks you ran, link any relevant issue, and include screenshots when they help reviewers assess a visible change.

## Blazor Assets in Container Builds

Copy the full `WinStack/` project into the build stage before running `dotnet restore`. On .NET 10, restoring with only the project file can omit `Microsoft.AspNetCore.App.Internal.Assets` because the SDK has not seen the `.razor` files. Publishing with `--no-restore` then reuses that incomplete dependency graph. The page renders, but `/_framework/blazor.web.js` returns 404 and Add, Edit, and Delete stay disabled.

After changing the build stage, check that the publish output contains `wwwroot/_framework/blazor.web.js` and that the running container serves the script with HTTP 200. See [ASP.NET Core issue #69341](https://github.com/dotnet/aspnetcore/issues/69341).
