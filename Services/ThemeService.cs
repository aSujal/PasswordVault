using System;
using System.IO;
using Avalonia;
using Avalonia.Styling;

namespace PasswordVault.Services;

public enum AppTheme { System, Light, Dark, Frosted }

// Applies the app theme and remembers it in a plain file next to the vault. It is read before
// login (the lock screen is themed too), so it can't live in the encrypted user record.
public class ThemeService
{
    // Falls back to Dark for any resource Themes/Frosted.axaml doesn't override.
    public static readonly ThemeVariant Frosted = new("Frosted", ThemeVariant.Dark);

    private readonly string _settingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PasswordManager", "theme.txt");

    public AppTheme Current { get; private set; } = AppTheme.Frosted;

    public void ApplySaved()
    {
        string? saved = null;
        try { saved = File.ReadAllText(_settingsFile).Trim(); } catch { /* first run */ }
        Apply(Enum.TryParse(saved, out AppTheme theme) ? theme : AppTheme.Frosted);
    }

    public void SetTheme(AppTheme theme)
    {
        Apply(theme);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_settingsFile)!);
            File.WriteAllText(_settingsFile, theme.ToString());
        }
        catch { /* the theme still applies for this session */ }
    }

    private void Apply(AppTheme theme)
    {
        Current = theme;
        Application.Current!.RequestedThemeVariant = theme switch
        {
            AppTheme.Light => ThemeVariant.Light,
            AppTheme.Dark => ThemeVariant.Dark,
            AppTheme.Frosted => Frosted,
            _ => ThemeVariant.Default
        };
    }
}
