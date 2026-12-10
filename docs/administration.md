# Server administration

Open a connection, select it in the sidebar and choose **Administration**. The modal workspace stays bound to that session and endpoint. Changing a scope clears its previous rows. Use **Refresh** after entering a database, measurement, user or tag key, or after selecting another parent bucket/database.

## Supported operations

| Server profile | Resource | Operations |
|---|---|---|
| InfluxDB 1.x | Databases | List, create, delete |
| InfluxDB 1.x | Retention policies | List, create, change duration/replication, make default, delete |
| InfluxDB 1.x | Measurements and series | List measurements; delete a measurement; list series; drop **all series in the specified measurement** |
| InfluxDB 1.x | Tags and fields | Inspect tag keys, tag values and field names/types |
| InfluxDB 1.x | Continuous queries | List, create, delete |
| InfluxDB 1.x | Backfill | Run a bounded downsampling SELECT INTO |
| InfluxDB 1.x | Running queries | List and stop a selected query by ID |
| InfluxDB 1.x | Users | List, create, set password, delete, grant/revoke administrator |
| InfluxDB 1.x | Database privileges | Inspect a user's grants; grant/revoke READ, WRITE or ALL for the entered database |
| InfluxDB 1.x | Diagnostics and statistics | Read server information |
| OSS 2.x | Buckets | List, create, rename, change retention, delete |
| OSS 2.x | Explicit DBRP mappings | List per bucket, create, change policy/default, delete |
| Core 3 | Databases | List, create, change/remove retention, delete |
| Core 3 | Tables | List per database, create, add tags/fields, delete |

Actions follow the selected generation's advertised capabilities. Server permissions remain authoritative; an HTTP 401/403 is reported without retry. OSS/Core token and user administration is outside this interface. System buckets, system databases/tables and virtual DBRP mappings are read-only. Additive Core table changes cannot rename, remove or change the types of existing columns.

## Reviewing and applying changes

Parameter dialogs validate locally and perform no writes. **Review change** opens a second dialog containing the pinned endpoint, target identity, action and proposed parameters or InfluxQL statement. **Apply change** sends the mutation once. Cancel or close either dialog to leave the server unchanged. Passwords are masked in both the editor and confirmation; entered password whitespace is preserved.

Every mutation, including creation, password changes, retention changes and backfill, requires this review. A changed selection/scope, closed session or already-used confirmation invalidates the prepared operation. Server work runs off the UI thread; controls and closing are disabled until it finishes. Operations have transport timeouts and are never automatically retried.

The list refreshes after a successful change. A failed/uncertain mutation or failed refresh blocks further writes until an explicit refresh succeeds. A timeout does not establish whether the server applied the operation: inspect the refreshed state before preparing another one. Lists display at most 10,000 entries. Errors redact the connection's credentials and newly entered passwords.

Server changes do not rewrite saved profiles or retarget existing query tabs. After renaming/deleting a bucket or database, refresh the main schema navigation and update the profile if necessary.

## Retention and column parameters

- **1.x:** duration accepts InfluxQL duration literals such as `30d` or `168h0m0s`; `0`/`INF` means infinite. A positive duration is required for grouping/resampling intervals. Replication is a positive integer. Making another policy default replaces the current default; unchecking the current policy does not unset it.
- **OSS 2.x:** retention is whole seconds; `0` means infinite. DBRP creation binds the database/policy alias to the selected bucket in the connection's organization. An existing mapping's database/bucket identity cannot be changed through the edit form.
- **Core 3:** retention is `none` or a positive duration such as `30d`. Zero is invalid. Fields use one `name=type` line each, with `utf8`, `int64`, `uint64`, `float64` or `bool`. Tag names use one line each. Names must be unique across both sets; `time` is reserved.

## Continuous queries and backfill

Enter source/destination measurements, optional retention-policy qualifiers, SELECT expressions (one per line), a positive grouping interval, optional tag names and `none`, `null` or `previous` fill. CQ creation optionally accepts `RESAMPLE EVERY` and `RESAMPLE FOR`. The generated query is shown before submission.

Backfill also requires explicit ISO 8601 timestamps with `Z` or a numeric offset. The interval is **start inclusive, end exclusive**; the end must be later. Additional filters are combined with AND. Expression/filter snippets are advanced InfluxQL inputs; comments and semicolons are rejected. Syntax and aggregate compatibility are ultimately checked by the server. Backfill writes server data and may take time or overwrite destination points.

## Validation and platform scope

See [live administration verification](verification-live-administration.md) for the passing real-server matrix, regression coverage and remaining native-desktop acceptance. UI resources are available in German and English and inherit System/Light/Dark appearance. See [secure profiles](profiles.md) for connection and credential handling.
