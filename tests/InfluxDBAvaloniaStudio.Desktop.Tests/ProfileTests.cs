using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CymaticLabs.InfluxDB.Data;
using CymaticLabs.InfluxDB.Studio.Tests;
using InfluxDBAvaloniaStudio.Desktop.Services;
using InfluxDBAvaloniaStudio.Desktop.Services.Profiles;
using InfluxDBAvaloniaStudio.Desktop.ViewModels;
using InfluxDBAvaloniaStudio.Desktop.Views;
using Xunit;

namespace InfluxDBAvaloniaStudio.Desktop.Tests;

public sealed class ProfileTests
{
    private static InfluxDbConnection Connection(string secret = "synthetic-profile-secret") => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Name = "Fixture",
        Endpoint = "http://localhost:8181",
        Generation = InfluxGeneration.V3,
        Edition = InfluxEdition.V3Core,
        AuthMode = ConnectionAuthMode.Token,
        Database = "db",
        Token = secret
    };

    [Fact]
    public async Task Restart_restores_metadata_and_secrets_without_plaintext_files()
    {
        using var root = new ProfileTestDirectory(); var vault = new MemoryVault();
        var repository = new ProfileRepository(root.Path, vault); await repository.LoadAsync(cancellation: TestContext.Current.CancellationToken);
        var saved = await repository.SaveAsync(Connection(), true, cancellation: TestContext.Current.CancellationToken);
        var next = new ProfileRepository(root.Path, vault); var loaded = await next.LoadAsync(cancellation: TestContext.Current.CancellationToken);
        Assert.Single(loaded.Profiles); Assert.Equal(saved.Profile.Id, loaded.Profiles[0].Id);
        Assert.Equal("synthetic-profile-secret", (await next.ResolveAsync(loaded.Profiles[0], cancellation: TestContext.Current.CancellationToken)).Token);
        var metadata = File.ReadAllText(System.IO.Path.Combine(root.Path, "profiles.json"));
        Assert.DoesNotContain("synthetic-profile-secret", metadata); Assert.DoesNotContain("\"Token\"", metadata); Assert.DoesNotContain("\"Password\"", metadata);
        Assert.Single(vault.Values);
    }

    [Fact]
    public async Task Renaming_keeps_stored_secret_without_unlocking_it_and_identity_changes_require_reentry()
    {
        using var root = new ProfileTestDirectory(); var vault = new MemoryVault(); var repository = new ProfileRepository(root.Path, vault);
        await repository.LoadAsync(cancellation: TestContext.Current.CancellationToken); var saved = (await repository.SaveAsync(Connection(), true, cancellation: TestContext.Current.CancellationToken)).Profile;
        using var draft = new ConnectionDraft(saved); draft.Name = "Renamed"; vault.FailReads = true;
        var renamed = (await repository.SaveAsync(draft.Build(false), true, cancellation: TestContext.Current.CancellationToken)).Profile;
        Assert.Equal(saved.CredentialReference, renamed.CredentialReference); Assert.Equal(0, vault.Reads);
        draft.Endpoint = "http://other.example:8181"; Assert.False(draft.KeepStoredSecret);
        Assert.Equal("ProfileSecretRequired", (await Assert.ThrowsAsync<ProfileStorageException>(() => repository.SaveAsync(draft.Build(false), true, cancellation: TestContext.Current.CancellationToken))).MessageKey);
        Assert.Equal("Renamed", (await repository.LoadAsync(cancellation: TestContext.Current.CancellationToken)).Profiles.Single().Name);
    }

    [Fact]
    public async Task Credentials_cannot_be_replayed_for_another_endpoint_profile_or_principal()
    {
        using var root = new ProfileTestDirectory(); var repository = new ProfileRepository(root.Path, new MemoryVault());
        await repository.LoadAsync(cancellation: TestContext.Current.CancellationToken); var saved = (await repository.SaveAsync(Connection(), true, cancellation: TestContext.Current.CancellationToken)).Profile;
        foreach (var changed in new[] { saved with { Endpoint = "https://other.example" }, saved with { Id = Guid.NewGuid().ToString("N") }, saved with { OrganizationId = "other" } })
            await Assert.ThrowsAsync<ProfileStorageException>(() => repository.ResolveAsync(changed, cancellation: TestContext.Current.CancellationToken));
        var fresh = Connection(); fresh.SecretReference = saved.CredentialReference; fresh.Token = null;
        await Assert.ThrowsAsync<ProfileStorageException>(() => repository.SaveAsync(fresh, true, cancellation: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Opting_out_keeps_metadata_but_removes_stored_credentials()
    {
        using var root = new ProfileTestDirectory(); var vault = new MemoryVault(); var repository = new ProfileRepository(root.Path, vault);
        await repository.LoadAsync(cancellation: TestContext.Current.CancellationToken); var saved = (await repository.SaveAsync(Connection(), true, cancellation: TestContext.Current.CancellationToken)).Profile;
        var forgot = await repository.SaveAsync(saved.ToConnection(), false, cancellation: TestContext.Current.CancellationToken);
        Assert.Null(forgot.Profile.CredentialReference); Assert.Empty(vault.Values);
        await Assert.ThrowsAsync<ProfileStorageException>(() => repository.ResolveAsync(forgot.Profile, cancellation: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Locked_vault_does_not_replace_profiles_or_fall_back_to_plaintext()
    {
        using var root = new ProfileTestDirectory(); var vault = new MemoryVault(); var repository = new ProfileRepository(root.Path, vault);
        await repository.LoadAsync(cancellation: TestContext.Current.CancellationToken); var connection = Connection(); var saved = (await repository.SaveAsync(connection, true, cancellation: TestContext.Current.CancellationToken)).Profile;
        connection.Token = "replacement-synthetic-secret"; vault.FailWrites = true;
        await Assert.ThrowsAsync<CredentialUnavailableException>(() => repository.SaveAsync(connection, true, cancellation: TestContext.Current.CancellationToken));
        var snapshot = await repository.LoadAsync(cancellation: TestContext.Current.CancellationToken); Assert.Equal(saved, snapshot.Profiles.Single()); Assert.True(snapshot.PendingCleanup > 0);
        Assert.Equal("synthetic-profile-secret", (await repository.ResolveAsync(saved, cancellation: TestContext.Current.CancellationToken)).Token);
        Assert.DoesNotContain("replacement-synthetic-secret", File.ReadAllText(System.IO.Path.Combine(root.Path, "profiles.json")));
        vault.FailWrites = false; Assert.Equal(0, await repository.RetryCleanupAsync(cancellation: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Deleted_credentials_are_journaled_when_keyring_is_locked_and_retried_after_restart()
    {
        using var root = new ProfileTestDirectory(); var vault = new MemoryVault(); var repository = new ProfileRepository(root.Path, vault);
        await repository.LoadAsync(cancellation: TestContext.Current.CancellationToken); var saved = (await repository.SaveAsync(Connection(), true, cancellation: TestContext.Current.CancellationToken)).Profile;
        vault.FailDeletes = true; Assert.Equal(1, await repository.DeleteAsync(saved.Id, cancellation: TestContext.Current.CancellationToken)); Assert.Single(vault.Values);
        var next = new ProfileRepository(root.Path, vault); var snapshot = await next.LoadAsync(cancellation: TestContext.Current.CancellationToken); Assert.Empty(snapshot.Profiles); Assert.Equal(1, snapshot.PendingCleanup);
        vault.FailDeletes = false; Assert.Equal(0, await next.RetryCleanupAsync(cancellation: TestContext.Current.CancellationToken)); Assert.Empty(vault.Values);
    }

    [Fact]
    public async Task Failure_after_vault_write_preserves_previous_profile_and_journals_the_new_secret()
    {
        using var root = new ProfileTestDirectory(); var vault = new MemoryVault(); var repository = new ProfileRepository(root.Path, vault);
        await repository.LoadAsync(cancellation: TestContext.Current.CancellationToken); var connection = Connection(); var saved = (await repository.SaveAsync(connection, true, cancellation: TestContext.Current.CancellationToken)).Profile;
        var file = System.IO.Path.Combine(root.Path, "profiles.json"); var held = file + ".held";
        vault.AfterWrite = () => { File.Move(file, held); Directory.CreateDirectory(file); };
        connection.Token = "replacement-synthetic-secret";
        try { await Assert.ThrowsAsync<ProfileStorageException>(() => repository.SaveAsync(connection, true, cancellation: TestContext.Current.CancellationToken)); }
        finally { if (Directory.Exists(file)) Directory.Delete(file); if (File.Exists(held)) File.Move(held, file); }
        var snapshot = await repository.LoadAsync(cancellation: TestContext.Current.CancellationToken); Assert.Equal(saved, snapshot.Profiles.Single()); Assert.Equal(1, snapshot.PendingCleanup);
        vault.AfterWrite = null; await repository.RetryCleanupAsync(cancellation: TestContext.Current.CancellationToken); Assert.Single(vault.Values);
        Assert.Equal("synthetic-profile-secret", (await repository.ResolveAsync(saved, cancellation: TestContext.Current.CancellationToken)).Token);
    }

    [Fact]
    public async Task Concurrent_instances_must_reload_instead_of_overwriting_each_other()
    {
        using var root = new ProfileTestDirectory(); var vault = new MemoryVault();
        var one = new ProfileRepository(root.Path, vault); var two = new ProfileRepository(root.Path, vault);
        await one.LoadAsync(cancellation: TestContext.Current.CancellationToken); await two.LoadAsync(cancellation: TestContext.Current.CancellationToken); await one.SaveAsync(Connection(), true, cancellation: TestContext.Current.CancellationToken);
        Assert.Equal("ProfileConflict", (await Assert.ThrowsAsync<ProfileStorageException>(() => two.SaveAsync(Connection(), true, cancellation: TestContext.Current.CancellationToken))).MessageKey);
        await two.LoadAsync(cancellation: TestContext.Current.CancellationToken); await two.SaveAsync(Connection(), false, cancellation: TestContext.Current.CancellationToken); Assert.Equal(2, (await one.LoadAsync(cancellation: TestContext.Current.CancellationToken)).Profiles.Count);
    }

    [Theory]
    [InlineData("broken")]
    [InlineData("{\"SchemaVersion\":999}")]
    [InlineData("{\"SchemaVersion\":1,\"Revision\":\"x\",\"Profiles\":[]}")]
    public async Task Corrupt_or_future_metadata_is_preserved_and_cannot_be_overwritten(string contents)
    {
        using var root = new ProfileTestDirectory(); var file = System.IO.Path.Combine(root.Path, "profiles.json"); File.WriteAllText(file, contents);
        var repository = new ProfileRepository(root.Path, new MemoryVault());
        await Assert.ThrowsAsync<ProfileStorageException>(() => repository.LoadAsync(cancellation: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ProfileStorageException>(() => repository.SaveAsync(Connection(), false, cancellation: TestContext.Current.CancellationToken));
        Assert.Equal(contents, File.ReadAllText(file));
    }

    [Fact]
    public async Task Invalid_references_and_duplicate_profiles_are_rejected_without_vault_access()
    {
        using var root = new ProfileTestDirectory(); var vault = new MemoryVault(); var repository = new ProfileRepository(root.Path, vault);
        await repository.LoadAsync(cancellation: TestContext.Current.CancellationToken); var saved = (await repository.SaveAsync(Connection(), true, cancellation: TestContext.Current.CancellationToken)).Profile;
        await Assert.ThrowsAsync<ProfileStorageException>(() => repository.ResolveAsync(saved with { CredentialReference = "../outside" }, cancellation: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ProfileStorageException>(() => repository.ResolveAsync(saved with { CredentialReference = "ABCDEF0123456789ABCDEF0123456789AB" }, cancellation: TestContext.Current.CancellationToken));
        Assert.Equal(0, vault.Reads);
        var file = System.IO.Path.Combine(root.Path, "profiles.json"); var json = JsonNode.Parse(File.ReadAllText(file))!;
        json["Profiles"]!.AsArray().Add(json["Profiles"]![0]!.DeepClone()); File.WriteAllText(file, json.ToJsonString());
        await Assert.ThrowsAsync<ProfileStorageException>(() => repository.LoadAsync(cancellation: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Linux_metadata_permissions_are_private()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux permissions test.");
        if (!OperatingSystem.IsLinux()) return;
        using var root = new ProfileTestDirectory(); var repository = new ProfileRepository(root.Path, new MemoryVault());
        await repository.LoadAsync(cancellation: TestContext.Current.CancellationToken); await repository.SaveAsync(Connection(), false, cancellation: TestContext.Current.CancellationToken);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(root.Path));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(System.IO.Path.Combine(root.Path, "profiles.json")));
    }

    [Fact]
    public async Task Windows_DPAPI_roundtrip_is_encrypted_and_bound_to_its_reference()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows DPAPI test.");
        if (!OperatingSystem.IsWindows()) return;
        using var root = new ProfileTestDirectory(); ICredentialVault vault = new WindowsCredentialVault(root.Path);
        var reference = Guid.NewGuid().ToString("N"); var second = Guid.NewGuid().ToString("N");
        await vault.PutAsync(reference, "synthetic-DPAPI-secret", cancellation: TestContext.Current.CancellationToken); Assert.Equal("synthetic-DPAPI-secret", await vault.GetAsync(reference, cancellation: TestContext.Current.CancellationToken));
        var bytes = File.ReadAllBytes(System.IO.Path.Combine(root.Path, reference + ".bin"));
        Assert.DoesNotContain("synthetic-DPAPI-secret", Encoding.UTF8.GetString(bytes));
        File.WriteAllBytes(System.IO.Path.Combine(root.Path, second + ".bin"), bytes);
        await Assert.ThrowsAsync<CredentialUnavailableException>(() => vault.GetAsync(second, cancellation: TestContext.Current.CancellationToken));
        await vault.DeleteAsync(reference, cancellation: TestContext.Current.CancellationToken); await vault.DeleteAsync(reference, cancellation: TestContext.Current.CancellationToken); Assert.Null(await vault.GetAsync(reference, cancellation: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Linux_adapter_uses_stdin_only_and_never_exposes_helper_output_in_errors()
    {
        var runner = new FakeSecretTool(); var vault = new LinuxCredentialVault(runner); var reference = Guid.NewGuid().ToString("N");
        const string payload = "synthetic\nKüche\nsecret";
        await vault.PutAsync(reference, payload, cancellation: TestContext.Current.CancellationToken);
        Assert.DoesNotContain(payload, string.Join(" ", runner.Arguments!));
        Assert.Equal(payload, Encoding.UTF8.GetString(Convert.FromBase64String(runner.Input!)));
        runner.Output = runner.Input!; Assert.Equal(payload, await vault.GetAsync(reference, cancellation: TestContext.Current.CancellationToken));
        runner.ExitCode = 1; runner.Output = "sensitive-child-error";
        var error = await Assert.ThrowsAsync<CredentialUnavailableException>(() => vault.GetAsync(reference, cancellation: TestContext.Current.CancellationToken));
        Assert.DoesNotContain("sensitive-child-error", error.ToString());
    }

    [Fact]
    public async Task Real_Linux_Secret_Service_roundtrip_and_idempotent_cleanup()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("INFLUX_TEST_SECRET_SERVICE") == "1", "Requires an isolated Secret Service session.");
        var vault = new LinuxCredentialVault(new SecretToolRunner()); var reference = Guid.NewGuid().ToString("N");
        try
        {
            await vault.PutAsync(reference, "synthetic-service-secret", cancellation: TestContext.Current.CancellationToken);
            Assert.Equal("synthetic-service-secret", await vault.GetAsync(reference, cancellation: TestContext.Current.CancellationToken));
            await vault.DeleteAsync(reference, cancellation: TestContext.Current.CancellationToken); await vault.DeleteAsync(reference, cancellation: TestContext.Current.CancellationToken);
            await Assert.ThrowsAsync<CredentialUnavailableException>(() => vault.GetAsync(reference, cancellation: TestContext.Current.CancellationToken));
        }
        finally { await vault.DeleteAsync(reference, cancellation: TestContext.Current.CancellationToken); }
    }

    [AvaloniaFact]
    public async Task Saved_profiles_reconnect_after_restart_and_editing_closes_only_their_own_tabs()
    {
        using var root = new ProfileTestDirectory(); var vault = new MemoryVault();
        using var server = new FixtureServer(null, bodyOverride: "[{\"value\":42}]");
        var repository = new ProfileRepository(root.Path, vault);
        using var main = new MainViewModel(new AppearanceService(new Preferences(), new PreferencesStore(root.Path)), repository);
        await main.LoadProfilesAsync();
        using var draft = new ConnectionDraft { GenerationIndex = 2, Name = "One", Endpoint = "http://127.0.0.1:" + server.Port, Database = "db", Secret = "synthetic-token" };
        Assert.True(await main.SaveProfileAsync(draft)); var first = main.SelectedProfile!;
        Assert.True(await main.ConnectProfileAsync(first)); main.NewQueryCommand.Execute(null); var tab = main.SelectedTab!;
        using var other = new ConnectionDraft { GenerationIndex = 2, Name = "Other", Endpoint = "http://127.0.0.1:" + server.Port, Database = "db", Secret = "other-token" };
        Assert.True(await main.ConnectAsync(other)); main.NewQueryCommand.Execute(null); var otherTab = main.SelectedTab!;
        using var edit = new ConnectionDraft(first) { Name = "Renamed" }; Assert.True(await main.SaveProfileAsync(edit));
        Assert.Single(main.Tabs); Assert.Same(otherTab, main.SelectedTab); Assert.DoesNotContain(tab, main.Tabs);
        using var restarted = new MainViewModel(new AppearanceService(new Preferences(), new PreferencesStore(root.Path)), new ProfileRepository(root.Path, vault));
        await restarted.LoadProfilesAsync(); Assert.Equal("Renamed", restarted.SavedProfiles.Single().Name);
        Assert.True(await restarted.ConnectProfileAsync(restarted.SavedProfiles.Single()));
        restarted.NewQueryCommand.Execute(null); await restarted.SelectedTab!.RunCommand.ExecuteAsync(null);
        Assert.Contains("Bearer synthetic-token", server.Request());
        Assert.True(await restarted.DeleteProfileAsync(restarted.SavedProfiles.Single()));
        Assert.Empty(restarted.Connections); Assert.Empty(restarted.Tabs); Assert.Empty(vault.Values);
    }

    [AvaloniaFact]
    public async Task Corrupt_storage_disables_profile_writes_and_manager_dialogs_load_in_both_languages()
    {
        using var root = new ProfileTestDirectory(); File.WriteAllText(System.IO.Path.Combine(root.Path, "profiles.json"), "broken");
        using var main = new MainViewModel(new AppearanceService(new Preferences(), new PreferencesStore(root.Path)), new ProfileRepository(root.Path, new MemoryVault()));
        await main.LoadProfilesAsync(); Assert.False(main.CanManageProfiles);
        var owner = new MainWindow { DataContext = main }; owner.Show();
        foreach (var language in new[] { "de", "en" })
        {
            Localizer.Current.SetLanguage(language);
            var manager = new ProfileManagerWindow(main); manager.Show(owner); Dispatcher.UIThread.RunJobs();
            Assert.Equal(Localizer.Current["ManageProfiles"], manager.Title); manager.Close();
            var confirmation = new DeleteProfileDialog("Fixture", "http://localhost:8181"); confirmation.Show(owner);
            Dispatcher.UIThread.RunJobs(); Assert.Contains(confirmation.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Fixture"); confirmation.Close();
        }
        owner.Close(); Assert.Equal("broken", File.ReadAllText(System.IO.Path.Combine(root.Path, "profiles.json")));
    }
    [Fact]
    public async Task Oversized_linux_credentials_are_rejected_before_starting_the_helper()
    {
        var runner = new FakeSecretTool(); var vault = new LinuxCredentialVault(runner);
        var error = await Assert.ThrowsAsync<ProfileStorageException>(() => vault.PutAsync(Guid.NewGuid().ToString("N"), new string('x', 8192), cancellation: TestContext.Current.CancellationToken));
        Assert.Equal("CredentialTooLong", error.MessageKey); Assert.Null(runner.Arguments);
    }

    [AvaloniaFact]
    public async Task Saving_without_a_secret_still_allows_this_session_to_connect_and_rejects_reuse_after_restart()
    {
        using var root = new ProfileTestDirectory(); var vault = new MemoryVault(); var repository = new ProfileRepository(root.Path, vault);
        using var server = new FixtureServer(null, bodyOverride: "[{\"value\":42}]");
        using var main = new MainViewModel(new AppearanceService(new Preferences(), new PreferencesStore(root.Path)), repository);
        await main.LoadProfilesAsync();
        using var draft = new ConnectionDraft { GenerationIndex = 2, Name = "Fixture", Endpoint = "http://127.0.0.1:" + server.Port, Database = "db", Secret = "session-token" };
        Assert.True(await main.SaveProfileAsync(draft));
        using var edit = new ConnectionDraft(main.SelectedProfile!) { RememberSecret = false };
        var resolved = await main.ResolveDraftAsync(edit);
        Assert.True(await main.SaveProfileAsync(edit)); Assert.Empty(vault.Values); Assert.Null(main.SelectedProfile!.CredentialReference);
        Assert.True(await main.ConnectAsync(edit, resolved)); main.NewQueryCommand.Execute(null); await main.SelectedTab!.RunCommand.ExecuteAsync(null);
        Assert.Contains("Bearer session-token", server.Request());
        using var restart = new MainViewModel(new AppearanceService(new Preferences(), new PreferencesStore(root.Path)), new ProfileRepository(root.Path, vault));
        await restart.LoadProfilesAsync(); Assert.False(await restart.ConnectProfileAsync(restart.SelectedProfile!));
        Assert.Empty(restart.Connections);
    }

    [AvaloniaFact]
    public async Task Failed_edit_keeps_the_existing_connection_and_tabs_running()
    {
        using var root = new ProfileTestDirectory(); var vault = new MemoryVault(); var repository = new ProfileRepository(root.Path, vault);
        using var server = new FixtureServer(null, bodyOverride: "[{\"value\":42}]");
        using var main = new MainViewModel(new AppearanceService(new Preferences(), new PreferencesStore(root.Path)), repository);
        await main.LoadProfilesAsync();
        using var draft = new ConnectionDraft { GenerationIndex = 2, Name = "Fixture", Endpoint = "http://127.0.0.1:" + server.Port, Database = "db", Secret = "old-token" };
        Assert.True(await main.SaveProfileAsync(draft)); Assert.True(await main.ConnectProfileAsync(main.SelectedProfile!));
        main.NewQueryCommand.Execute(null); var tab = main.SelectedTab!;
        using var edit = new ConnectionDraft(main.SelectedProfile!) { Secret = "replacement-token" }; vault.FailWrites = true;
        Assert.False(await main.SaveProfileAsync(edit)); Assert.Single(main.Connections); Assert.Same(tab, main.Tabs.Single());
        await tab.RunCommand.ExecuteAsync(null); Assert.Contains("Bearer old-token", server.Request());
    }
    [Fact]
    public async Task Linux_cleanup_only_accepts_a_verified_absent_item_after_clear_fails()
    {
        var runner = new FakeSecretTool(); var vault = new LinuxCredentialVault(runner); var reference = Guid.NewGuid().ToString("N");
        runner.Results.Enqueue(new(1, "")); runner.Results.Enqueue(new(0, ""));
        await vault.DeleteAsync(reference, TestContext.Current.CancellationToken);
        Assert.Equal("search", runner.Arguments![0]); Assert.DoesNotContain("--unlock", runner.Arguments);
        runner.Results.Enqueue(new(1, "")); runner.Results.Enqueue(new(0, "[locked-item]"));
        await Assert.ThrowsAsync<CredentialUnavailableException>(() => vault.DeleteAsync(reference, TestContext.Current.CancellationToken));
        runner.Results.Enqueue(new(1, "")); runner.Results.Enqueue(new(1, "", true));
        await Assert.ThrowsAsync<CredentialUnavailableException>(() => vault.DeleteAsync(reference, TestContext.Current.CancellationToken));
    }
    [AvaloniaFact]
    public async Task Cancelling_profile_deletion_keeps_the_profile_and_credential()
    {
        using var root = new ProfileTestDirectory(); var vault = new MemoryVault();
        using var main = new MainViewModel(new AppearanceService(new Preferences(), new PreferencesStore(root.Path)), new ProfileRepository(root.Path, vault));
        await main.LoadProfilesAsync();
        using var draft = new ConnectionDraft { GenerationIndex = 2, Name = "Fixture", Endpoint = "http://localhost:8181", Database = "db", Secret = "synthetic-token" };
        Assert.True(await main.SaveProfileAsync(draft));
        var owner = new Window(); owner.Show(); var manager = new ProfileManagerWindow(main); manager.Show(owner);
        Dispatcher.UIThread.RunJobs();
        manager.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, Localizer.Current["DeleteProfile"]))
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        var confirmation = manager.OwnedWindows.OfType<DeleteProfileDialog>().Single();
        confirmation.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, Localizer.Current["Cancel"]))
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Single(main.SavedProfiles); Assert.Single(vault.Values); manager.Close(); owner.Close();
    }
    [Fact]
    public async Task Real_locked_Linux_keyring_refuses_access_without_losing_the_stored_secret()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("INFLUX_TEST_SECRET_SERVICE") == "1", "Requires an isolated Secret Service session.");
        var runner = new SecretToolRunner(); var vault = new LinuxCredentialVault(runner); var reference = Guid.NewGuid().ToString("N");
        await vault.PutAsync(reference, "synthetic-locked-secret", TestContext.Current.CancellationToken);
        try
        {
            var locked = await runner.RunAsync(["lock"], null, TestContext.Current.CancellationToken);
            Assert.Equal(0, locked.ExitCode);
            await Assert.ThrowsAsync<CredentialUnavailableException>(() => vault.GetAsync(reference, TestContext.Current.CancellationToken));
        }
        finally
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var process = new System.Diagnostics.Process
            {
                StartInfo = new System.Diagnostics.ProcessStartInfo("/usr/bin/gnome-keyring-daemon")
                {
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    ArgumentList = { "--replace", "--unlock", "--components=secrets" }
                }
            };
            if (Environment.GetEnvironmentVariable("GNOME_KEYRING_CONTROL") is { Length: > 0 } control)
                process.StartInfo.ArgumentList.Add("--control-directory=" + control);
            process.Start();
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token); var errors = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.StandardInput.WriteAsync(Environment.GetEnvironmentVariable("INFLUX_TEST_KEYRING_PASSWORD").AsMemory(), timeout.Token);
            process.StandardInput.Close(); await process.WaitForExitAsync(timeout.Token); await output; await errors;
            Assert.Equal(0, process.ExitCode);
            Assert.Equal("synthetic-locked-secret", await vault.GetAsync(reference, TestContext.Current.CancellationToken));
            await vault.DeleteAsync(reference, TestContext.Current.CancellationToken);
        }
    }
    [AvaloniaFact]
    public async Task Rejected_stored_credentials_do_not_create_a_connected_session_or_leak_in_errors()
    {
        using var root = new ProfileTestDirectory(); var vault = new MemoryVault();
        using var server = new FixtureServer(null, status: 401, bodyOverride: "synthetic-rejected-token");
        using var main = new MainViewModel(new AppearanceService(new Preferences(), new PreferencesStore(root.Path)), new ProfileRepository(root.Path, vault));
        await main.LoadProfilesAsync();
        using var draft = new ConnectionDraft { GenerationIndex = 2, Name = "Fixture", Endpoint = "http://127.0.0.1:" + server.Port, Database = "db", Secret = "synthetic-rejected-token" };
        Assert.True(await main.SaveProfileAsync(draft)); Assert.False(await main.ConnectProfileAsync(main.SelectedProfile!));
        Assert.Empty(main.Connections); Assert.DoesNotContain("synthetic-rejected-token", main.Message.Value);
        using var editing = new ConnectionDraft(main.SelectedProfile!) { ConnectionResolver = main.ResolveDraftAsync };
        await editing.TestCommand.ExecuteAsync(null); Assert.DoesNotContain("synthetic-rejected-token", editing.Message.Value);
    }
}

internal sealed class ProfileTestDirectory : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "influx-profile-test-" + Guid.NewGuid().ToString("N"));
    public ProfileTestDirectory() => Directory.CreateDirectory(Path);
    public void Dispose()
    {
        if (!System.IO.Path.GetFileName(Path).StartsWith("influx-profile-test-", StringComparison.Ordinal)) throw new InvalidOperationException("Unsafe cleanup path.");
        if (Directory.Exists(Path)) Directory.Delete(Path, true);
    }
}
internal sealed class MemoryVault : ICredentialVault
{
    public Dictionary<string, string> Values { get; } = [];
    public bool FailReads { get; set; }
    public bool FailWrites { get; set; }
    public bool FailDeletes { get; set; }
    public int Reads { get; private set; }
    public Action? AfterWrite { get; set; }
    public Task PutAsync(string reference, string value, CancellationToken cancellation = default)
    {
        if (FailWrites) throw new CredentialUnavailableException();
        Values[reference] = value; AfterWrite?.Invoke(); return Task.CompletedTask;
    }
    public Task<string?> GetAsync(string reference, CancellationToken cancellation = default)
    {
        Reads++; if (FailReads) throw new CredentialUnavailableException(); return Task.FromResult(Values.GetValueOrDefault(reference));
    }
    public Task DeleteAsync(string reference, CancellationToken cancellation = default)
    {
        if (FailDeletes) throw new CredentialUnavailableException(); Values.Remove(reference); return Task.CompletedTask;
    }
}
internal sealed class FakeSecretTool : ISecretToolRunner
{
    public Queue<SecretToolResult> Results { get; } = new();
    public IReadOnlyList<string>? Arguments { get; private set; }
    public string? Input { get; private set; }
    public int ExitCode { get; set; }
    public string Output { get; set; } = "";
    public Task<SecretToolResult> RunAsync(IReadOnlyList<string> arguments, string? input, CancellationToken cancellation)
    {
        Arguments = arguments; if (input is not null) Input = input; return Task.FromResult(Results.Count > 0 ? Results.Dequeue() : new SecretToolResult(ExitCode, Output));
    }
}
