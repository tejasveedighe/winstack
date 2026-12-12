# WinStack

**No goals. No streaks. Just wins.**

WinStack is a single-user accomplishment tracker. Record what you have already done and watch the newest win settle onto your stack.

See the [Codex evidence pack](docs/codex-evidence.md) for lifecycle examples, model attribution, and verification results.

## Live demo

[Open WinStack on Render](https://winstack-app.onrender.com/) · [Sign in directly over HTTPS](https://winstack-app.onrender.com/account?ReturnUrl=%2F)

- Username `tejasveedighe`
- Request the password privately from the project owner.

## Run locally

Install the .NET 10 SDK, then run these commands from the repository root.

```sh
dotnet restore
dotnet build --no-restore
dotnet test --no-build
ASPNETCORE_ENVIRONMENT=Development dotnet run --project WinStack --no-launch-profile --urls http://localhost:5080
```

Open `http://localhost:5080`. Record a win with Enter or **Stack a win**. Use **Edit** to correct a description and **Delete** to remove an entry after confirmation. **Load older wins** appends the next group to the bottom of the stack.

## Database and migrations

The app creates and migrates `WinStack/data/winstack.db` on startup. Set the `Storage__Directory` environment variable to use a different directory. Relative paths resolve from the app's content root. Stop the app before copying the database for a file-based backup.

To create and apply a migration manually, install the EF Core CLI and run these commands from the repository root.

```sh
dotnet tool install --global dotnet-ef --version 10.0.16
dotnet ef migrations add DescribeYourChange --project WinStack --context AppDbContext --output-dir Migrations
dotnet ef migrations add DescribeYourChange --project WinStack --context PostgresContext --output-dir Migrations/Postgres
dotnet ef database update --project WinStack --context AppDbContext
```

Win numbers are positions in the current stack and close up after a deletion. Timestamps are stored in UTC. The browser uses its local zone unless you choose a display time zone in **Settings**. This preference lives in browser storage and also applies to statistics.

In **Add Stack**, choose **None**, **Daily**, **Weekly**, or **Monthly** under **Rollover period**. The default is **None**. To change the current stack’s schedule, choose **Menu** → **Settings** on the home page. For another stack, use the gear button on its **Stacks** card. Choose a period and select **Save**. Changing the period starts the new schedule in the period underway. Switching stacks leaves schedules unchanged.

WinStack checks for missed periods on load, when saving a win or preset entry, and every minute in the app process. Each stack uses its own rollover time zone, initially UTC. Select the zone in stack settings. Changing the zone resets the schedule anchor. Days start at local midnight, weeks start Monday at local midnight, and months start at local midnight on the first. Each scheduled stack keeps its name and gets one empty version for every boundary crossed, even while another stack is current. For example, opening a daily stack on Wednesday after Monday adds versions for Tuesday and Wednesday. Reloading again on Wednesday adds none.

The SQLite migration groups existing rollover rows under their original stack name and preserves version numbers and wins. Back up the database before upgrading. The stack stores its schedule and active version ID. Wins belong to individual versions.

## Accounts and database configuration

WinStack has one owner per database. Local mode needs no account and leaves records unowned. Keep that mode on a trusted private network. To require sign-in, set `Accounts__Enabled=true` and supply a private random `Accounts__SetupKey` through the deployment environment. Serve the app over HTTPS. The first registration at `/account` requires the setup key and a password with at least 12 characters including uppercase, lowercase, a digit and a symbol. Registration claims existing stacks and presets, including deleted entries. Remove the setup key after registration. Sign out under **Settings**. An owned database refuses to start in account-free mode.

SQLite is the default. Set `ConnectionStrings__Postgres` to use a dedicated PostgreSQL database as primary storage. Provide a connection with schema migration privileges and verified TLS. Configure secrets outside source control. The app applies the matching migrations on startup. For manual PostgreSQL updates, export the connection variable and use `dotnet ef database update --project WinStack --context PostgresContext`. Changing providers opens a separate database. Use JSON to move your data.

## Backup, restore and sync

Use **Settings → Download JSON** to transfer history between devices or providers. Back up the destination first. Select the JSON file (up to 64 MiB), confirm replacement and choose **Restore**. A transaction replaces the tracker data and binds it to the destination owner. Accounts stay in the destination database. SQLite also supports a consistent raw database download, which includes account records and password hashes. Keep both types of backup private.

The UTF-8 JSON object has `Format` equal to 1 and four arrays. IDs are GUIDs, timestamps are UTC ISO 8601 strings, and soft-deleted entries remain in the file. Owner IDs are cleared on export.

| Array | Fields |
| --- | --- |
| Stacks | Id, Name, CreatedAt, IsArchived, RollOverPeriod (0 none, 1 daily, 2 weekly, 3 monthly), RollOverAnchor, TimeZoneId, ActiveStackVersionId, UpdatedAt, Deleted |
| Versions | Id, StackId, VersionNumber (from 1), CreatedAt |
| Wins | Id, StackVersionId, CreatedAt, Description, Color, UpdatedAt, Deleted |
| RegularWins | Id, Description, Color, UpdatedAt, Deleted |

Exactly one visible stack must be active. Each version belongs to one stack. Each win references an existing version. Colors are nullable palette names or six-digit hex values. Restore validates links and identifiers before replacement.

For manual sync from SQLite, set `Sync__Host` to the trusted PostgreSQL hostname and optionally `Sync__Port` (default 5432) and `Sync__RootCertificate` for a private CA. Restart and open **Settings**. Enter `Host=your-host;Database=your-database;Username=your-user;Password=your-password`, select **Test connection**, then **Sync now**. Only these four fields are read. The app verifies the server certificate and keeps the connection string in page memory. Use a dedicated database for the same owner on every device.

Sync reads both histories into memory and merges by GUID. Later UTC update timestamps win. Deletion wins a timestamp tie. Concurrent versions with the same stack and number share one version and retain their wins. Both databases are rewritten in separate transactions, remote first. If interrupted, retry. A restore can be merged with old remote history on the next sync. Keep device clocks accurate and take backups before syncing.

## Statistics

Open **Stats** for all stacks or choose one stack across all its versions. Daily bars, the calendar and the cumulative line show the last 28 days. Empty days show zero without rankings. Top descriptions, hourly counts and the replay use the full visible history. Choose **Replay** to open the full-screen timelapse. Pause, resume or replay it, then use **Close** or Escape to return to Stats. Replay honors reduced motion.

To run the optional PostgreSQL integration test, set `WS_DISPOSABLE_PG` to a fresh empty test database before running `dotnet test --no-build`. The test writes data and leaves it for inspection. Use a new database each run.

## Run with Podman

### Native pod with a test gate

Run `./deploy-pod.sh` from the checkout. It builds both images, creates the `winstack` pod and network, and publishes host port 8080. The test init container runs before the app starts. If the tests fail, the command exits nonzero and removes the failed pod. It prints **Deployment successful** after the tests pass and the app serves the Blazor script.

The native pod uses named volumes `winstack-data`, `winstack-logs`, and `winstack-test-results`. Read saved TRX reports from a running or failed deployment with:

```sh
podman run --rm -v winstack-test-results:/test-results:ro \
  localhost/winstack-tests:deploy ls -l /test-results
podman volume export winstack-test-results --output winstack-test-results.tar
```

For a new build, remove the old pod with `podman pod rm --force winstack` and rerun the deploy script. The named volumes retain the database, logs, and test reports. Starting an existing pod runs its test init container again using the images already built.

For an isolated deployment, set `WINSTACK_POD` and `WINSTACK_PORT` to unused values. The volume names default to the pod name followed by `-data`, `-logs`, and `-test-results`. When migrating an existing installation, free host port 8080 and set `WINSTACK_DATA_VOLUME` and `WINSTACK_LOGS_VOLUME` to its existing volume names before running the deploy script. Set `WINSTACK_TEST_RESULTS_VOLUME` to reuse an existing report volume.

### Compose

With a Compose provider installed, run:

```sh
podman compose up --build -d
```

Open `http://localhost:8080`. Compose attaches the app to the `winstack` network and publishes port 8080 on all host interfaces. The `winstack-data` and `winstack-logs` volumes retain the database and application logs across container replacements. Keep both volumes when redeploying.

Without a Compose provider, use:

```sh
podman build -t winstack -f Containerfile .
podman run -d --name winstack -p 127.0.0.1:8080:8080 -v winstack-data:/data -v winstack-logs:/logs winstack
```

WinStack has no authentication. Use a private access layer for remote access. For local-only Compose access, change the port mapping to `127.0.0.1:8080:8080`. A reverse proxy should support WebSockets for the Blazor connection.

## Verification

Run `dotnet test` from the solution root. The xUnit service tests use fresh SQLite files and apply the checked-in EF Core migrations. The bUnit tests cover the carousel, preview rendering, and stack selection using the same SQLite setup. The browser smoke test below covers the JavaScript transitions and responsive layout.

Run the test service on demand and list its saved reports.

```sh
podman compose run --rm --build winstack-tests
podman compose run --rm winstack-tests ls -l /test-results
```

The test command exits nonzero if tests fail. The `winstack-test-results` volume retains TRX reports with failure details after the test container is removed.

Use **Regular Wins** in the navigation to manage presets. A preset can carry a default color. In **Add Win**, select the preset to fill the description and color, then adjust either before saving. Use the overflow button on a tile to edit it, change its color, or delete it. The color picker includes swatches, a custom color input, and a default option.

Deleting a win or removing a preset keeps its row in SQLite and hides it from the app. Deleted wins are excluded from the stack and its total. Wins previously created from a removed preset stay in the stack.

Choose **Menu** → **Add Stack** at the bottom-right of the home page and enter a name in the drawer. The previous stack is archived with its wins, and new wins go to the current stack. Reloading the page keeps the current stack. The stacks migration assigns existing wins to **My wins**.

Open **Stacks** in the header to browse stacks in creation order. Use the side previews or dots to select a stack. With a dot focused, use the arrow keys to step through stacks and Home or End to jump to either end. The card shows when the stack was created, plus the win count and most frequent win description from its active version. Choose **Use** to make that stack current while staying on the carousel. If all stacks have been deleted, choose **Create your first stack** to resume tracking.

Choose **Versions** on a stack card to open its active version. Choose **Add version** to start an empty version immediately. It becomes active for that stack and keeps the same rollover schedule. Automatic rollovers create numbered versions of the same stack, including periods with zero wins. Stacks already stored before version tracking start at V1. Choose a chip or use the adjacent arrows to browse, and copy the numbered URL to reopen a specific version. Browsing leaves the active version unchanged. Select **Make v1 current** (or the corresponding version number) to resume adding wins there. This changes only that stack’s active version. The next rollover appends a new version after the highest existing number. Select **Back** to return to **Stacks**. Tile menus work in closed versions.

For a browser smoke test, start with an empty storage directory and check for “Add your first win!” and a zero count. Open **Add Win** and verify input focus, Tab containment, and Escape returning focus to the opener. Open it again, enter an accomplishment, select a custom color, check the preview, and submit with Enter. Confirm the prompt gives way to the foundation, the modal closes before the tile drops, and the count changes at impact. Add another tile and check contact, ripple, rebound, and final ordering. Then open the bottom-right **Menu** and choose **Add Stack**. Check that the drawer opens from the right, focuses the name field, and returns focus to **Menu** after Cancel or Escape. Reopen it, create a named stack, and verify that the old tiles fade out, the empty foundation drops into view, and the count resets to zero. Reload and confirm the name and empty foundation persist. Add a win and check that the count becomes one. With reduced motion enabled, verify that the change is immediate.

At a viewport around 375 pixels wide, check that the dialog and stack fit without horizontal scrolling. Repeat with reduced motion enabled and confirm the new tile appears without a drop, ripple, or rebound. Verify that a colored regular win populates the dialog and that you can override its color. Use the tile menu to edit, recolor, and delete. Restart with the same storage directory and check that saved descriptions and colors persist.

Open **Stacks** after creating a second stack. Check that the current stack is selected and its dot has a ring. Browse with the side previews, dots, arrow keys, and Home and End. Verify that the carousel stops at both ends, that the dots fit at a narrow viewport, and that reduced motion uses a fade. Choose **Use** on the earlier stack and verify that the button and dot ring update on the carousel. Open the home page and reload to confirm it shows the selected stack.

In **Add Stack**, verify that the rollover dropdown defaults to **None** and lists all four periods. Create a stack with **Daily**, then choose **Menu** → **Settings** on the home page and verify that the settings dialog shows **Daily**. Check that the gear on **Stacks** opens the same settings. Change the setting and cancel to confirm the saved value stays the same, then repeat and save to confirm it persists. With **Daily** saved, reload after the next local midnight and verify that the stack keeps its name and shows zero wins. Reload again and confirm there is just one new version per elapsed day. Check that the previous version retains its wins. Choose **Add version** and verify the next numbered version opens empty and stays active after reload.

After rollover, choose **Versions** and verify the latest chip is selected and marked **Current**. Open V1, edit a win through its tile menu, then paste the numbered URL into a new tab and confirm the edit persists. Delete the win and check that the count decreases. Check that dates appear below version numbers. Compare empty and tall versions at desktop width and at 375 pixels. The stack should rest on the bottom of the preview, tall stacks should scale to fit, and the pager should stay near the bottom of the viewport. Verify the preview animates on version changes and uses a short fade with reduced motion enabled. Browsing leaves the active version unchanged. Select **Make v1 current** (or the corresponding version number) to resume adding wins there. This changes only that stack’s active version. The next rollover appends a new version after the highest existing number. Select **Back** to return to **Stacks**.

### Diagnose container requests

Open the app directly at `http://localhost:8080` and check that `/_framework/blazor.web.js` returns HTTP 200. Adding, editing and deleting wins requires a Blazor connection. If it works directly and fails through a reverse proxy, check that the proxy forwards the script URL and `/_blazor` requests, including WebSocket upgrades.

On Render (`RENDER=true`), the container sends output to the service logs. Check for `WinStack launching dotnet`, managed startup, the database provider, and completion of database checks before the listening address.

By default elsewhere, the container writes application output to `/logs/winstack.log`. Mount a named volume at `/logs` to retain it across container replacements. Read the file with `podman exec winstack-app tail -n 100 /logs/winstack.log`. The file is appended across restarts and does not rotate automatically.

## IIS release logs

A Release publish applies `WinStack/web.Release.config` to the base `web.config` and enables ASP.NET Core Module stdout logging under `logs/stdout_*.log`. Grant the IIS application pool identity write access to the deployed logs directory.

## Verify and package a release

On Linux with Bash, the .NET 10 SDK, curl, tar and sha256sum, run `./scripts/verify-release.sh` from the repository root. It builds Release, runs the tests, publishes to a temporary directory and starts WinStack on a random loopback port with fresh SQLite storage. It checks the first-win prompt and Blazor script before packaging the app.

The script writes `TestResults/release.trx` and, on success, `TestResults/WinStack.tar.gz`. The GitHub Actions workflow runs on pushes, pull requests and manual dispatch and uploads available outputs as `winstack-release`.

To try the archive locally with the ASP.NET Core 10 runtime, extract it into a fresh directory and run from there.

```bash
demo=$(mktemp -d)
tar -xzf TestResults/WinStack.tar.gz -C "$demo"
(cd "$demo" && dotnet WinStack.dll --urls http://127.0.0.1:5080)
```

Open http://127.0.0.1:5080 and follow the [challenge demo](docs/codex-evidence.md#one-month-challenge). The default SQLite demo data lives under the temporary directory.
