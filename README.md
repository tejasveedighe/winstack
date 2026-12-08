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
dotnet ef migrations add DescribeYourChange --project WinStack --output-dir Data/Migrations
dotnet ef database update --project WinStack
```

Win numbers are positions in the current stack and close up after a deletion. Timestamps are stored in UTC. The browser formats them using its locale and time zone.

## Run with Podman

With a Compose provider installed, run:

```sh
podman compose up --build -d
```

Open `http://localhost:8080`. The named volume mounts at `/data` and survives container replacement. Keep the volume when redeploying. Without a Compose provider, use:

```sh
podman build -t winstack -f Containerfile .
podman run -d --name winstack -p 127.0.0.1:8080:8080 -v winstack-data:/data -v winstack-logs:/logs winstack
```

WinStack has no authentication. Keep the listener on localhost or put it behind a private access layer. A reverse proxy should support WebSockets for the Blazor connection.

## Verification

The xUnit tests use fresh SQLite files and apply the checked-in EF Core migration. They cover validation, ordering, edits, deletes, totals, reopening the database, and loading older wins across timestamp ties.

For a browser smoke test, start with an empty storage directory. Confirm the foundation message, press Enter on a valid entry, and check that the first block appears and focus returns to the empty input. At a viewport around 375 pixels wide, verify that the form and stack fit without horizontal scrolling. Restart against the same storage directory and confirm the win remains.

### Diagnose container requests

Open the app directly at `http://localhost:8080` and check that `/_framework/blazor.web.js` returns HTTP 200. Adding, editing and deleting wins requires a Blazor connection. If it works directly and fails through a reverse proxy, check that the proxy forwards the script URL and `/_blazor` requests, including WebSocket upgrades.

The container writes application output to `/logs/winstack.log`. Mount a named volume at `/logs` to retain it across container replacements. Read the file with `podman exec winstack-app tail -n 100 /logs/winstack.log`. The file is appended across restarts and does not rotate automatically.

## IIS release logs

A Release publish applies `WinStack/web.Release.config` to the base `web.config` and enables ASP.NET Core Module stdout logging under `logs/stdout_*.log`. Grant the IIS application pool identity write access to the deployed logs directory.
