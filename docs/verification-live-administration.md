# Live administration verification

Date: 2026-12-10. Repository: `C:/repos/InfluxDBAvaloniaStudio`, branch `main`. Status: changed and verified locally; no commit or push.

## Target acceptance

**VERIFIED:** eight live administration scenarios pass, with zero failures and zero skips. Final run: `8d9a3a19475041339d19d63f08c3051c`.

| Target | Immutable Docker image digest | Scenarios | Result |
|---|---|---:|---|
| InfluxDB 1.8.10 | `sha256:299ebda2c7e308dbef42e26ac9b8fd1d9b3bcb8a0aee80c6509aa0219c1d0290` | 4 | PASS |
| InfluxDB OSS 2.7.12 | `sha256:b8d940ca9376f85118260f5b6bd236b8a00b1749c3350c5578d4cde8e27f31f2` | 2 | PASS |
| InfluxDB Core 3.12.0 | `sha256:624d69bca6bf6fb174aca5a974e1d96e5c5486994e6ae35bc9b4fe02b9520076` | 2 | PASS |

Tests run the Windows .NET 10 client with Avalonia Headless against real authenticated Linux server containers in Docker Desktop. They instantiate the actual parameter and confirmation dialogs, invoke their Review/Apply/Cancel buttons and execute the production view model/session adapters. Mutation success is checked through subsequent server reads, queries, authentication attempts or schema inspection. There is no fixture HTTP server in this suite.

This establishes the listed server workflows on these pinned versions. It does not establish native graphical interaction, all InfluxDB releases or a Linux-client live-server matrix.

## Executed scenarios

| Scenario | Server-side evidence |
|---|---|
| 1.x database/schema/retention lifecycle | Create first database on an empty instance; cancelled deletion leaves it intact; create/default/change/delete policy; enumerate series/tags/fields; drop all series in one measurement; drop measurement; read diagnostics/stats; delete database. Another measurement remains intact. |
| 1.x CQ and backfill | Create/list/delete CQ with RESAMPLE; run bounded SELECT INTO; independently query the destination and verify two aggregates, 15 and 30. |
| 1.x accounts and authorization | Create user with spaces/quotes/backslash in password; grant READ and query data; revoke READ and verify refusal; change password and verify old/new authentication; grant/revoke admin; delete user. Non-admin database creation fails and gates further mutations. |
| 1.x running query | Start a deliberately long streaming aggregate in the disposable database, locate its real query ID, stop it through confirmation, verify it disappears and source data remains. The stream also has an independent 15-second cancellation bound. |
| OSS bucket/DBRP lifecycle | Create bucket, rename/change retention while preserving ID, create/edit/delete explicit mapping, enforce virtual/system resource guards, change retention to infinite, delete bucket and preserve the seeded baseline bucket. |
| OSS read-only permissions | Real read-only token can list resources; bucket create/edit/delete and explicit DBRP creation are refused by the server; failed operations require refresh. |
| Core database/table/retention lifecycle | Create an infinite-retention database and an unrelated sentinel table; create another database with seven-day retention; write a two-hour-old point; shortening to one hour changes its query visibility from one row to zero; remove retention; create table, add tag/field columns and inspect the resulting schema; delete table/database while preserving the unrelated database/table. |
| Core authentication failure | Invalid token cannot load databases or create one; server returns HTTP 401 and the dialog disables further mutations. This is invalid-token coverage, not a Core read-only-token permission matrix. |

## Defects found and corrected

1. **Empty 1.x database list:** the legacy client's null enumeration blocked initial administration. The administration workspace now reads `SHOW DATABASES` through the bounded typed transport. Both omitted series and a series without values are covered by regression tests.
2. **OSS infinite-retention update:** PATCH with an empty `retentionRules` array left the existing retention unchanged. Updates now send an explicit expire rule with `everySeconds: 0`, preserving an existing shard-group duration. The [OSS buckets API reference](https://docs.influxdata.com/influxdb/v2/api/buckets/) documents that an empty update means no rule changes and zero means infinite. A stateful regression fixture now reflects that behavior.
3. **Core infinite-retention creation:** sending the UI sentinel `none` as the creation API's duration returned HTTP 400 on Core 3.12.0. Creation now omits `retention_period` for infinite retention. Positive durations are still sent explicitly; removing an existing duration continues to use DELETE on the retention endpoint. The actual default `none` form is exercised live, and null/none/positive payloads have transport regression tests.

One test-setup correction also placed credentials after all identity fields, respecting identity-bound credential handling. The 1.x schema scenario writes into the selected database's default retention policy so its field inspection and ordinary queries address the same data.

## Reproduction and isolation

```powershell
./tools/test-live-administration.ps1
# Optional targeted rerun:
./tools/test-live-administration.ps1 -Profile V1
./tools/test-live-administration.ps1 -Profile V2
./tools/test-live-administration.ps1 -Profile V3
```

The helper requires a running Linux Docker engine. It uses digest-pinned images, fresh uniquely named/labelled containers, temporary data and random host ports bound only to `127.0.0.1`. It takes no external server URL. Authentication is enabled for every generation; synthetic credentials are generated for each run. A transient Core token file is copied into its own container and deleted. Environment values are restored in `finally`; containers and their anonymous volumes are removed after the run. No host database storage, user profiles or existing containers are mounted or modified.

The harness checks the expected test count and refuses missing/skipped live tests. Ordinary `tools/test.ps1` runs intentionally skip the eight live cases outside this harness. Reports and credential-free image/endpoint metadata are saved under `artifacts/live-administration/<run>/`; all artifacts are ignored by Git. The final TRX contains 8 passed, 0 failed, 0 not executed. Cleanup was verified after the run.

## ECC verification

| Check | Result |
|---|---|
| Locked restore, Debug build, Release test builds | PASS, warnings treated as errors |
| C#/XAML type checking and scoped whitespace formatting | PASS |
| Windows regression | Core 97 passed; Desktop 94 passed, 11 expected skips (8 harness-only live cases + 3 Linux-only cases) |
| Linux regression | Core 97 passed; Desktop 96 passed, 9 expected skips (8 harness-only live cases + Windows DPAPI) |
| Dedicated live matrix | 8 passed, zero skips |
| Dependency audit | No known vulnerable direct/transitive packages in current NuGet feeds |
| Publication | Updated `win-x64` and `linux-x64` outputs under `artifacts/publish/` |
| Source and security review | Reference repository unchanged; plan/artifacts ignored; no credential output or permanent credentials added; only owned test containers removed |

The Linux regression uses the existing isolated Secret Service image, including real locked-keyring and roundtrip tests. Coverage percentages were not measured. No CI, deployment, NAS access or production-server acceptance is claimed.

## Remaining acceptance and ECC self-evaluation

The later [native visual baseline](verification-native-ui.md) verifies representative Windows/Ubuntu-WSLg dialogs and keyboard/scroll behavior. Full GNOME/KDE/Wayland, broader DPI, actual OS theme notifications, clean-system installation and the broader query/editor/table matrix remain separate work. The eight scenarios do not establish exhaustive permissions, retention cleanup timing or concurrency semantics for every server version. Core soft-deletion is verified through disappearance from active listings; physical purge timing is not asserted.

| Axis | Score | Evidence / improvement |
|---|---|---|
| Accuracy | 4/5 | Real-server state and generated-dialog workflows pass; claims remain limited to the pinned versions. |
| Completeness | 4/5 | Planned administration resources exercised, with three real defects fixed; Core least-privilege tokens and other versions need a broader matrix. |
| Clarity | 4/5 | Reproduction, exact scenarios and expected skips documented; native visual behavior still needs separate evidence. |
| Actionability | 4/5 | One command starts/cleans the matrix and preserves reports; Docker Desktop is required. |
| Conciseness | 4/5 | Eight end-to-end scenarios reuse one dialog driver; the isolation helper remains deliberately explicit. |

Overall: **4.0/5**. Follow-ups, in order: native desktop review; broader version/permission matrix; clean-system package acceptance. Self-check: the requested real-instance verification is complete and its limits are visible.
