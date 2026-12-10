# Administration verification

Date: 2026-12-10. Scope: generation-specific Avalonia administration workspaces in `C:/repos/InfluxDBAvaloniaStudio`.

This is the historical fixture-only milestone report. The later [live administration report](verification-live-administration.md) supersedes its test counts and live-server acceptance status.

## ECC verification results

| Check | Result | Evidence |
|---|---|---|
| Locked restore | PASS | `build.ps1`, `tools/test.ps1` and both publish helpers complete |
| Build / type checking | PASS | Debug build and Release test builds with warnings as errors; compiled XAML bindings included |
| Formatting | PASS | `dotnet format whitespace --verify-no-changes` over Desktop, Desktop tests and the three adapted Core files/new transport test |
| Windows Release tests | PASS | Core: 92 passed; Desktop: 91 passed, 3 Linux-specific skips; zero failures |
| Linux Release tests | PASS | Core: 92 passed; Desktop: 93 passed, 1 Windows-only DPAPI skip; zero failures |
| New regression coverage | PASS | 58 administration HTTP/Headless cases plus 3 Core transport regression cases |
| Dependency audit | PASS | `dotnet list InfluxDBAvaloniaStudio.sln package --vulnerable --include-transitive`: no known vulnerabilities in current feeds |
| Publication | PASS | `tools/publish.ps1 -Runtime win-x64` and `-Runtime linux-x64`; full output under `artifacts/publish/` |
| Scope / provenance | PASS | Reference repository clean; plan remains ignored; only three copied Core files have functional adaptations |

Formatting checks intentionally exclude untouched copied legacy Core code, preserving its source formatting. Test coverage percentages were not measured. PASS describes these checks; it does not establish full release acceptance.

## Regression cases

Stateful loopback HTTP fixtures execute the real session adapters. They verify the 18 V1 write combinations, 12 OSS/Core native write combinations, expected method/path/statement, explicit preparation versus execution, and refreshed resource state. Further cases cover protected/virtual resources, session/selection invalidation, immutable captured parameters, cancellation, single use, serialization, forbidden capabilities, retention/column/time validation, escaped identifiers, schema/diagnostics/statistics reads, HTTP errors, HTTP-200 statement errors, password redaction and refresh gating.

Headless views exercise German/English and Light/Dark parameter forms for each generation. The V1 password editor has one masked input, preserves whitespace, and omits the secret from confirmation. Native forms display translated field labels and remain offline until confirmation. These tests render actual Avalonia XAML with the shared theme resources; they do not establish native desktop appearance or keyboard/focus acceptance.

Core transport regressions cover creating the first database without an existing database, rejecting administration without both query and operation capabilities before HTTP, rejecting unrelated capabilities, and retaining the database requirement for ordinary queries.

The full suites retain query/export/TLS/profile regression coverage. Windows exercises real DPAPI. Linux runs an isolated Ubuntu-based .NET SDK container with session D-Bus, libsecret-tools and GNOME Keyring; its real Secret Service tests pass, including locked-keyring refusal and secret recovery. The expected failed graphical unlock prompt in this headless fixture is not a test failure. The user's keyring is not accessed.

## Reproduction

```powershell
./build.ps1
./tools/test.ps1 -Configuration Release
./tools/publish.ps1 -Runtime win-x64
./tools/publish.ps1 -Runtime linux-x64
```

Linux qualification uses the existing local image built from `tools/Dockerfile.secret-service-tests`:

```powershell
docker run --rm --name influx-administration-qualification --mount "type=bind,source=C:/repos/InfluxDBAvaloniaStudio,target=/source,readonly" --mount "type=bind,source=C:/Users/peter/.nuget/packages,target=/nuget-cache,readonly" --mount "type=bind,source=C:/repos/InfluxDBAvaloniaStudio/artifacts/linux-secret-service-tests,target=/reports" influxdb-avalonia-secret-tests:local dbus-run-session -- bash /source/tools/test-secret-service-session.sh
```

The container copies source into disposable `/work`; it does not build into the mounted source directory. TRX reports are under `artifacts/tests/Release/` and `artifacts/linux-secret-service-tests/`. These local artifacts are ignored by Git.

## Security and change review

ECC security review checked the mutation path: offline validation, quoted V1 identifiers/literals, explicit review of endpoint/target/changes, no password in confirmation, no credential logging, additional V1 operation capability, typed OSS/Core identity preflight, protected resources, session/version ownership and no automatic write retries. An uncertain result requires a successful refresh before another mutation. Server authorization remains authoritative; application capabilities are feature gates, not a substitute for server permissions. Advanced expression inputs retain server-side InfluxQL validation.

The new code adds no package dependency, credential store or external process invocation. Six incidental formatter-only changes to copied Core files were restored from the reference; the remaining Core adaptations are `QueryModel.cs`, `V1Session.cs` and `V1QueryReader.cs`. New code remains local and uncommitted; no remote repository creation or push was performed.

## Remaining acceptance

1. The subsequent [live administration matrix](verification-live-administration.md) now passes against disposable InfluxDB 1.8.10, OSS 2.7.12 and Core 3.12.0. Broader version and permission testing remains.
2. Review native Windows/Linux dialogs, keyboard/focus, resizing/DPI and actual GNOME/KDE theme notifications. The Headless matrix does not replace a graphical desktop review.
3. Run packages on clean target systems and complete the broader table/editor/release acceptance recorded in the implementation status.

## ECC self-evaluation

The requested administration implementation is delivered with explicit limits on its qualification.

| Axis | Score | Evidence and improvement |
|---|---|---|
| Accuracy | 4/5 | Real adapters and 61 new regression cases pass on Windows/Linux; live-server syntax/permission qualification remains. |
| Completeness | 4/5 | All administration resources in the plan have dialogs and confirmation; native focus/DPI review remains. |
| Clarity | 4/5 | Bilingual labels, generation hints and English workflow documentation explain scope; diagnostic metadata retains technical server names. |
| Actionability | 4/5 | Buildable code and both platform packages are available; clean-system package acceptance remains. |
| Conciseness | 4/5 | View model separates state, V1 and native resource logic; generated statements and capability mappings require several explicit sections. |

Overall: **4.0/5**. Highest-impact follow-ups are the live-server matrix, native dialog interaction review and clean-system package runs, in that order. Self-check: the user can use the implemented dialogs now while seeing exactly which acceptance evidence is still missing.
