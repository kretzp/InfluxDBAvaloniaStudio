# Architecture and provenance

## Projects

- `InfluxDBAvaloniaStudio.Core` targets net10.0. It contains the reused `CymaticLabs.InfluxDB.Data` models, HTTP adapters, capability gates, parsers, result cache and exporters. It has no WinForms or Avalonia dependency.
- `InfluxDBAvaloniaStudio.Desktop` targets net10.0 and uses Avalonia 12.2.1, CommunityToolkit.Mvvm 8.4.0, AvaloniaEdit 12.0.0 and ProDataGrid 12.2.0.1. Compiled XAML bindings connect views to view models. Runtime-created result columns use indexer bindings.
- `InfluxDBAvaloniaStudio.Core.Tests` preserves selected UI-independent xUnit 2 HTTP/session/TLS/result/administration tests.
- `InfluxDBAvaloniaStudio.Desktop.Tests` uses Avalonia Headless and xUnit 3, as required by the Avalonia 12 headless package. It exercises actual XAML, localization, themes and loopback HTTP query workflows.

## Ownership and behavior

A connection view model owns its session. Every query tab retains that session and its original resource. Changing the sidebar selection never redirects an existing tab. Disconnecting closes tabs for that connection before disposing the session.

A query tab owns its cancellation source and cached result. Replacing a successful result disposes the previous cache. Closing a running tab cancels its request, suppresses late publication and disposes any result once the operation unwinds. Exports run off the UI thread and retain their result until they finish or cancel.

The result view only reads `PreviewRows`. Complete JSON and CSV exports use the Core cache. Search is local to the preview. The current preview budget and response limits are inherited from Core.

Localization resources live in `Resources/en.json` and `Resources/de.json`; startup validates that both dictionaries contain the same keys. `LocalizedStatus` retains message identity so existing status messages update on language changes. Server-originated error details remain original text with localized application context.

`AppearanceService` maps System/Light/Dark to Avalonia Default/Light/Dark. Theme-aware semantic resources and editor highlighting follow the active variant. Settings writes use a temporary file followed by replacement. Corrupt preferences fall back to defaults and are preserved until a subsequent explicit preference change saves a new file.

## Component decision

ProDataGrid 12.2.0.1 is the provisional result control. Its package restores alongside Avalonia 12.2.1, the XAML styles load, and a dynamic result view passes headless tests on Windows and Linux. The package declares MIT licensing. AvaloniaEdit 12.0.0 also declares MIT licensing.

The complete comparative table benchmark and advanced filtering/grouping assessment remain open. No claim has been made that all ProDataGrid capabilities are exposed in this UI. TreeDataGrid v12 requires a commercial Avalonia license; no paid dependency has been added.

## Source provenance

Original project: [meverett/InfluxDBStudio](https://github.com/meverett/InfluxDBStudio).

Local reference: `C:/repos/InfluxDBStudio`, revision `03d3b74fcf676549dd7dbbe68b11d6e62ca3e991`.

Copied Core source files come from `src/CymaticLabs.InfluxDB.Studio/Data/`, excluding `SettingsRepository.cs` and `ProtectedSettingsStore.cs`. Existing namespaces were retained to minimize behavioral changes. The copied upstream MIT license is in `licenses/InfluxDBStudio-MIT.txt`, copyright 2016 CymaticLabs. The source assembly additionally attributes Michael Everett/Cymatic Labs, 2017.

Selected tests and fixtures were copied from the same reference. WinForms/Scintilla UI tests and tests tied to old-settings migration were excluded; their behavior must be covered by new UI tests as the relevant features are implemented. The source repository was not modified.

No existing user configuration, credentials or application cache was imported. No NAS repository was created and no push was performed.

## Persistent connection profiles

`Services/Profiles` contains allowlisted metadata, the profile repository and OS credential adapters. The repository is independent of views and takes an `ICredentialVault`, allowing filesystem and lifecycle tests to use a deterministic fake while platform tests exercise real DPAPI and Secret Service.

`MainViewModel.Profiles` owns the saved-profile list and management operations. Active sessions remain separate from saved metadata. `ProfileManagerWindow` lists profiles; `ConnectionDialog` handles save/test/connect and editing; `DeleteProfileDialog` provides explicit local deletion confirmation. Changes close only the affected session after durable storage succeeds.

For the storage protocol, keyring requirements, recovery behavior and test commands, see [secure profiles](profiles.md).

## Administration workspace

`AdministrationViewModel` owns the generation-specific sections, scope, rows and capability checks. A parameter form produces an immutable, session-owned `PendingAdminMutation`. Confirmation is separated from preparation; execution verifies ownership, selection version, capability and session lifetime again. Used mutations cannot be replayed. A failed/uncertain mutation blocks writes until a successful read refresh.

OSS/Core mutations use the existing typed administration services and their session-owned resource snapshots. OSS additionally checks current bucket/mapping identity before writes. V1 uses quoted identifiers/literals and the streaming query transport for generated statements and scoped metadata reads. Small administration results use an 8 MiB cache budget that is disposed after consumption.

Three copied Core files were adapted for this milestone: `QueryModel.cs` adds an explicit V1 administration request factory with an allowlisted operation capability; `V1Session.cs` checks that capability in addition to query access; `V1QueryReader.cs` permits these requests to omit `db` for server-level administration. Ordinary queries still require a database, and OSS compatibility requests cannot omit their resource. This enables creation of the first database without weakening ordinary query validation. The reference repository remains unchanged.

New parameter/confirmation windows use the existing theme resources and bilingual localizer. Their password editors have a single masked input; confirmation descriptions omit secret values. The shared ProDataGrid displays administration rows; protocol metadata retains its original technical names.

## Live administration compatibility fixes

The administration database list now uses the typed V1 transport, which handles missing/empty series on a completely empty server. Two additional copied Core files have functional adaptations: `V2Administration.cs` sends an explicit zero expire rule for infinite retention updates while preserving shard-group duration; `CoreAdministration.cs` omits `retention_period` when creating an infinite-retention database. These payload distinctions are verified against actual OSS 2.7.12 and Core 3.12.0. See the [live verification report](verification-live-administration.md).

## Native review and layout acceptance

The development-only `tools/NativeReview` executable inherits the production App resources and composes production windows against deterministic loopback administration fixtures and isolated temporary preferences/profiles. It uses platform detection and real native windows, without Avalonia Headless or a product test-mode flag. It is excluded from product packaging.

Administration tables use bounded rows with a single-line metadata summary and retain full text in the details panel. Parameter windows size initially to their inputs, with bounded height, scroll padding and Escape cancellation. Sidebar lists share available height so a minimum-size window preserves schema access. Query timestamp columns start wider to accommodate native Linux font metrics; column resizing and typed sorting remain available.

See [native visual verification](verification-native-ui.md) for precise Windows/Ubuntu-WSLg coverage and remaining desktop acceptance.
