using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using PasswordVault.Services.Auth;

namespace PasswordVault.Helper;

// Copies secrets (passwords, 2FA codes) so they stay out of Windows clipboard history (Win+V),
// cloud clipboard sync and clipboard managers, then clears them after a timeout, when the
// vault locks, or when the app exits. Clearing only happens if the clipboard still holds what
// we put there, so something the user copied afterwards is never wiped.
public class SecureClipboard
{
    public static readonly TimeSpan ClearDelay = TimeSpan.FromSeconds(30);

    private DispatcherTimer? _timer;
    private IClipboard? _clipboard;
    private bool _ownsClipboard;
    private uint _ownedSequence; // Windows: clipboard sequence number right after our copy

    public SecureClipboard(IAuthService authService)
    {
        authService.Locked += (_, _) => Dispatcher.UIThread.Post(() => _ = ClearIfOwnedAsync());
    }

    /// <summary>Copies a secret and starts (or restarts) the auto-clear countdown.</summary>
    /// <param name="onAutoCleared">Runs on the UI thread if the timer cleared the clipboard.</param>
    public async Task CopySecretAsync(TopLevel topLevel, string secret, Action? onAutoCleared = null)
    {
        var clipboard = topLevel.Clipboard ?? throw new InvalidOperationException("Clipboard unavailable.");
        var hwnd = topLevel.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

        if (!(OperatingSystem.IsWindows() && hwnd != IntPtr.Zero && Win32.TrySetPrivateText(hwnd, secret)))
            await clipboard.SetTextAsync(secret);

        _clipboard = clipboard;
        _ownsClipboard = true;
        _ownedSequence = OperatingSystem.IsWindows() ? Win32.GetClipboardSequenceNumber() : 0;

        _timer?.Stop();
        var timer = new DispatcherTimer { Interval = ClearDelay };
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            if (await ClearIfOwnedAsync()) onAutoCleared?.Invoke();
        };
        _timer = timer;
        timer.Start();
    }

    /// <summary>Clears the clipboard if it still holds our last secret. Returns true if it did.</summary>
    public async Task<bool> ClearIfOwnedAsync()
    {
        _timer?.Stop();
        _timer = null;
        if (!_ownsClipboard) return false;
        _ownsClipboard = false;

        if (OperatingSystem.IsWindows())
        {
            // Something else was copied since: leave it alone.
            if (Win32.GetClipboardSequenceNumber() != _ownedSequence) return false;
            return Win32.TryClear();
        }

        if (_clipboard == null) return false;
        await _clipboard.ClearAsync();
        return true;
    }

    /// <summary>Synchronous variant for app shutdown, where async work may not get to run.</summary>
    public void ClearIfOwnedOnExit()
    {
        _timer?.Stop();
        if (_ownsClipboard && OperatingSystem.IsWindows() && Win32.GetClipboardSequenceNumber() == _ownedSequence)
            Win32.TryClear();
        _ownsClipboard = false;
    }

    private static class Win32
    {
        private const uint CF_UNICODETEXT = 13;
        private const uint GMEM_MOVEABLE = 0x0002;

        [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr hWndNewOwner);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool CloseClipboard();
        [DllImport("user32.dll", SetLastError = true)] private static extern bool EmptyClipboard();
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);
        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string lpszFormat);
        [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalLock(IntPtr hMem);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalUnlock(IntPtr hMem);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalFree(IntPtr hMem);

        // Another process can hold the clipboard briefly, so retry a few times.
        private static bool Open(IntPtr hwnd)
        {
            for (int i = 0; i < 10; i++)
            {
                if (OpenClipboard(hwnd)) return true;
                System.Threading.Thread.Sleep(20);
            }
            return false;
        }

        public static bool TrySetPrivateText(IntPtr hwnd, string text)
        {
            if (!Open(hwnd)) return false;
            try
            {
                if (!EmptyClipboard()) return false;
                if (!SetData(CF_UNICODETEXT, text)) return false;

                // Documented opt-outs: no clipboard history, no cloud sync, and clipboard
                // monitors (managers, sync tools) are asked to skip this content.
                SetDword("ExcludeClipboardContentFromMonitorProcessing", 0);
                SetDword("CanIncludeInClipboardHistory", 0);
                SetDword("CanUploadToCloudClipboard", 0);
                return true;
            }
            finally
            {
                CloseClipboard();
            }
        }

        public static bool TryClear()
        {
            if (!Open(IntPtr.Zero)) return false;
            try { return EmptyClipboard(); }
            finally { CloseClipboard(); }
        }

        private static bool SetData(uint format, string text)
        {
            int bytes = (text.Length + 1) * 2;
            IntPtr hMem = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)bytes);
            if (hMem == IntPtr.Zero) return false;
            IntPtr target = GlobalLock(hMem);
            if (target == IntPtr.Zero) { GlobalFree(hMem); return false; }
            try
            {
                Marshal.Copy(text.ToCharArray(), 0, target, text.Length);
                Marshal.WriteInt16(target, text.Length * 2, 0);
            }
            finally { GlobalUnlock(hMem); }

            if (SetClipboardData(format, hMem) != IntPtr.Zero) return true;
            GlobalFree(hMem); // ownership only passes to the system on success
            return false;
        }

        private static void SetDword(string formatName, int value)
        {
            uint format = RegisterClipboardFormat(formatName);
            if (format == 0) return;
            IntPtr hMem = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)4);
            if (hMem == IntPtr.Zero) return;
            IntPtr target = GlobalLock(hMem);
            if (target == IntPtr.Zero) { GlobalFree(hMem); return; }
            Marshal.WriteInt32(target, value);
            GlobalUnlock(hMem);
            if (SetClipboardData(format, hMem) == IntPtr.Zero) GlobalFree(hMem);
        }
    }
}
