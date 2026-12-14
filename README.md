# WinStack

**No goals. No streaks. Just wins.**

WinStack is an accomplishment tracker with individual user accounts. Record what you have already done and watch the newest win settle onto your stack.

WinStack runs on .NET 10 with Blazor Interactive Server and EF Core. The default setup uses a local SQLite database. Each account has its own stacks, regular wins, and statistics.

[Use WinStack online](#register-sign-in-and-log-out) · [Run locally](#run-locally) · [Record wins](#record-and-organize-wins) · [Back up your data](#backup-and-restore) · [Run with Podman](#run-with-podman) · [Verify a build](#verification)

## Register, sign in, and log out

[Open WinStack online](https://winstack-app-gfhtbegyd7h3bjf8.centralindia-01.azurewebsites.net/login?ReturnUrl=%2F). You can use the hosted app directly in your browser. If you already have an account, enter your username and password and select **Sign in**.

### Create an account

1. Select **Register** next to **New to WinStack?**
2. Choose a unique username of 1–256 characters. Allowed characters are English letters, digits, and `.`, `_`, `@`, `+`, `-`.
3. Enter a password with at least 12 characters with uppercase and lowercase letters, a digit, and a symbol. The hint below the password shows what is missing. **Create account** becomes available when both fields pass validation.
4. Select **Create account**. WinStack signs you in and opens an empty **My wins** stack. The example stacks on the account pages are illustrations.

### Sign out and return

Choose **Logout** in the header or **Settings → Sign out**. Reopening Home now takes you to `/login`.

To return, enter your username and password and select **Sign in**. Both fields are required. After an incorrect sign-in, the form keeps the username and clears the password.

Accounts belong to the database used by the running app. Register separately on a fresh local installation, even if you already use the hosted demo.

## Run locally

Install Git and the **.NET 10 SDK**. Run `dotnet --list-sdks` and check for a `10.0.x` entry. The first restore downloads NuGet packages. The browser also loads Bootstrap from jsDelivr.

```sh
git clone https://github.com/tejasveedighe/winstack.git
cd winstack
dotnet restore
dotnet build --no-restore
dotnet run --project WinStack --launch-profile http
```

Open [http://localhost:3000](http://localhost:3000). The checked-in HTTP profile starts the development server and may open the browser for you. A redirect to **Sign in** means the app is ready. You can run locally without Podman, PostgreSQL, an EF command-line tool, or a demo account.

Leave the terminal running while you use WinStack. Press **Ctrl+C** to stop it. To return later, run the last command from the repository root and sign in with the same account. By default, your accounts and history stay in `WinStack/data/winstack.db`.

If the terminal reports that port 3000 is already in use, use `dotnet run --project WinStack --launch-profile http --urls http://localhost:5080` and follow the listening address in the terminal.

## Record and organize wins

Try recording **Morning walk**. Select **Add Win**, enter the description (up to 500 characters), choose a color, then press Enter or select **Add**. The newest tile lands at the top and the count updates on impact. With reduced motion enabled the update is immediate.

| To do this | Choose |
| --- | --- |
| Correct or remove a win | Tile **⋯ → Edit**, **Change color**, or **Delete**. Confirm a deletion when prompted. |
| See earlier wins | **Load older wins** below the stack |
| Record something you do often | Tile **⋯ → Make default**, then select the preset in **Add Win** next time |
| Track a different activity | Bottom-right **+ → Add Stack**. Give it a name, for example **Reading**. |
| Start a fresh count for the same activity | **+ → Add Version**. Previous wins stay in **Stacks → Versions**. |
| Review your history | **Stats** for charts and replay, or **Stacks** to browse individual versions |
| Return home | **WinStack** in the header |

### Reusable wins and tile colors

On Home, open a tile’s **⋯** menu and choose **Make default**. The **Saving as reusable win** dialog shows the description and color. Choose **Save** to create a preset. Your stack count stays the same.

If similar presets exist, the dialog lists them with their colors. Choose **Cancel** to keep your presets unchanged or **Add anyway** to save another copy. Two descriptions match when either contains all the distinct whole words in the other. For example, “Morning walk” matches “Long morning walk” and “Walk, morning!” but “Run 5 km” and “Run 15 km” are separate.

In **Add Win**, the first three presets appear in their saved colors. If you have more, choose **Show more** to search all presets by description. Select a preset to fill in the description and color. You can change either for this win without changing the preset. To create a preset without logging a win, open **Regular Wins**, enter a description, choose an optional color, and select **Save template**. Use the color button beside a saved preset to recolor it or **Remove** to stop offering it in Add Win.

To recolor a tile, choose **⋯ → Change color**. In the color controls, choose a swatch, **Default**, or **Custom**. For a custom color, move the hue slider and drag the pin, or enter red, green, and blue values from 0 to 255. Choose **Apply** to use the previewed color or **Cancel** to keep the previous color.

### Stacks and versions

Deleting a win or removing a preset keeps its row in the database and hides it from the app. Deleted wins are excluded from the stack and its total. Wins previously created from a removed preset stay in the stack.

Creating a stack archives the previous stack with its wins. The new stack stays current after reload.

Open **Stacks** in the header to browse stacks in creation order. Use the side previews or dots to select a stack. With a dot focused, use the arrow keys to step through stacks and Home or End to jump to either end. The card shows when the stack was created, plus the win count and most frequent win description from its active version. Choose **Use** to make that stack current while staying on the carousel. If all stacks have been deleted, choose **Create your first stack** to resume tracking.

Choose **Versions** on a stack card to open its active version. Choose **Add version** to start an empty version immediately. It becomes active for that stack and keeps the same rollover schedule. Automatic rollovers create numbered versions of the same stack, including periods with zero wins. Stacks already stored before version tracking start at V1. Choose a chip or use the adjacent arrows to browse, and copy the numbered URL to reopen a specific version. Browsing leaves the active version unchanged. Select **Make v1 current** (or the corresponding version number) to resume adding wins there. This changes only that stack’s active version. The next rollover appends a new version after the highest existing number. Select **Back** to return to **Stacks**. Tile menus work in closed versions.

### Time zones and automatic rollover

Win numbers are positions in the current stack and close up after a deletion. Timestamps are stored in UTC. Win times and statistics use the browser’s local time zone by default. Under **Settings → Display time zone**, select a zone and choose **Apply time zone** to save it on this device. Each stack has a separate time zone for automatic rollover.

In **Add Stack**, choose **None**, **Daily**, **Weekly**, or **Monthly** under **Rollover period**. The default is **None**. To change a schedule, open **Stacks** and choose the gear on the stack card. Choose a period and select **Save**. Changing the period starts the new schedule in the period underway. Switching stacks leaves schedules unchanged.

WinStack checks for missed periods on load, when saving a win or preset entry, and every minute in the app process. Each stack uses its own rollover time zone, initially UTC. Select the zone in stack settings. Changing the zone resets the schedule anchor. Days start at local midnight, weeks start Monday at local midnight, and months start at local midnight on the first. Each scheduled stack keeps its name and gets one empty version for every boundary crossed, even while another stack is current. For example, opening a daily stack on Wednesday after Monday adds versions for Tuesday and Wednesday. Reloading again on Wednesday adds none.

## Statistics

Open **Stats** for all stacks or choose one stack across all its versions. Daily bars, the calendar and the cumulative line show the last 28 days. Empty days show zero without rankings. Top descriptions, hourly counts and the replay use the full visible history. Choose **Replay** to open the full-screen timelapse. Pause, resume or replay it, then use **Close** or Escape to return to Stats. Replay honors reduced motion.

## Backup and restore

Use **Settings → Download JSON** to transfer history between devices or providers. Back up the destination first. Select the JSON file (up to 64 MiB), confirm replacement and choose **Restore**. Export and restore cover only the signed-in user’s tracker data. A restore that conflicts with another user’s record IDs rolls back. The app does not expose whole-database downloads or manual database sync. Keep backups private.

The UTF-8 JSON object has `Format` equal to 1 and four arrays. IDs are GUIDs, timestamps are UTC ISO 8601 strings, and soft-deleted entries remain in the file. Owner IDs are cleared on export.

| Array | Fields |
| --- | --- |
| Stacks | Id, Name, CreatedAt, IsArchived, RollOverPeriod (0 none, 1 daily, 2 weekly, 3 monthly), RollOverAnchor, TimeZoneId, ActiveStackVersionId, UpdatedAt, Deleted |
| Versions | Id, StackId, VersionNumber (from 1), CreatedAt |
| Wins | Id, StackVersionId, CreatedAt, Description, Color, UpdatedAt, Deleted |
| RegularWins | Id, Description, Color, UpdatedAt, Deleted |

Exactly one visible stack must be active. Each version belongs to one stack. Each win references an existing version. Colors are nullable palette names or six-digit hex values. Restore validates links and identifiers before replacement.

## Live demo

[Open WinStack on Render](https://winstack-app.onrender.com/) · [Sign in directly over HTTPS](https://winstack-app.onrender.com/login)

- Username `tejasveedighe`
- Request the password privately from the project owner.

## Database and migrations

With the local run command, the app creates and migrates `WinStack/data/winstack.db` on startup. Set the `Storage__Directory` environment variable to use a different directory. Relative paths resolve from the app's content root. Stop the app before copying the database for a file-based backup.

### Schema changes for contributors

Skip this step when running an existing checkout. After changing the data model, generate migrations for both providers and review the generated files. Install the EF Core CLI once if needed. The last command applies the SQLite migrations manually.

```sh
dotnet tool install --global dotnet-ef --version 10.0.16
dotnet ef migrations add DescribeYourChange --project WinStack --context AppDbContext --output-dir Migrations
dotnet ef migrations add DescribeYourChange --project WinStack --context PostgresContext --output-dir Migrations/Postgres
dotnet ef database update --project WinStack --context AppDbContext
```

The SQLite migration groups existing rollover rows under their original stack name and preserves version numbers and wins. Back up the database before upgrading. The stack stores its schedule and active version ID. Wins belong to individual versions.

## Accounts and database configuration

Sign-in is required in every environment, including development. Serve remote deployments over HTTPS. Back up the database before upgrading. Startup applies the migration that allows one current stack per user.

- **Anyone who can reach the site can register.** Every account starts with its own empty **My wins** stack. Existing accounts keep their data. Legacy records without an owner remain in the database and are not assigned to anyone. Passwords require at least 12 characters including uppercase, lowercase, a digit and a symbol.
- Use `/login` to sign in or follow **Register** to create an account. The old `/account` link redirects to login. Choose **Logout** in the header or **Sign out** under **Settings**.

To verify isolation, register two accounts in separate browser sessions, add a distinct win and preset in each, then compare **Stacks**, **Stats** and **Download JSON**. Each session should show only its own data, including after signing out and back in.

SQLite is the default. Set `ConnectionStrings__Postgres` to use a dedicated PostgreSQL database as primary storage. Provide a connection with schema migration privileges and verified TLS. Configure secrets outside source control. The app applies the matching migrations on startup. For manual PostgreSQL updates, export the connection variable and use `dotnet ef database update --project WinStack --context PostgresContext`. Changing providers opens a separate database. Use JSON to move your data.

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

For local-only Compose access, change the port mapping to `127.0.0.1:8080:8080`. A reverse proxy should support WebSockets for the Blazor connection.

## Verification

After the local build, run `dotnet test --no-build` from the solution root. The xUnit service tests use fresh SQLite files and apply the checked-in EF Core migrations. The bUnit tests cover the carousel, preview rendering, and stack selection using the same SQLite setup. The browser smoke test below covers the JavaScript transitions and responsive layout.

The optional PostgreSQL integration test is skipped unless you set `WS_DISPOSABLE_PG` to the connection string for a fresh empty test database. The test writes data and leaves it for inspection. Use a new database each run.

With Podman Compose, run the test service on demand and list its saved reports.

```sh
podman compose run --rm --build winstack-tests
podman compose run --rm winstack-tests ls -l /test-results
```

The test command exits nonzero if tests fail. The `winstack-test-results` volume retains TRX reports with failure details after the test container is removed.

See the [Codex evidence pack](docs/codex-evidence.md) for lifecycle examples, model attribution, and verification results.

### Browser smoke test

Start with an empty storage directory. Open `/` and confirm it redirects to `/login`. On both sign-in and registration, check that five example stacks appear beside the form on desktop and above it on narrow screens. Verify the password requirements appear below the registration password field. Verify that **Create account** stays disabled until the username and password are valid. Try a weak password and check that the hint lists only missing requirements. Register, choose **Logout** and confirm that reopening Home requires sign-in.

On sign-in, check that clearing either field disables **Sign in**. Try an incorrect password and verify that the username stays filled and the password clears. Sign back in and check for “Add your first win!” and a zero count. Open **Add Win** and verify input focus, Tab containment, and Escape returning focus to the opener. Open it again, enter an accomplishment, select a custom color, check the preview, and submit with Enter. Confirm the prompt gives way to the foundation, the modal closes before the tile drops, and the count changes at impact. Add another tile and check contact, ripple, rebound, and final ordering. Then open the bottom-right **+** and choose **Add Stack**. Check that the drawer opens from the right, focuses the name field, and returns focus to **+** after Cancel or Escape. Reopen it, create a named stack, and verify that the old tiles fade out, the empty foundation drops into view, and the count resets to zero. Reload and confirm the name and empty foundation persist. Add a win and check that the count becomes one. With reduced motion enabled, verify that the change is immediate.

Choose **+ → Add Version** and confirm the stack name stays the same, the count resets to zero and the previous win remains visible in the earlier version.

At a viewport around 375 pixels wide, check that the header buttons, dialog and stack fit without horizontal scrolling. Repeat with reduced motion enabled and confirm the new tile appears without a drop, ripple, or rebound.

In **Custom**, drag the pin and verify the RGB values change. Enter 256 in one field and check that **Apply** is disabled. Press Escape and verify that **Add Win** stays open. Reopen the picker, apply RGB values 18, 52, 86 and check for `#123456`.

Choose **Make default** on a colored tile and confirm with **Save**. Repeat, check the matching presets, and cancel. Verify only one copy exists. Repeat with **Add anyway** and verify both copies appear and the stack count stays unchanged.

With four presets, check that three appear in their saved colors. Open **Show more**, try a search with no results, then search for the fourth preset and select it. Verify that the preset populates the dialog and that you can override its color. Use the tile menu to edit, recolor, and delete. Restart with the same storage directory and check that saved descriptions and colors persist.

Open **Stacks** after creating a second stack. Check that the current stack is selected and its dot has a ring. Browse with the side previews, dots, arrow keys, and Home and End. Verify that the carousel stops at both ends, that the dots fit at a narrow viewport, and that reduced motion uses a fade. Choose **Use** on the earlier stack and verify that the button and dot ring update on the carousel. Open the home page and reload to confirm it shows the selected stack.

In **Add Stack**, verify that the rollover dropdown defaults to **None** and lists all four periods. Create a stack with **Daily**, then open **Stacks** and choose the gear on its card and verify that the settings dialog shows **Daily**. Change the setting and cancel to confirm the saved value stays the same, then repeat and save to confirm it persists. With **Daily** saved, reload after the next local midnight and verify that the stack keeps its name and shows zero wins. Reload again and confirm there is just one new version per elapsed day. Check that the previous version retains its wins. Choose **Add version** and verify the next numbered version opens empty and stays active after reload.

After rollover, choose **Versions** and verify the latest chip is selected and marked **Current**. Open V1, edit a win through its tile menu, then paste the numbered URL into a new tab and confirm the edit persists. Delete the win and check that the count decreases. Check that dates appear below version numbers. Compare empty and tall versions at desktop width and at 375 pixels. The stack should rest on the bottom of the preview, tall stacks should scale to fit, and the pager should stay near the bottom of the viewport. Verify the preview animates on version changes and uses a short fade with reduced motion enabled. Browsing leaves the active version unchanged. Select **Make v1 current** (or the corresponding version number) to resume adding wins there. This changes only that stack’s active version. The next rollover appends a new version after the highest existing number. Select **Back** to return to **Stacks**.

### Troubleshooting

- **The page opens but the buttons stay disabled.** Keep the server running. Check browser network requests for failed Bootstrap imports from jsDelivr and the Blazor connection described below.
- **Your usual data is missing.** Check the signed-in username, the database provider shown in **Settings**, and the configured storage directory or mounted volume before restoring anything.
- **The database fails to migrate.** Keep a backup. If the file predates the replacement SQLite migration baseline, test the upgrade on a copy first. Older migration IDs can cause a table-already-exists error.

### Diagnose container requests

Open the app directly at `http://localhost:8080` and check that `/_framework/blazor.web.js` returns HTTP 200. Adding, editing and deleting wins requires a Blazor connection. If it works directly and fails through a reverse proxy, check that the proxy forwards the script URL and `/_blazor` requests, including WebSocket upgrades.

On Render (`RENDER=true`), the container sends output to the service logs. Check for `WinStack launching dotnet`, managed startup, the database provider, and completion of database checks before the listening address.

By default elsewhere, the container writes application output to `/logs/winstack.log`. Mount a named volume at `/logs` to retain it across container replacements. Read the file with `podman exec winstack-app tail -n 100 /logs/winstack.log`. The file is appended across restarts and does not rotate automatically.

## IIS release logs

A Release publish applies `WinStack/web.Release.config` to the base `web.config` and enables ASP.NET Core Module stdout logging under `logs/stdout_*.log`. Grant the IIS application pool identity write access to the deployed logs directory.

## Verify and package a release

On Linux with Bash, the .NET 10 SDK, curl, tar and sha256sum, run `./scripts/verify-release.sh` from the repository root. It builds Release, runs the tests, publishes to a temporary directory and starts WinStack on a random loopback port with fresh SQLite storage. Before packaging, it checks the Blazor and account scripts, anonymous redirects, weak-password rejection, registration, the first-win prompt, logout, incorrect credentials, and successful sign-in.

The script writes `TestResults/release.trx` and, on success, `TestResults/WinStack.tar.gz`. The GitHub Actions workflow runs on pushes, pull requests and manual dispatch and uploads available outputs as `winstack-release`.

To try the archive locally with the ASP.NET Core 10 runtime, extract it into a fresh directory and run from there.

```bash
demo=$(mktemp -d)
tar -xzf TestResults/WinStack.tar.gz -C "$demo"
(cd "$demo" && dotnet WinStack.dll --urls http://127.0.0.1:5080)
```

Open http://127.0.0.1:5080/register and follow the [challenge demo](docs/codex-evidence.md#one-month-challenge). The default SQLite demo data lives under the temporary directory.
