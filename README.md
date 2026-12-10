# InfluxDB Avalonia Studio

Explore your InfluxDB databases, write queries and manage server resources from a desktop workspace for **Windows and Linux**. Built with **.NET 10 and Avalonia UI**, with **English/German** language switching and **System, Light and Dark** appearance.

![Query editor, schema search and results in the light theme](docs/images/readme/query-light.jpg)

*All screenshots show the actual Windows application views in English with Light appearance and synthetic example data. The review host uses isolated local fixtures; the `Review` labels identify those examples.*

This is an actively developed port. It starts with a fresh configuration; existing profiles from the original application are not imported. Windows and Ubuntu/WSLg X11 have a native visual baseline. Full GNOME/KDE, native Wayland and clean-system packaging acceptance remain open. See [implementation status](docs/implementation-status.md) and [native verification](docs/verification-native-ui.md).

## What you can do

- Connect to InfluxDB **1.x**, **OSS 2.x** and **Core 3** in the same workspace.
- Save connection profiles and optionally remember credentials securely.
- Browse measurements/tables, filter their names and open queries with a click.
- Work in independent query tabs using InfluxQL, Flux or SQL as supported by the server.
- Resize the schema sidebar, editor/results split and result columns.
- Inspect typed results with syntax highlighting, preview search, sorting and a frozen first column.
- Cancel running queries and export cached results to CSV or JSON.
- Use generation-specific administration dialogs with a review step before applying changes.

## Build and start

Install a stable **.NET 10 SDK**. The repository's `global.json` selects .NET 10 and allows newer stable feature bands. Run the following commands from the repository root.

### Windows

```powershell
./build.ps1
dotnet run --project src/InfluxDBAvaloniaStudio.Desktop --no-build
```

### Linux

Use a graphical desktop with Avalonia's native dependencies installed.

```bash
dotnet restore --locked-mode
dotnet build --no-restore -warnaserror
dotnet run --project src/InfluxDBAvaloniaStudio.Desktop --no-build
```

For remembered credentials, Linux additionally needs `libsecret-tools` (`/usr/bin/secret-tool`), a session D-Bus and a running Secret Service provider such as GNOME Keyring. Without secure storage, leave **Remember credentials securely** disabled and enter credentials again when reconnecting in a later session.

## Quick start

1. Choose **English** under **Language** and **Light** under **Appearance** in the top-right corner.
2. Click **Add connection** on the welcome screen or **+** above the connection list.
3. Enter a connection name, select the InfluxDB generation and enter the server URL and credentials.
4. Choose **Test connection**, then **Save & connect**.
5. Select a database or bucket in the sidebar and click **Load schema**.
6. Click a measurement or table under **Schema** to open and execute a query in a new tab.

![Welcome workspace in the light theme](docs/images/readme/workspace-light.jpg)

## Create and manage connections

![Connection settings in the light theme](docs/images/readme/connection-light.jpg)

The required settings depend on your server:

| Server | Authentication | Resource settings |
|---|---|---|
| InfluxDB 1.x | Username/password, or leave the username empty for anonymous access | Select a database after connecting |
| InfluxDB OSS 2.x | API token and organization name or ID | Optionally specify a known bucket; DBRP settings are used for compatible InfluxQL access |
| InfluxDB Core 3 | API token | Optionally specify a known database |

Use the complete server URL, for example `http://localhost:8086`. Enter the endpoint where your server is actually listening.

- **Test connection** checks the current settings.
- **Save** creates or updates the profile without opening a session.
- **Save & connect** saves the profile and opens a session.
- **Manage connections** lets you reconnect, edit or delete saved profiles.
- **Disconnect** closes the selected session and its query tabs.

Saved profiles load at startup without automatically connecting or unlocking a keyring. Credentials are stored with Windows DPAPI for the current user or Linux Secret Service, never in the profile JSON. Disable **Remember credentials securely** to save connection details without retaining the password/token across sessions. See [secure profiles and connection management](docs/profiles.md).

## Browse, search and query a schema

Select the connection and database/bucket, then choose **Load schema**. The list shows measurements or tables for that resource.

Type part of a name in **Filter schema …** to narrow the list immediately. Matching ignores case and leading/trailing whitespace. Clear the field to show all loaded entries again. Filtering is local and does not send an additional server query; each connection keeps its search text during the session.

Click an entry to open a new tab and run a generated query. Existing tabs and unsaved query text remain unchanged:

| Server | Generated query |
|---|---|
| InfluxDB 1.x | InfluxQL `SELECT * FROM "measurement" LIMIT 100` |
| InfluxDB OSS 2.x | Flux query for the selected bucket and measurement, using the last hour and `limit(n: 100)` |
| InfluxDB Core 3 | SQL `SELECT * FROM "table" LIMIT 100` |

The limit applies per result series/table. If an OSS measurement has no points in the last hour, widen `range(start: -1h)` in the editor and run the query again.

**Resize the workspace:** drag the vertical separator between the sidebar and query pane left or right. Minimum widths keep both panes usable. Drag the horizontal separator inside a query tab to adjust the space used by the editor and results.

## Write queries and inspect results

Choose **New query** to start with a fresh editor, or edit the query generated by a schema click. Each tab stays bound to its original connection and database/bucket.

1. Select the query language supported by the connection.
2. Enter or edit the query.
3. Click **Run query**. Use **Cancel** to interrupt execution.
4. Select a result table from the dropdown if the response contains several tables.
5. Use **Search loaded preview…** to filter visible result rows.

Click column headers to sort loaded rows. Drag column boundaries to change widths and drag headers to reorder columns. The first column stays frozen during horizontal scrolling. Result cells are read-only; queries can still modify server data when the server language and your permissions allow it.

The preview is bounded. Its search and sorting apply to loaded preview rows, rather than issuing a new server query.

### Export

- **Export table CSV** exports the selected result table from the cached response.
- **Export all JSON** exports all cached tables, including typed values and response metadata.

Exports do not rerun the query and are independent of preview filtering. A server response marked as partial remains partial in the JSON export.

## Administer your server

Select an active connection and choose **Administration**. The available sections follow the server generation and its capabilities. Select a resource, inspect its details and use **Refresh** when changing the scope.

### InfluxDB 1.x

Manage databases, retention policies, measurements, series, continuous queries, backfill, running queries, users and database privileges. Inspect tag/field metadata, diagnostics and server statistics.

![InfluxDB 1.x administration in the light theme](docs/images/readme/administration-v1-light.jpg)

### InfluxDB OSS 2.x

Create and manage buckets, retention and explicit DBRP mappings. System buckets and virtual mappings are read-only. Retention uses whole seconds; `0` means infinite retention.

![InfluxDB OSS 2.x bucket administration in the light theme](docs/images/readme/administration-v2-light.jpg)

### InfluxDB Core 3

Create and manage databases, retention and tables. Add tags and fields to tables. Core retention accepts `none` or a positive duration such as `30d`; zero is invalid. Existing column names and types cannot be changed through the additive table editor.

![InfluxDB Core 3 administration in the light theme](docs/images/readme/administration-v3-light.jpg)

### Review a change before applying it

1. Choose the action and enter its parameters.
2. Click **Review change** to inspect the endpoint, target and proposed operation.
3. Click **Apply change** to submit it, or cancel to leave the server unchanged.

The server's permissions remain authoritative. Resource renames/deletions do not rewrite saved profiles or retarget existing query tabs. See [server administration](docs/administration.md) for all operations, retention parameters and backfill behavior.

## Language and appearance

Change **Language** to **English**, **Deutsch** or **System**. Change **Appearance** to **Light**, **Dark** or **System**. Explicit Light/Dark choices override the OS setting; System delegates theme selection to Avalonia's platform integration. Language and appearance update while the application is open and are saved for the next start.

Preferences are stored in `InfluxDBAvaloniaStudio/preferences.json` under the platform's local application data directory. Full Linux desktop theme-change integration remains part of the outstanding platform acceptance.

## Test and publish

Run the regression suite on Windows:

```powershell
./tools/test.ps1
```

Or on Linux:

```bash
dotnet test --no-restore -warnaserror
```

Create platform-specific output with PowerShell (PowerShell 7 is needed to run these scripts on Linux):

```powershell
./tools/publish.ps1 -Runtime win-x64
./tools/publish.ps1 -Runtime linux-x64
```

Deploy the **entire** corresponding directory under `artifacts/publish/`. These packages require the **.NET 10 runtime** and are neither single-file nor self-contained. On Windows, run `InfluxDBAvaloniaStudio.Desktop.exe`; on Linux, run `./InfluxDBAvaloniaStudio.Desktop` from the published directory.

To exercise administration against disposable authenticated InfluxDB instances, run `./tools/test-live-administration.ps1`. It requires Docker Desktop with a Linux engine. Ordinary test runs skip the live cases outside this harness. See [live verification](docs/verification-live-administration.md) for the tested server versions and results.

## Further documentation

- [Implementation status and remaining milestones](docs/implementation-status.md)
- [Architecture and source provenance](docs/architecture.md)
- [Secure profiles and connection management](docs/profiles.md)
- [Server administration](docs/administration.md)
- [Administration verification](docs/verification-administration.md)
- [Live administration verification](docs/verification-live-administration.md)
- [Native visual verification: Windows and Ubuntu/WSLg](docs/verification-native-ui.md)
- [Native review host and screenshot reproduction](tools/NativeReview/README.md)

All project documentation is written in English. Local planning documents are stored under `plan/`, which is ignored by Git and is not included in clones.

## Credits and license

This port builds on [InfluxDB Studio by meverett and its contributors](https://github.com/meverett/InfluxDBStudio). Thank you for the original application and the foundation it provides.

Distributed under the [MIT license](LICENSE). Reused InfluxDB Studio sources retain their original [CymaticLabs MIT notice](licenses/InfluxDBStudio-MIT.txt). Additional upstream assembly attribution credits Michael Everett/Cymatic Labs (2017); see [source provenance](docs/architecture.md). Third-party dependencies retain their respective licenses.
