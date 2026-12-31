using System;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Microsoft.Win32;
using PasswordVault.Services.Auth;
using PasswordVault.Services.Database;

namespace PasswordVault.Helper;

public class AutoLock
{
    private readonly IDatabaseService _databaseService;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private long _lastActivity;

    public event EventHandler<string>? LockRequested;

    public AutoLock(IAuthService authService, IDatabaseService databaseService)
    {
        _databaseService = databaseService;
        _timer.Tick += async (_, _) => await LockIfIdleAsync();

        authService.Authenticated += (_, _) =>
        {
            RecordActivity();
            _timer.Start();
        };
        authService.Locked += (_, _) => _timer.Stop();

        // Open drop-downs are top levels of their own, so listening on the main window would miss them.
        WatchInput(InputElement.PointerMovedEvent);
        WatchInput(InputElement.PointerPressedEvent);
        WatchInput(InputElement.PointerWheelChangedEvent);
        WatchInput(InputElement.KeyDownEvent);

        if (OperatingSystem.IsWindows()) WatchWindowsSession();
    }

    private void WatchInput<T>(RoutedEvent<T> input) where T : RoutedEventArgs =>
        input.AddClassHandler<TopLevel>((_, _) => RecordActivity(), RoutingStrategies.Tunnel, handledEventsToo: true);

    [SupportedOSPlatform("windows")]
    private void WatchWindowsSession()
    {
        SystemEvents.SessionSwitch += (_, e) =>
        {
            if (e.Reason == SessionSwitchReason.SessionLock) RequestLock("Locked together with Windows");
        };
        SystemEvents.PowerModeChanged += (_, e) =>
        {
            if (e.Mode == PowerModes.Suspend) RequestLock("Locked because the PC went to sleep");
        };
    }

    private void RecordActivity() => _lastActivity = Environment.TickCount64;

    private async Task LockIfIdleAsync()
    {
        var user = await _databaseService.GetUserAsync();
        if (user == null || user.AutoLockTimeMinutes <= TimeSpan.Zero) return;
        if (Environment.TickCount64 - _lastActivity < user.AutoLockTimeMinutes.TotalMilliseconds) return;

        double minutes = user.AutoLockTimeMinutes.TotalMinutes;
        RequestLock($"Locked after {minutes:0.#} {(minutes == 1 ? "minute" : "minutes")} of inactivity");
    }

    private void RequestLock(string reason) => Dispatcher.UIThread.Invoke(() =>
    {
        if (_timer.IsEnabled) LockRequested?.Invoke(this, reason);
    });
}
