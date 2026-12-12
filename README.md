# WinStack

**No goals. No streaks. Just wins.**

WinStack is a single-user accomplishment tracker. Record what you have already done and watch the newest win settle onto your stack.

## Run locally

Install the .NET 10 SDK, then run these commands from the repository root.

```sh
dotnet restore
dotnet build --no-restore
dotnet test --no-build
dotnet run --project WinStack --no-launch-profile --urls http://localhost:5080
```

Open `http://localhost:5080`. Record a win with Enter or **Stack a win**. Use **Edit** to correct a description and **Delete** to remove an entry after confirmation. **Load older wins** appends the next group to the bottom of the stack.

## Database and migrations

The app creates and migrates `WinStack/data/winstack.db` on startup. Set the `Storage__Directory` environment variable to use a different directory. Relative paths resolve from the app's content root. Stop the app before copying the database for a file-based backup.

To create and apply a migration manually, install the EF Core CLI and run these commands from the repository root.

```sh
dotnet tool install --global dotnet-ef --version 10.0.14
dotnet ef migrations add DescribeYourChange --project WinStack --output-dir Migrations
dotnet ef database update --project WinStack
```

Win numbers are positions in the current stack and close up after a deletion. Timestamps are stored in UTC. The browser formats them using its locale and time zone.

In **Add Stack**, choose **None**, **Daily**, **Weekly**, or **Monthly** under **Rollover period**. The default is **None**. To change the current stack’s schedule, choose **Menu** → **Settings** on the home page. For another stack, use the gear button on its **Stacks** card. Choose a period and select **Save**. Changing the period starts the new schedule in the period underway. Switching stacks leaves schedules unchanged.

WinStack checks for rollover when the app opens or reloads in the browser. Boundaries use the browser’s time zone. Days start at local midnight, weeks start Monday at local midnight, and months start at local midnight on the first. Each scheduled stack keeps its name and gets one empty version for every boundary crossed, even while another stack is current. For example, opening a daily stack on Wednesday after Monday adds versions for Tuesday and Wednesday. Reloading again on Wednesday adds none.

The SQLite migration groups existing rollover rows under their original stack name and preserves version numbers and wins. Back up the database before upgrading. The stack stores its schedule and active version ID. Wins belong to individual versions.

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

The container writes application output to `/logs/winstack.log`. Mount a named volume at `/logs` to retain it across container replacements. Read the file with `podman exec winstack-app tail -n 100 /logs/winstack.log`. The file is appended across restarts and does not rotate automatically.

## IIS release logs

A Release publish applies `WinStack/web.Release.config` to the base `web.config` and enables ASP.NET Core Module stdout logging under `logs/stdout_*.log`. Grant the IIS application pool identity write access to the deployed logs directory.
