# Implementation status

Date: 2026-12-10. This increment adds native visual baseline verification on Windows 11 and Ubuntu 24.04/WSLg, in German/English and Light/Dark, with layout and keyboard refinements. The preceding live administration matrix remains documented separately.

## Delivered

- Platform-neutral Core extracted from the reference application without WinForms, old settings or legacy migration code.
- Avalonia workspace, connection dialog, schema navigation, independent query tabs, editor and dynamic result table.
- German/English resources and live language switching, including existing status messages and selected appearance options.
- Persisted System/Light/Dark and language preferences; theme-aware surfaces and syntax highlighting.
- Saved profiles for 1.x/OSS 2.x/Core 3: offline creation, credential-aware testing, editing, explicit local deletion confirmation and reconnect.
- Remembered credentials protected by Windows DPAPI CurrentUser or Linux Secret Service; metadata-only persistence for explicitly session-only credentials. No plaintext fallback or legacy import.
- Identity-bound secrets, atomic metadata replacement, exclusive writer locks, optimistic revision conflicts and a durable cleanup journal for failed/obsolete credential writes.
- Edits close only the affected session after durable storage succeeds; failed edits and cancelled deletion keep profiles and active tabs.
- Authenticated read-only probes before activating known OSS/Core resources, error redaction, asynchronous query execution and cancellation.
- Full cached exports independent of local preview search, with result cleanup when tabs close.
- Administration workspaces for 1.x schema/retention/CQs/backfill/accounts/server information, OSS buckets/explicit DBRP and Core databases/retention/tables/additive columns.
- Local validation, separate server-change confirmation, immutable session-bound operations, protected-resource guards and refresh gating after uncertain writes.
- Reproducible, authenticated live administration matrix with eight scenarios; empty 1.x database discovery and infinite-retention OSS/Core payload corrections.
- Native Windows/X11 baseline: 88 language/theme surface captures plus minimum-size and interaction evidence; corrected administration rows/navigation, form sizing/scrolling, Escape cancellation, small-window schema visibility and timestamp widths.
- Build, test and publish helpers, locked dependencies and preserved upstream attribution.

## Verification scope

Current Core/Desktop regression results, exact skips and eight passing real-server scenarios are recorded in the [live administration verification report](verification-live-administration.md). The [initial administration report](verification-administration.md) records the preceding fixture-only milestone. The Desktop suite includes HTTP mutation/read fixtures, offline parameter preparation, stale/cancelled confirmations and localized Headless forms for all three generations.

The [native visual baseline](verification-native-ui.md) now covers Windows 11 and real Ubuntu 24.04/WSLg/X11 windows in all four language/theme combinations, including administration forms and confirmation, with 103 screenshot records. Native typing, checkbox/password/scroll/Escape behavior was checked on both platforms. Full GNOME/KDE/Wayland, system theme notifications, file dialogs and broader DPI integration remain separate acceptance work. The isolated Linux suite also exercises a real Secret Service provider; it does not access the user's keyring.

Coverage percentages have not been measured. The pinned live administration matrix passes. Comparative table benchmarks, broader version/permission testing and clean desktop package installation remain open. No remote CI or deployment is claimed.

## Remaining work by milestone

1. Core extraction: initial acceptance passed; maintain regression coverage as UI work continues.
2. UI foundation: implemented; the native Windows/Ubuntu-WSLg baseline passes. GNOME/KDE/Wayland integration, broader editor behavior and comparative table benchmarks remain.
3. Query workflow: HTTP-fixture workflow implemented; live server matrix and broader native interaction coverage remain.
4. Secure persistent profiles: implemented and verified on Windows and with a real isolated Linux Secret Service. Native keyring prompt behavior under actual GNOME/KDE desktop sessions remains part of platform acceptance.
5. Administration: generation-specific Avalonia workspaces are implemented and covered by HTTP-fixture and Headless tests. The pinned eight-scenario live matrix passes. The native Windows/Ubuntu-WSLg representative dialog matrix passes. Full desktop integration, broader version/permission acceptance and the separate help/About surface remain.
6. Release qualification: Windows/Linux packages and build/test helpers exist; clean-system runs, graphical Linux acceptance, CI execution and the full release matrix remain.

The next acceptance work is full GNOME/KDE/Wayland and desktop-integration qualification plus a broader server/version matrix, plus remaining help/About UI. All documentation must remain in English; all user-facing UI additions need German and English resources from their first implementation.

See [secure profiles](profiles.md) for user workflows, Linux prerequisites, storage details and reproducible platform tests.

The [profile verification report](verification-profile-storage.md) records the exact checks and remaining target acceptance.

See [server administration](administration.md) for supported operations and review workflows.
