# Secure profiles and connection management

## Everyday use

Open **Manage connections** to list saved profiles. New profiles start from an empty configuration; the application does not import anything from the original InfluxDB Studio.

- **Add connection / Save** creates a profile without contacting its server. **Test connection** checks access without saving profile changes. **Save & connect** saves and opens a session.
- **Connect** reopens the selected saved profile. Profiles load at startup without automatically connecting or retrieving credentials. Anonymous 1.x profiles require no secret; other profiles request credentials if they were not remembered.
- **Edit** opens the selected profile. The secret input remains blank when a credential is already stored. Leave it blank to keep that credential. Enter a replacement to rotate it. Changing server URL, generation, username, organization or organization ID clears the draft secret and disables reuse of the stored credential, even if the field is changed back.
- **Remember credentials securely** controls persistence. Disable it to save only connection details. A typed credential can still be used by the current connection; it must be entered again after restarting or reconnecting without that active session.
- Saving an edit disconnects that profile and closes its query tabs only after the save succeeds. Other connections remain open. A failed save keeps the existing connection and tabs.
- **Delete profile** asks for confirmation with the profile name and endpoint. It removes the local profile, closes its connection/tabs and deletes its remembered credential. It sends no database deletion command. Cancelling leaves the profile and credential unchanged.

Known buckets/databases can bypass discovery, but connection activation still performs a read-only authenticated probe for OSS/Core. A failed probe does not add a connected session. Reconnecting an already active profile selects its existing session.

## Storage layout

The application owns the `InfluxDBAvaloniaStudio` directory under the platform's local application data directory. Typical locations are `%LOCALAPPDATA%/InfluxDBAvaloniaStudio` on Windows and `$XDG_DATA_HOME/InfluxDBAvaloniaStudio` (usually `~/.local/share/InfluxDBAvaloniaStudio`) on Linux.

```text
preferences.json               # Language and appearance preferences
profiles/
  profiles.json                # Versioned metadata and credential cleanup journal; no secrets
  profiles.lock                # Cross-instance writer lock
  credentials/<reference>.bin  # Windows only: DPAPI ciphertext
```

Metadata uses an explicit allowlist of connection fields and random GUID references. It never serializes passwords or API tokens. Metadata writes flush a private temporary file and replace the destination. Linux profile directories use mode 0700 and new files use 0600. Windows files live in the current user's local application data directory and inherit its access permissions.

Corrupt, unsupported, oversized or inconsistent metadata is preserved and profile writes are disabled after a failed load. Repair or restore the file while the application is closed, then use **Refresh**. Missing credentials must be entered again. A restored metadata backup may reference credentials that have since been deleted; no automatic migration or credential recovery is attempted.

## Windows

The credential envelope is encrypted with DPAPI `CurrentUser`, with reference-specific application entropy. The envelope also binds the secret to the profile ID, generation, edition, authentication mode, normalized endpoint, username and organization context. Moving ciphertext to another reference or changing the profile identity cannot silently reuse the secret.

DPAPI credentials belong to the Windows user context. Copying metadata to another machine/account is not a credential export feature. Normal Windows user-account protection remains the trust boundary; this does not isolate secrets from other authorized processes running as that same user.

## Linux

The adapter invokes `/usr/bin/secret-tool` directly, using an argument list without a shell. Only application attributes and a random reference appear in arguments. The identity-bound credential envelope is encoded and sent through standard input; encoding is transport framing, while protection at rest is provided by Secret Service. Child output is bounded and never included in application errors or logs. Operations have a 20-second timeout.

Install the distribution's `libsecret-tools` package and use a running Secret Service provider in the desktop D-Bus session. GNOME Keyring is tested. Other providers, including KDE configurations, must expose the same service; their desktop integration has not yet been qualified.

If the helper/service is missing, the keyring is locked, or an unlock prompt is cancelled, the application reports that secure storage is unavailable. Unlock it through the desktop and retry, or enter credentials and disable **Remember credentials securely** to save metadata only. There is no plaintext fallback.

The `secret-tool` input framing limit is checked before invoking it; oversized envelopes are rejected with a localized explanation. Saving metadata without remembered credentials remains available.

## Failure handling and concurrent instances

Before writing a new credential, the repository durably reserves its new reference in the cleanup journal. After the vault write succeeds, a second atomic metadata commit points the profile at that credential and queues its old reference for deletion. Only then is the old credential removed.

A failed credential write or failed final metadata commit leaves the previous profile usable. Its reserved reference remains available for cleanup after a crash or partial write. Cleanup failures after a successful metadata commit are reported as pending cleanup, rather than as a rolled-back profile edit. Credentials awaiting cleanup can remain in the OS vault until it becomes available.

**Retry credential cleanup** retries up to eight queued entries per pass. References use a canonical lowercase GUID representation to avoid case aliases on Windows filesystems. Linux verifies an item is actually absent before accepting the ambiguous `secret-tool clear` failure for an already missing item; locked items and service errors remain pending. Cleanup is idempotent and never deletes references currently used by a profile.

Writes use an exclusive file lock and compare the last loaded metadata revision. A second instance cannot silently overwrite newer data. Use **Refresh** when a conflict is reported, then reapply the intended edit. File I/O runs off the UI thread.

## Verification

The profile suite covers restart, protected persistence, retaining/rotating/forgetting credentials, identity changes, tampered references, corrupt metadata, conflicting instances, failed writes after vault success, retryable deletion, cancellation of delete confirmation, preserved active tabs on failed edits, authenticated reconnect and error redaction.

Windows tests execute actual DPAPI protection/unprotection and reject ciphertext copied to another reference. Linux tests use a disposable container with its own HOME, D-Bus session, GNOME Keyring and randomly generated synthetic keyring password. The locked-keyring test replaces and unlocks only its fixture daemon to verify that the persisted secret survives. They do not touch the user's desktop keyring.

To reproduce the isolated Linux tests from PowerShell in the repository root:

```powershell
docker build -f tools/Dockerfile.secret-service-tests -t influxdb-avalonia-secret-tests:local tools
New-Item -ItemType Directory -Force artifacts/linux-secret-service-tests | Out-Null
$checkout = (Get-Location).Path
docker run --rm --mount "type=bind,source=$checkout,target=/source,readonly" --mount "type=bind,source=$checkout/artifacts/linux-secret-service-tests,target=/reports" influxdb-avalonia-secret-tests:local dbus-run-session -- bash /source/tools/test-secret-service-session.sh
```

The image is a local test fixture. It installs its Linux packages only inside the container. A read-only package cache may optionally be mounted at `/nuget-cache`. On Windows, `./tools/test.ps1 -Configuration Release` runs the common tests and the DPAPI test, with Linux-only tests explicitly skipped.

References: [Microsoft DPAPI documentation](https://learn.microsoft.com/en-us/dotnet/standard/security/how-to-use-data-protection), [secret-tool manual](https://manpages.ubuntu.com/manpages/noble/man1/secret-tool.1.html), [libsecret tool implementation](https://github.com/GNOME/libsecret/blob/main/tool/secret-tool.c).
