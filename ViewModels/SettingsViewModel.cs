using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using PasswordVault.Services;
using PasswordVault.Services.Auth;
using PasswordVault.Services.Database;
using Velopack;
using Velopack.Sources;

namespace PasswordVault.ViewModels;

public partial class SettingsViewModel : ViewModelBase
{
    private const string RepoUrl = "https://github.com/aSujal/PasswordVault";

    private readonly ThemeService _themeService;

    [ObservableProperty] private string _currentVersion = string.Empty;
    [ObservableProperty] private string _updateStatus = "Check for updates";
    [ObservableProperty] private bool _isChecking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCheckButton))]
    private bool _updateAvailable;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCheckButton))]
    private bool _updateReadyToInstall;

    [ObservableProperty] private int _downloadProgress;

    public bool ShowCheckButton => !UpdateAvailable && !UpdateReadyToInstall;

    private UpdateInfo? _updateInfo;

    public ImportExportViewModel ImportExportVM { get; }
    public BackupSettingsViewModel BackupSettingsVM { get; }
    public AiSettingsViewModel AiSettingsVM { get; }
    public ManageCategoriesViewModel ManageCategoriesVM { get; }

    private readonly IAuthService _authService;
    private readonly IDatabaseService _databaseService;

    private static readonly int[] AutoLockMinutes = [1, 5, 15, 30, 0];

    public string[] AutoLockOptions { get; } =
        [.. AutoLockMinutes.Select(m => m switch { 0 => "Never", 1 => "1 minute", _ => $"{m} minutes" })];

    [ObservableProperty] private int _selectedAutoLockIndex = -1;

    // ── Change Master Password ───────────────────────────────────────
    [ObservableProperty] private string _currentMasterPassword = string.Empty;
    [ObservableProperty] private string _newMasterPassword = string.Empty;
    [ObservableProperty] private string _confirmNewMasterPassword = string.Empty;
    [ObservableProperty] private bool _isChangingPassword;
    [ObservableProperty] private string _passwordChangeStatus = string.Empty;
    [ObservableProperty] private bool _passwordChangeSuccess;
    [ObservableProperty] private bool _hasPasswordChangeResult;

    public SettingsViewModel(
        ThemeService themeService,
        ManageCategoriesViewModel manageCategoriesViewModel,
        ImportExportViewModel importExportViewModel,
        BackupSettingsViewModel backupSettingsViewModel,
        AiSettingsViewModel aiSettingsViewModel,
        IAuthService authService,
        IDatabaseService databaseService)
    {
        _themeService = themeService;
        ManageCategoriesVM = manageCategoriesViewModel;
        _authService = authService;
        _databaseService = databaseService;
        _authService.Authenticated += async (_, _) => await LoadAutoLockAsync();
        ImportExportVM = importExportViewModel;
        BackupSettingsVM = backupSettingsViewModel;
        AiSettingsVM = aiSettingsViewModel;

        CurrentVersion = ResolveCurrentVersion();
        CurrentTheme = themeService.Current;
    }

    private async Task LoadAutoLockAsync()
    {
        var user = await _databaseService.GetUserAsync();
        if (user != null) SelectedAutoLockIndex = Array.IndexOf(AutoLockMinutes, (int)user.AutoLockTimeMinutes.TotalMinutes);
    }

    async partial void OnSelectedAutoLockIndexChanged(int value)
    {
        if (value < 0) return;

        var user = await _databaseService.GetUserAsync();
        var autoLockTime = TimeSpan.FromMinutes(AutoLockMinutes[value]);
        if (user == null || user.AutoLockTimeMinutes == autoLockTime) return;

        user.AutoLockTimeMinutes = autoLockTime;
        await _databaseService.UpdateUserAsync(user);
    }

    // Velopack knows the installed release version; the assembly version only
    // matches it when the build was stamped with -p:Version, so it is the fallback.
    private static string ResolveCurrentVersion()
    {
        try
        {
            var installed = new UpdateManager(new GithubSource(RepoUrl, accessToken: null, prerelease: false)).CurrentVersion;
            if (installed != null) return installed.ToString();
        }
        catch
        {
            // Not running from a Velopack install (e.g. dotnet run).
        }

        var informational = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return informational?.Split('+')[0] ?? "dev";
    }

    // Drives the selected state of the theme picker.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSystemTheme), nameof(IsLightTheme), nameof(IsDarkTheme), nameof(IsFrostedTheme))]
    private AppTheme _currentTheme;

    public bool IsSystemTheme => CurrentTheme == AppTheme.System;
    public bool IsLightTheme => CurrentTheme == AppTheme.Light;
    public bool IsDarkTheme => CurrentTheme == AppTheme.Dark;
    public bool IsFrostedTheme => CurrentTheme == AppTheme.Frosted;

    [RelayCommand]
    private void SetTheme(AppTheme theme)
    {
        _themeService.SetTheme(theme);
        CurrentTheme = theme;
    }

    [RelayCommand]
    private async Task ChangeMasterPassword()
    {
        if (IsChangingPassword) return;

        // Validate inputs
        if (string.IsNullOrWhiteSpace(CurrentMasterPassword))
        {
            PasswordChangeStatus = "Current password cannot be empty.";
            PasswordChangeSuccess = false;
            HasPasswordChangeResult = true;
            return;
        }
        if (string.IsNullOrWhiteSpace(NewMasterPassword) || NewMasterPassword.Length < 8)
        {
            PasswordChangeStatus = "New password must be at least 8 characters.";
            PasswordChangeSuccess = false;
            HasPasswordChangeResult = true;
            return;
        }
        if (NewMasterPassword != ConfirmNewMasterPassword)
        {
            PasswordChangeStatus = "New passwords do not match.";
            PasswordChangeSuccess = false;
            HasPasswordChangeResult = true;
            return;
        }

        IsChangingPassword = true;
        HasPasswordChangeResult = false;
        try
        {
            await _authService.ChangeMasterPasswordAsync(CurrentMasterPassword, NewMasterPassword);
            CurrentMasterPassword = string.Empty;
            NewMasterPassword = string.Empty;
            ConfirmNewMasterPassword = string.Empty;
            PasswordChangeStatus = "Master password changed successfully.";
            PasswordChangeSuccess = true;
            HasPasswordChangeResult = true;
        }
        catch (UnauthorizedAccessException)
        {
            PasswordChangeStatus = "Current password is incorrect.";
            PasswordChangeSuccess = false;
            HasPasswordChangeResult = true;
        }
        catch (Exception ex)
        {
            PasswordChangeStatus = $"Failed to change password: {ex.Message}";
            PasswordChangeSuccess = false;
            HasPasswordChangeResult = true;
        }
        finally
        {
            IsChangingPassword = false;
        }
    }

    [RelayCommand]
    private async Task CheckForUpdates()
    {
        if (IsChecking) return;
        IsChecking = true;
        UpdateStatus = "Checking for updates...";
        UpdateAvailable = false;
        UpdateReadyToInstall = false;

        try
        {
            var source = new GithubSource(RepoUrl, accessToken: null, prerelease: false);
            var mgr = new UpdateManager(source);

            _updateInfo = await mgr.CheckForUpdatesAsync();
            if (_updateInfo == null)
            {
                UpdateStatus = "Application is up to date.";
            }
            else
            {
                UpdateStatus = $"Update available: v{_updateInfo.TargetFullRelease.Version}";
                UpdateAvailable = true;
            }
        }
        catch (Exception ex)
        {
            if (ex.GetType().Name == "NotInstalledException" || ex.Message.Contains("locator"))
            {
                UpdateStatus = "Updates are only available in the installed version.";
            }
            else
            {
                UpdateStatus = $"Failed to check for updates: {ex.Message}";
            }
        }
        finally
        {
            IsChecking = false;
        }
    }

    [RelayCommand]
    private async Task DownloadUpdate()
    {
        if (_updateInfo == null || IsChecking) return;
        IsChecking = true;
        UpdateStatus = "Downloading update...";
        DownloadProgress = 0;

        try
        {
            var source = new GithubSource(RepoUrl, accessToken: null, prerelease: false);
            var mgr = new UpdateManager(source);

            await mgr.DownloadUpdatesAsync(_updateInfo, (progress) =>
            {
                DownloadProgress = progress;
                UpdateStatus = $"Downloading update ({progress}%)...";
            });

            UpdateStatus = "Update downloaded. Ready to install.";
            UpdateAvailable = false;
            UpdateReadyToInstall = true;
        }
        catch (Exception ex)
        {
            UpdateStatus = $"Failed to download update: {ex.Message}";
        }
        finally
        {
            IsChecking = false;
        }
    }

    [RelayCommand]
    private void RestartToApply()
    {
        if (_updateInfo == null) return;

        try
        {
            var source = new GithubSource(RepoUrl, accessToken: null, prerelease: false);
            var mgr = new UpdateManager(source);
            mgr.ApplyUpdatesAndRestart(_updateInfo.TargetFullRelease);
        }
        catch (Exception ex)
        {
            UpdateStatus = $"Failed to apply update: {ex.Message}";
        }
    }
}
