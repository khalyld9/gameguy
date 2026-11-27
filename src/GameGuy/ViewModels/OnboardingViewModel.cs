using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameGuy.Models;
using GameGuy.Services;

namespace GameGuy.ViewModels;

/// <summary>
/// First-run welcome overlay and startup authentication-key gate. Shown on first run (gated by
/// <see cref="CacheService.OnboardingComplete"/>) or whenever no authentication key is configured at
/// startup: requires an authentication key before dismissing, and on first run offers "apply recommended
/// settings" (BetterSteamTools + FastFetch) and "install the plugin".
/// </summary>
public partial class OnboardingViewModel : ObservableObject
{
    private readonly AuthService _auth;
    private readonly CacheService _cache;
    private readonly SettingsService _settings;
    private readonly UnlockerService _unlocker;
    private readonly SteamService _steam;
    private readonly PluginInstallerService _installer;
    private readonly ToastService _toast;

    public OnboardingViewModel(AuthService auth, CacheService cache, SettingsService settings,
        UnlockerService unlocker, SteamService steam, PluginInstallerService installer, ToastService toast)
    {
        _auth = auth;
        _cache = cache;
        _settings = settings;
        _unlocker = unlocker;
        _steam = steam;
        _installer = installer;
        _toast = toast;
        _auth.AuthStateChanged += () => IsSignedIn = _auth.IsSignedIn;
        IsSignedIn = _auth.IsSignedIn;
    }

    /// <summary>Whether the overlay is visible. Set true by App on a fresh first launch or when no key is set.</summary>
    [ObservableProperty] private bool _isOpen;

    /// <summary>True when showing first-run setup options; false when only prompting for a missing key.</summary>
    [ObservableProperty] private bool _isFirstRun = true;

    /// <summary>Set by App: refresh the Home dashboard after onboarding applies its actions (so the mode
    /// and plugin status tiles reflect the fresh install).</summary>
    public Func<Task>? RefreshHome { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGuest))]
    [NotifyPropertyChangedFor(nameof(CanFinish))]
    private bool _isSignedIn;
    public bool IsGuest => !IsSignedIn;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSaveKey))]
    [NotifyPropertyChangedFor(nameof(CanFinish))]
    private string _keyInput = "";
    public bool CanSaveKey => !string.IsNullOrWhiteSpace(KeyInput);

    // The two yes/no choices: both default to "yes".
    [ObservableProperty] private bool _applyRecommended = true;
    [ObservableProperty] private bool _installPlugin = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NotBusy))]
    [NotifyPropertyChangedFor(nameof(CanFinish))]
    private bool _isBusy;
    public bool NotBusy => !IsBusy;

    public bool CanFinish => NotBusy && (IsSignedIn || !string.IsNullOrWhiteSpace(KeyInput));

    /// <summary>Error text (shown under the key input); null when none.</summary>
    [ObservableProperty] private string? _statusLine;

    public void Open(bool firstRun = true)
    {
        IsFirstRun = firstRun;
        if (!firstRun)
        {
            ApplyRecommended = false;
            InstallPlugin = false;
        }
        StatusLine = null;
        IsOpen = true;
    }

    [RelayCommand]
    private void SetApplyRecommended(bool value) => ApplyRecommended = value;

    [RelayCommand]
    private void SetInstallPlugin(bool value) => InstallPlugin = value;

    [RelayCommand]
    private void SaveKey()
    {
        string trimmed = KeyInput.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            StatusLine = Resources.Strings.Settings_LoginRequired;
            return;
        }

        StatusLine = null;
        _auth.SetKey(trimmed);
        KeyInput = "";
    }

    /// <summary>"Let's go!". Requires a valid key, marks onboarding done, closes the overlay immediately,
    /// then applies any chosen first-run actions in the background.</summary>
    [RelayCommand]
    private void Finish()
    {
        if (IsBusy) return;

        if (!IsSignedIn)
        {
            string trimmed = KeyInput.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                StatusLine = Resources.Strings.Settings_LoginRequired;
                return;
            }
            _auth.SetKey(trimmed);
            KeyInput = "";
        }

        StatusLine = null;
        bool applyRecommended = IsFirstRun && ApplyRecommended;
        bool installPlugin = IsFirstRun && InstallPlugin;

        _cache.OnboardingComplete = true; // seen, never show again
        IsOpen = false;                   // dismiss now, before any slow work

        if (applyRecommended || installPlugin)
            _ = ApplyChoicesAsync(applyRecommended, installPlugin);
    }

    /// <summary>Applies the recommended-settings / plugin choices in the background (best-effort, with
    /// toasts). Runs after the overlay is already closed.</summary>
    private async Task ApplyChoicesAsync(bool applyRecommended, bool installPlugin)
    {
        IsBusy = true;
        _toast.Show(Resources.Strings.Onboarding_Title, Resources.Strings.Onboarding_Applying);
        try
        {
            // Close Steam ONCE up front so both installs run against a stopped Steam, then relaunch it once
            // at the end. Avoids the double restart of letting each installer manage Steam separately.
            // (The plugin installer only relaunches Steam if it was up when it ran; since we pre-stopped it,
            // it won't, and our StartSteam below is the single relaunch.)
            await Task.Run(_steam.StopSteam);

            if (applyRecommended)
            {
                _settings.FastFetch = true;
                var result = await _unlocker.InstallAsync(UnlockerMode.Bst); // the Recommended mode
                if (!result.Success)
                    _toast.Show(Resources.Strings.Onboarding_Title, result.Error ?? "", error: true);
            }

            if (installPlugin)
            {
                var (ok, error) = await _installer.InstallAsync(null);
                if (!ok)
                    _toast.Show(Resources.Strings.Onboarding_Title, error ?? "", error: true);
            }

            await Task.Run(_steam.StartSteam);
        }
        catch (Exception ex)
        {
            _toast.Show(Resources.Strings.Onboarding_Title, ex.Message, error: true);
        }
        finally
        {
            IsBusy = false;
            // Refresh the Home dashboard so the mode + plugin status tiles reflect what we just installed.
            if (RefreshHome is not null)
                try { await RefreshHome(); } catch { /* best effort */ }
        }
    }
}
