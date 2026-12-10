# Profile storage verification

Date: 2026-12-10. Repository: `C:/repos/InfluxDBAvaloniaStudio`, branch `main`. Status: changed and verified locally; not committed or pushed.

| ECC verification phase | Result | Evidence |
|---|---|---|
| Build | PASS | Release tests and win-x64/linux-x64 publish completed with warnings treated as errors |
| Types and analyzers | PASS | C# compilation, nullable checks for Desktop and enabled SDK/xUnit analyzers passed |
| Formatting | PASS | `dotnet format whitespace InfluxDBAvaloniaStudio.sln --no-restore --include src/InfluxDBAvaloniaStudio.Desktop tests/InfluxDBAvaloniaStudio.Desktop.Tests --verify-no-changes` |
| Windows tests | PASS | `./tools/test.ps1 -Configuration Release`: 89 Core + 33 Desktop passed; 3 Linux-specific cases skipped |
| Linux tests | PASS | Isolated Secret Service container: 89 Core + 35 Desktop passed; Windows DPAPI case skipped |
| Security checks | PASS | Metadata excludes secrets; identity/reference replay rejected; real DPAPI and Secret Service exercised; locked-keyring reads rejected; failed writes preserve profiles; pending deletions retained and retried |
| Dependency audit | PASS | `dotnet list InfluxDBAvaloniaStudio.sln package --vulnerable --include-transitive`: no known vulnerable packages reported by configured sources |
| Source/change review | PASS | Profile/storage/UI paths reviewed; original source repository unchanged; local plan and artifacts remain ignored |

Coverage percentages were not measured.

## Target acceptance

- Windows DPAPI: VERIFIED with synthetic credentials in a temporary directory, including ciphertext binding to its reference.
- Ubuntu container / libsecret-tools 0.21.4 / GNOME Keyring 46.1: VERIFIED for actual store/lookup/delete, idempotent cleanup, locked access refusal and recovery after controlled fixture-daemon replacement/unlock.
- German/English management dialogs: VERIFIED through Avalonia Headless, including cancelled deletion.
- Native GNOME/KDE prompts, graphical Linux desktop integration and clean installation of the published packages: NOT PERFORMED. These remain release qualification work.

Generated packages are in `artifacts/publish/win-x64` and `artifacts/publish/linux-x64`. Test reports are in `artifacts/tests/Release` and `artifacts/linux-secret-service-tests`.
