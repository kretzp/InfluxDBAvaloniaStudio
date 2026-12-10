using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CymaticLabs.InfluxDB.Data;
using InfluxDBAvaloniaStudio.Desktop.Services;
using InfluxDBAvaloniaStudio.Desktop.Services.Profiles;

namespace InfluxDBAvaloniaStudio.Desktop.ViewModels;

public sealed partial class MainViewModel
{
    private readonly ProfileRepository? profileRepository;
    private readonly CancellationTokenSource profileLifetime = new();
    public ObservableCollection<SavedProfile> SavedProfiles { get; } = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanUseProfile))] private SavedProfile? selectedProfile;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanManageProfiles)), NotifyPropertyChangedFor(nameof(CanUseProfile))] private bool profilesLoaded;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPendingCleanup))] private int pendingCleanup;
    public bool HasPendingCleanup => PendingCleanup > 0;
    public bool CanUseProfile => CanManageProfiles && SelectedProfile is not null;
    public bool CanManageProfiles => profileRepository is not null && ProfilesLoaded && !IsBusy;

    [RelayCommand]
    public async Task LoadProfilesAsync()
    {
        if (profileRepository is null || IsBusy || disposed) return;
        IsBusy = true;
        try
        {
            var snapshot = await profileRepository.LoadAsync(profileLifetime.Token);
            if (disposed) return;
            var selected = SelectedProfile?.Id;
            SavedProfiles.Clear(); foreach (var profile in snapshot.Profiles) SavedProfiles.Add(profile);
            SelectedProfile = SavedProfiles.FirstOrDefault(p => p.Id == selected) ?? SavedProfiles.FirstOrDefault();
            ProfilesLoaded = true; PendingCleanup = snapshot.PendingCleanup;
            Message.Set(HasPendingCleanup ? "ProfileCleanupPending" : "Ready");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ProfilesLoaded = false; ProfileErrors.Set(Message, ex); }
        finally { IsBusy = false; }
    }

    public async Task<InfluxDbConnection> ResolveDraftAsync(ConnectionDraft draft)
    {
        var connection = draft.Build(false);
        if (!connection.NeedsSecret) return connection;
        if (draft.KeepStoredSecret && profileRepository is not null)
            return await profileRepository.ResolveAsync(SavedProfile.From(connection, connection.SecretReference), profileLifetime.Token);
        throw new ProfileStorageException("ProfileSecretRequired");
    }

    public async Task<bool> SaveProfileAsync(ConnectionDraft draft)
    {
        if (!CanManageProfiles || profileRepository is null || disposed) return false;
        IsBusy = true;
        try
        {
            var result = await profileRepository.SaveAsync(draft.Build(false), draft.RememberSecret, profileLifetime.Token);
            if (disposed) return false;
            DisconnectProfile(result.Profile.Id);
            var existing = SavedProfiles.FirstOrDefault(p => p.Id == result.Profile.Id);
            if (existing is not null) SavedProfiles.Remove(existing);
            SavedProfiles.Add(result.Profile); SelectedProfile = result.Profile; PendingCleanup = result.PendingCleanup;
            Message.Set(HasPendingCleanup ? "ProfileCleanupPending" : "ProfileSaved");
            return true;
        }
        catch (Exception ex) { PendingCleanup = profileRepository.PendingCleanupCount; ProfileErrors.Set(draft.Message, ex, draft.Secret); return false; }
        finally { IsBusy = false; }
    }

    public async Task<bool> ConnectProfileAsync(SavedProfile profile)
    {
        if (disposed || IsBusy) return false;
        using var draft = new ConnectionDraft(profile);
        var success = await ConnectAsync(draft);
        if (!success) Message.Set(_ => draft.Message.Value);
        return success;
    }

    public async Task<bool> DeleteProfileAsync(SavedProfile profile)
    {
        if (!CanManageProfiles || profileRepository is null || disposed) return false;
        IsBusy = true;
        try
        {
            PendingCleanup = await profileRepository.DeleteAsync(profile.Id, profileLifetime.Token);
            if (disposed) return false;
            DisconnectProfile(profile.Id); SavedProfiles.Remove(profile); SelectedProfile = SavedProfiles.FirstOrDefault();
            Message.Set(HasPendingCleanup ? "ProfileCleanupPending" : "ProfileDeleted"); return true;
        }
        catch (Exception ex) { ProfileErrors.Set(Message, ex); return false; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task RetryCredentialCleanupAsync()
    {
        if (!CanManageProfiles || profileRepository is null || disposed) return;
        IsBusy = true;
        try
        {
            PendingCleanup = await profileRepository.RetryCleanupAsync(profileLifetime.Token);
            Message.Set(HasPendingCleanup ? "ProfileCleanupPending" : "Ready");
        }
        catch (Exception ex) { ProfileErrors.Set(Message, ex); }
        finally { IsBusy = false; }
    }

    private void DisconnectProfile(string id)
    {
        foreach (var connection in Connections.Where(c => c.Session.Connection.Id == id).ToArray())
        {
            foreach (var tab in Tabs.Where(t => t.Session == connection.Session).ToArray()) CloseTab(tab);
            Connections.Remove(connection); connection.Dispose();
        }
        SelectedConnection = Connections.FirstOrDefault();
    }
}

public static class ProfileErrors
{
    public static void Set(LocalizedStatus message, Exception error, params string?[] secrets)
    {
        if (error is ProfileStorageException profile) message.Set(profile.MessageKey);
        else if (error is CredentialUnavailableException) message.Set("CredentialUnavailable");
        else if (error is OperationCanceledException) message.Set("Cancelled");
        else message.Set("Error", ErrorText.Safe(error, secrets));
    }
}
