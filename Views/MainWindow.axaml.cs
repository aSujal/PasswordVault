using Avalonia;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using PasswordVault.Services;
using PasswordVault.ViewModels;
using ShadUI;

namespace PasswordVault.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        UpdateFrostedClass();
        ActualThemeVariantChanged += (_, _) => UpdateFrostedClass();
    }

    // Styles/Frosted.axaml keys off this class for what theme colors alone can't change.
    // Subpixel (ClearType) text assumes an opaque surface and comes out thin or fringed on the
    // translucent window, so Frosted uses grayscale antialiasing instead.
    private void UpdateFrostedClass()
    {
        var frosted = ActualThemeVariant == ThemeService.Frosted;
        Classes.Set("Frosted", frosted);
        TextOptions.SetTextRenderingMode(this, frosted ? TextRenderingMode.Antialias : TextRenderingMode.Unspecified);
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        this.AttachDevTools();
#endif
    }
}