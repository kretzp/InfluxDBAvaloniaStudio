# InfluxDB Avalonia Studio

A .NET 10 / Avalonia UI port of InfluxDB Studio for Windows and Linux.

This repository contains an initial working application, not the completed port. It starts with an empty configuration and does not import profiles from the original application.

## Current functionality

- German and English interface, with live switching and a saved language preference.
- System, Light and Dark appearance, with a saved preference. System mode follows the OS through Avalonia.
- A modern workspace with connection navigation, independent query tabs and an adjustable editor/results split.
- InfluxDB 1.x, OSS 2.x and Core 3 sessions, schema discovery and InfluxQL/Flux/SQL queries according to server capabilities.
- AvaloniaEdit syntax highlighting and a ProDataGrid result view with dynamic columns, typed values, preview search, selection, column controls and a frozen first column.
- Asynchronous execution, cancellation, bounded result previews, complete cached JSON export and selected-table CSV export.
- Generation-specific administration dialogs for 1.x databases/schema/users/CQs/backfill, OSS buckets/DBRP and Core databases/tables/columns.
- Secure persistent profiles, identity-bound credentials, concurrent-instance conflict detection and retryable credential cleanup.

Connection profiles can be saved, edited, deleted and reconnected through **Manage connections**. Remembered credentials use Windows DPAPI for the current user or Linux Secret Service; credentials are never written to the profile JSON. Disable **Remember credentials securely** for session-only credentials. Language and appearance preferences remain in `InfluxDBAvaloniaStudio/preferences.json` under the platform's local application data directory. See [secure profiles and connection management](docs/profiles.md). Open **Administration** for generation-specific server management. See [server administration](docs/administration.md) for supported operations and confirmation behavior.

## Build and run

Install a stable .NET 10 SDK. From the repository root:

```powershell
./build.ps1
./tools/test.ps1

dotnet run --project src/InfluxDBAvaloniaStudio.Desktop --no-build
```

The equivalent commands on Linux are:

```bash
dotnet restore --locked-mode
dotnet build --no-restore -warnaserror
dotnet test --no-restore -warnaserror
dotnet run --project src/InfluxDBAvaloniaStudio.Desktop --no-build
```

To create a profile, choose **Add connection** (or open **Manage connections**), select the server generation and enter the server URL. For 1.x, leave the username empty for anonymous access or provide username/password. OSS 2.x needs a token and organization; Core 3 needs a token. A known bucket/database can avoid discovery where supported by the adapter. Choose **Save** for offline profile creation or **Save & connect** to open a session. Saved profiles are loaded without automatically connecting or unlocking a keyring. Reconnect using **Manage connections → Connect**. Select a database/bucket in the sidebar and choose **New query**.

The application sends queries to your selected server. Query results are read-only in the table; queries themselves can change server data if your account permits it. Preview search and sorting apply to loaded rows. Exports read the complete cached response, independent of preview search. Partial server responses remain marked as partial in JSON exports.

## Publish

```powershell
./tools/publish.ps1 -Runtime win-x64
./tools/publish.ps1 -Runtime linux-x64
```

Deploy the entire output directory under `artifacts/publish/`. These packages require the .NET 10 runtime; they are not single-file or self-contained distributions.

Linux requires a graphical desktop and Avalonia's native dependencies. Remembered credentials additionally require `libsecret-tools` (`/usr/bin/secret-tool`), a session D-Bus and a running Secret Service provider such as GNOME Keyring. Builds and automated headless tests have been exercised in a Linux SDK container. Actual GNOME/KDE theme detection, X11/Wayland behavior, native file dialogs and desktop packaging still require qualification; container tests do not establish that acceptance.

## Development and verification

- [Implementation status and remaining milestones](docs/implementation-status.md)
- [Architecture and source provenance](docs/architecture.md)
- [Secure profiles and connection management](docs/profiles.md)
- [Server administration](docs/administration.md)
- [Initial administration verification](docs/verification-administration.md)
- [Live administration verification](docs/verification-live-administration.md)
- [Native visual verification: Windows and Ubuntu/WSLg](docs/verification-native-ui.md)

Run `./tools/test-live-administration.ps1` to exercise the dialogs against disposable, authenticated InfluxDB 1.8.10 / OSS 2.7.12 / Core 3.12.0 containers. Docker Desktop with a Linux engine is required. Normal tests skip these live cases outside the isolated harness.

All project documentation is written in English. The application UI supports German and English. Local planning documents are stored under `plan/`, which is ignored by Git and is not included in clones.

## Credits and license

This port builds on [InfluxDB Studio by meverett and its contributors](https://github.com/meverett/InfluxDBStudio). Thank you for the original application and the foundation it provides.

The project is distributed under the [MIT license](LICENSE). Reused InfluxDB Studio sources retain their original [CymaticLabs MIT notice](licenses/InfluxDBStudio-MIT.txt). Additional upstream assembly attribution credits Michael Everett/Cymatic Labs (2017); see the provenance document. Third-party dependencies retain their respective licenses.
