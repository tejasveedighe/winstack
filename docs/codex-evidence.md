# WinStack Codex evidence pack

Prepared 12 December 2026 against Git revision `6c82cb42d62620e0db3efe60d57ebf9a2dba0cdf` using .NET SDK 10.0.114.

**Verification summary** — The Debug build completed with zero warnings and zero errors. Of 47 tests, 46 passed, one skipped and none failed. The [individual test results](test-results.csv) record each test name and outcome from this run.

## One-month challenge

**Problem.** Small accomplishments are easy to forget by the time a weekly review comes around. Recording one should take a few seconds, even on a phone. WinStack lets someone enter a completed task, see the stack grow and revisit it later without maintaining a streak.

**Timeline.** The participant supplied 28 November 2026 as the challenge start. The first recorded commit (`2007d58`, 4 December) and the local release check (12 December) fall within that month. Run `git log --reverse --format="%as %h %s" 6c82cb4` to reproduce the chronology.

**Individual work.** `git shortlog -sn 6c82cb4` lists one author for all 11 commits. This supports an individual submission. Only the participant can confirm independent authorship and when work began before the first commit.

**Demo.** Open Add Win, type an accomplishment, press Enter and reload. The count should remain one and the tile should show the saved text. [View the result in Chromium at 390 × 844](first-win.png).

## Model and scope of work

| Work | Agent and model | Evidence and limits |
| --- | --- | --- |
| Preparing this pack, inspecting code and running checks | OpenAI Codex, GPT-6 | Session identity. One agent performed the work. No additional models were invoked. |
| Application development through the baseline | Unknown | The 11 commits reviewed contain no model attribution in their messages. Assigning a model to an earlier change would require a corresponding session record. |

The request was to document Codex lifecycle stages, capabilities and models used on WinStack. This session added documentation, release automation and browser evidence, then packaged the existing application. The examples below show how the project evolved. Commit references establish what changed without assigning authorship to Codex.

## Lifecycle and demonstrated capabilities

The stages follow [the repository guidelines](../AGENTS.md). Run `git show <hash>` from the repository root to inspect a cited change.

| Stage | What Codex did in this session | WinStack evidence |
| --- | --- | --- |
| Understand | Compared the working tree, guidance and commit history to establish the baseline. | The guidance describes soft deletion as pending. Commit `37aa591` records it. Commit `dfd6e0d` later added owner accounts and PostgreSQL support. |
| Plan | Defined acceptance checks for model attribution, traceable examples, executable verification and explicit gaps. | [PostgresCheck.cs](../WinStack.Tests/PostgresCheck.cs) requires a disposable database. [README](../README.md) describes separate browser checks. |
| Build | Built both projects and wrote a release script that packages the app only after tests and HTTP checks succeed. | [WinStack.slnx](../WinStack.slnx) includes the Blazor app and its tests. Commit `2007d58` introduced the initial implementation. |
| Test | Diagnosed a VSTest socket restriction, reran with permission and extracted per-test results from TRX. | [StackServiceTests.cs](../WinStack.Tests/StackServiceTests.cs) covers rollover and version isolation. [StackBrowserTests.cs](../WinStack.Tests/StackBrowserTests.cs) exercises component selection and keyboard behavior using bUnit. |
| Review | Traced a historical Blazor startup regression from the patch to the current build definition. | `git show 91d1a9d -- Containerfile` shows the full project copy moved ahead of restore. The [Containerfile](../Containerfile) retains that order so Razor files are present during dependency discovery. |
| Document | Linked this report from the README and paired the summary with a portable CSV. | The CSV retains test names and TRX outcomes while omitting machine paths and run identifiers. |
| Ship | Verified the [live sign-in page](#render-deployment) and tested an extracted release on loopback. A saved win survived reload. | [Release instructions](../README.md#verify-and-package-a-release) and [browser screenshot](first-win.png). |
| Automate | Reused the existing suite and checked the exported row counts against the runner summary. | The container test stage writes TRX reports. The [GitHub Actions workflow](../.github/workflows/verify.yml) runs the release script on pushes, pull requests and manual dispatch. |

## Verification record

Run from the repository root at the baseline revision. The results describe this run only.

| Command | Observed result |
| --- | --- |
| `git status --short`, `git rev-parse HEAD`, `git rev-list --count HEAD` | Clean starting tree, revision above, 11 commits. |
| `dotnet --version` | 10.0.114 |
| `dotnet restore` | Exited 1. Diagnostic output reported zero errors and gave no clear cause. |
| `dotnet restore -m:1 -p:NuGetAudit=false` | Both projects restored. NuGet vulnerability auditing was disabled for this retry. |
| `dotnet build --no-restore -m:1` | Both projects built successfully. |
| `dotnet test --no-build -m:1` | Sandbox denied the local socket required by VSTest. Run aborted before tests executed. |
| `dotnet test --no-build --logger "trx;LogFileName=winstack.trx" --results-directory /tmp/winstack-evidence` | Approved rerun outside the sandbox succeeded. 46 passed, 0 failed, 1 skipped. |
| `bash -n deploy-pod.sh` | Passed syntax validation. |
| `git diff --check` | Passed whitespace review. |

The CSV was generated by sorting the `testName` and `outcome` attributes of each `UnitTestResult` in the temporary TRX report. The single `NotExecuted` row is `OfflineEditsRoundTripAcrossProviders`. Its skip condition requires `WS_DISPOSABLE_PG` to point to an empty disposable PostgreSQL database.

## Ship and automate

On 12 December, the first local run of [`./scripts/verify-release.sh`](../scripts/verify-release.sh) passed. Release restore succeeded with default audit settings. The build reported zero warnings and errors. Tests matched the Debug totals above. The published Blazor script was present and both `/` and `/_framework/blazor.web.js` returned HTTP 200. The home page contained the first-win prompt.

| Local output | Evidence |
| --- | --- |
| `TestResults/WinStack.tar.gz` | SHA-256 `f57c541301eec7f4e6a18842fa59d896aeabdd8c51b810437ed361a530209efc` |
| `TestResults/release.trx` | 46 passed, one skipped, zero failed |

A one-off Playwright run using Chromium 160.0.8195.19 opened the extracted archive with temporary SQLite storage and reduced motion. It checked input focus, Escape returning focus, Enter submission and persistence after reload. The [screenshot](first-win.png) shows one saved win. The automated release script covers HTTP checks. Browser interaction remains a separate check.

The archive and TRX are local build outputs excluded from Git. See the [release instructions](../README.md#verify-and-package-a-release) to regenerate them. The hosted Actions run remains unverified. A future submission can attach the hosted run URL and the participant’s confirmation of individual work.

## Render deployment

[Open WinStack on Render](https://winstack-app.onrender.com/account?ReturnUrl=%2F) directly over HTTPS. Access requires an account. Keep credentials separate from the submission.

On 12 December 2026, anonymous requests to the deployed host returned the following results.

| HTTPS request path | Observed response |
| --- | --- |
| `/` | HTTP 302 to the account page with the home page as the return URL |
| `/account?ReturnUrl=%2F` | HTTP 200 with the title “Sign in · WinStack” |
| `/_framework/blazor.web.js` | HTTP 302 to the account page with the script as the return URL |

Both redirects specified HTTP on the same host. Review the proxy scheme configuration and verify that redirects stay on HTTPS. The public check confirms sign-in page availability. It does not establish authenticated functionality, script delivery after sign-in or the deployed Git revision. The screenshot and persistence check above came from the local release.

To repeat the anonymous checks without following redirects, run

```bash
for route in / '/account?ReturnUrl=%2F' /_framework/blazor.web.js; do
    curl -sS -o /dev/null -w '%{http_code} %{redirect_url}\n' "https://winstack-app.onrender.com$route"
done
```
