# Native visual review

Date: 2026-12-10. Scope: the Avalonia desktop and administration UI in `C:/repos/InfluxDBAvaloniaStudio`, branch `main`. Changes and evidence are local; no commit or push.

## Target acceptance

The **native visual baseline is VERIFIED** on Windows 11 Pro (10.0.26300, build 26300) and Ubuntu 24.04.4 LTS under WSL2/WSLg using the application's **X11 backend**. German/English and Light/Dark were inspected in actual OS windows, with native window chrome, text rasterization, scrollbars, editor and ProDataGrid. These are not Avalonia Headless screenshots.

The Linux target is a real Ubuntu process displayed by WSLg; it is **not a GNOME/KDE desktop qualification or a test of Avalonia's Wayland backend**. Those acceptance items remain open. Linux window decorations are controlled by the window manager and can remain light while application content is dark.

| Native target | German / Light | German / Dark | English / Light | English / Dark |
|---|---|---|---|---|
| Windows 11 | PASS | PASS | PASS | PASS |
| Ubuntu 24.04 / WSLg / X11 | PASS | PASS | PASS | PASS |

## Reviewed surfaces and evidence

Eleven representative states were inspected for each of the eight target/language/theme combinations, giving **88 baseline screenshots**:

| Surface | Inspected content |
|---|---|
| Main workspace | Navigation, connection/resource selection, welcome state, language/theme selections, footer/status |
| 1.x administration | Section navigation, data table, action toolbar, selected resource details and server context |
| OSS administration | Buckets, generation hint, action toolbar, IDs and retention in resource details |
| Core administration | Databases/retention, protected entry, action toolbar and resource details |
| 1.x parameters | Complex CQ form with identifiers, multiline expressions/tags, fill selection and resampling fields |
| OSS parameters | Bucket name and retention in seconds |
| Core parameters | Database name and infinite/positive retention guidance |
| Server-change confirmation | Endpoint, target, action, generated InfluxQL, warning and separate Apply/Cancel buttons |
| Connection settings | Profile fields, generation selector, masked credential field, scrolling and footer actions |
| Profile management | Empty profile state, localized headings, footer and action area |
| 1.x user parameters | Password field and administrator checkbox |

Eight additional main-window screenshots cover the 1050 × 700 minimum client size. Six interaction screenshots record Windows/Linux password masking, reaching the final CQ field and executing a query with a timestamp/text/numeric result table. Windows has an additional native live language/theme-switch screenshot. **103 evidence images** are retained, with a SHA-256 manifest at `artifacts/native-review/screenshots-manifest.json`; image files are under `artifacts/native-review/screenshots/`. Artifacts are ignored by Git.

The review covers shared dialog templates and representative generation-specific forms. It is not a claim that every individual retention/DBRP/table field combination received a separate native screenshot. The broader action matrix remains covered by the [live administration suite](verification-live-administration.md) and Headless/HTTP regression tests.

Local examples retained with the documentation: [Windows administration, German/Dark](images/native-windows-admin-de-dark.png) and [Ubuntu query results, English/Dark](images/native-linux-query-en-dark.png).

## Native interaction checks

- Windows: typed and replaced editor text, ran a query, inspected dynamic timestamp/text/numeric columns and German umlauts, populated a synthetic password, verified masking, used Tab and Space on the checkbox, cancelled with Escape, and focused the final resampling field to verify automatic scrolling.
- Ubuntu/X11: directly entered and executed the same query; inspected the actual X11 client capture, including complete timestamps after correction; verified password masking, Tab/Space, Escape and automatic scrolling to the last CQ input.
- Windows: changed the running UI from English/Dark to German/Light through the actual comboboxes and verified live labels, status and colors. Linux screenshots verify all four startup preference combinations. Native Linux runtime combobox switching is not signed off by this report; it remains part of full desktop acceptance.

Windows interaction used the Computer Use APIs. WSLg exposes only a generic Windows accessibility pane, so the detailed Linux input checks used `xdotool` against the uniquely identified native X11 review window, with direct `import -window` captures. The Ubuntu package manager was allowed to finish its own pending update before installing the small X11 test dependency; no package lock was removed or bypassed. Native screenshot geometry and X11 client coordinates differ, so Windows/WSLg screenshot coordinates must not be blindly reused as X11 client coordinates.

## Corrected findings

1. **Oversized administration rows:** pretty-printed metadata expanded a single row into a large block. Rows now have a consistent 40-pixel height and a single-line summary, while the separate details panel retains the full formatted value.
2. **German navigation wrapping:** Linux font metrics caused awkward breaks in long administration names. The navigation column is now 260 pixels wide; the corrected 1.x, OSS and Core layouts were re-inspected.
3. **Scrollbar overlap:** input controls reached the scrollbar edge. Parameter and connection scroll viewers now reserve 12 pixels on the right.
4. **Excessive space in short forms:** two-field dialogs used the same tall window as a CQ form. Parameter windows now choose a bounded initial height from their actual inputs, while retaining resize and scroll support.
5. **Keyboard cancellation:** parameter and confirmation Cancel buttons now support Escape. Escape was exercised natively on both platforms without sending a mutation.
6. **Schema hidden at minimum height:** the connections list consumed the available sidebar height. Connection and schema lists now share the remaining height with a cap on the connections row; the schema remains visible at 1050 × 700 on both platforms.
7. **Clipped Linux timestamps:** the fixed 180-pixel query column clipped timestamps with Linux font metrics. Timestamp columns now start at 320 pixels and remain user-resizable. A fresh native Linux query confirms complete timestamp display.

No critical rendering failure remains in the reviewed baseline. Lower fields in long forms intentionally require scrolling; the action footer remains available.

## Reproduction

The development-only [native review host](../tools/NativeReview/README.md) loads the production App resources, views, view models, editor and grid with deterministic loopback HTTP fixtures. It uses unique temporary profile/preference directories and synthetic credentials. It neither imports nor accesses existing user profiles/keyrings and does not connect to real or production InfluxDB servers. It is not included in the product publish output.

```powershell
dotnet restore tools/NativeReview --locked-mode
dotnet publish tools/NativeReview -c Release -r win-x64 --self-contained false -o artifacts/native-review/win-x64
dotnet publish tools/NativeReview -c Release -r linux-x64 --self-contained true -o artifacts/native-review/linux-x64
./tools/start-native-review.ps1 -Scene admin -Generation 1
./tools/start-native-review.ps1 -Scene input -Generation 2
./tools/start-native-review.ps1 -Scene main -Minimum
```

The matrix launcher assumes this checkout path and an installed `Ubuntu` WSL distribution with WSLg. It closes earlier review-host instances from this checkout before launching the next group. Direct one-window examples and valid scenes are documented in the host README. Successful rendering does not replace the real-server checks recorded separately.

## ECC verification

| Check | Result |
|---|---|
| Native visual baseline | PASS on both stated targets; 88 baseline images plus supplementary evidence |
| Build / types | Debug build and Release builds/publishes pass with warnings as errors, including compiled XAML |
| Formatting | Scoped Desktop whitespace verification passes |
| Windows regression | Core 97 passed; Desktop 94 passed, 11 expected skips (8 harness-only live cases and 3 Linux-only cases) |
| Linux regression | Core 97 passed; Desktop 96 passed, 9 expected skips (8 harness-only live cases and Windows DPAPI) |
| Package audit | No known vulnerable direct/transitive packages in current NuGet feeds; no new product dependency |
| Publication | Updated Windows/Linux x64 product output under `artifacts/publish/` |
| Isolation / cleanup | Reference repository unchanged; only synthetic review hosts/fixtures used; review windows/processes closed |

Final Windows Desktop TRX is under `artifacts/tests/native-review/`. Linux TRX reports are under `artifacts/linux-secret-service-tests/`. Coverage percentages were not measured. No CI, deployment, NAS access or full release acceptance is claimed.

## Remaining platform acceptance

- Real GNOME and KDE sessions, native Wayland, desktop theme-provider notifications and manual overrides during an OS theme change.
- Native Linux live combobox switching, clipboard and system file dialogs, keyring prompts, multiple-monitor/DPI transitions and a wider resolution matrix.
- Clean-system packages, exhaustive accessibility/screen-reader review and the broader table/editor workload benchmark.

## ECC self-evaluation

| Axis | Score | Evidence / improvement |
|---|---|---|
| Accuracy | 4/5 | Actual Windows/X11 windows and direct interaction captures support the baseline; no GNOME/KDE/Wayland claims are made. |
| Completeness | 4/5 | Both languages/themes, shared dialogs and native interactions reviewed; full desktop integration remains separate acceptance. |
| Clarity | 4/5 | Exact targets, representative surfaces, corrections and evidence paths recorded; this is a baseline rather than exhaustive release qualification. |
| Actionability | 4/5 | Isolated review host, launcher and repeatable build commands are available; WSLg or a Linux display server is required. |
| Conciseness | 4/5 | Product changes address observed layout defects; a small separate host avoids adding test modes to the product. |

Overall: **4.0/5**. Follow-ups: GNOME/KDE/Wayland integration; clipboard/file-dialog and DPI acceptance; clean-system qualification. Self-check: the user can distinguish the completed native baseline from the outstanding desktop/release matrix.
