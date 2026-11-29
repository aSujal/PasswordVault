using System;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PasswordVault.Models;

// What the password list shows per row. Layout preferences only (no vault data), so they live in a
// plain file next to theme.txt and apply as soon as a box is ticked.
public partial class ListViewOptions : ObservableObject
{
    private static readonly string SettingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PasswordManager", "list-view.json");

    [ObservableProperty] private bool _showUsername = true;
    [ObservableProperty] private bool _showCategory = true;
    [ObservableProperty] private bool _showTags = true;
    [ObservableProperty] private bool _showWebsite;
    [ObservableProperty] private bool _showNotes;
    [ObservableProperty] private bool _showTotp = true;
    [ObservableProperty] private bool _compact;

    public static ListViewOptions Load()
    {
        ListViewOptions? options = null;
        try { options = JsonSerializer.Deserialize<ListViewOptions>(File.ReadAllText(SettingsFile)); }
        catch { /* first run or unreadable: defaults */ }
        options ??= new ListViewOptions();
        options.PropertyChanged += (_, _) => options.Save();
        return options;
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
            File.WriteAllText(SettingsFile, JsonSerializer.Serialize(this));
        }
        catch { /* the choice still applies for this session */ }
    }
}
