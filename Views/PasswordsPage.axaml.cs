using Avalonia.Controls.Primitives;
using Avalonia.Media;
using PasswordVault.CustomIcons;
using PasswordVault.Models;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using PasswordVault.ViewModels;
using ShadUI;
using System;
using System.Threading.Tasks;

namespace PasswordVault.Views;

public partial class PasswordsPage : UserControl
{
    public PasswordsPage()
    {
        InitializeComponent();
        // Land in the search box so typing filters straight away.
        Loaded += (_, _) => this.FindControl<TextBox>("SearchBox")?.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
        {
            var search = this.FindControl<TextBox>("SearchBox");
            search?.Focus();
            search?.SelectAll();
            e.Handled = true;
        }
    }

    // Double-clicking a row opens it, unless the double-click landed on one of the row's buttons.
    private void PasswordRow_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: Password password } row || DataContext is not PasswordListViewModel viewModel) return;
        for (var v = e.Source as Visual; v != null && v != row; v = v.GetVisualParent())
            if (v is Button || (v is StyledElement el && el.Classes.Contains("Tappable"))) return;
        viewModel.EditPasswordCommand.Execute(password);
    }

    private async void OpenWebsite_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Control { Tag: string url } || string.IsNullOrWhiteSpace(url)) return;
        var candidate = url.Contains("://") ? url.Trim() : "https://" + url.Trim();
        // Only web links: a stored URL must never launch a local file or another protocol handler.
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            if (DataContext is PasswordListViewModel vm)
                vm._toastManager.CreateToast("Can't open link").WithContent("The saved website isn't a web address.").WithDelay(2).ShowError();
            return;
        }
        var launcher = TopLevel.GetTopLevel(this)?.Launcher;
        if (launcher != null) await launcher.LaunchUriAsync(uri);
    }

    // Copies a password or 2FA code through SecureClipboard: kept out of Win+V history and
    // cloud sync, and cleared after 30 s or on lock if nothing else was copied since.
    private static Task CopySecretAsync(TopLevel topLevel, PasswordListViewModel viewModel, string secret, string what) =>
        viewModel.SecureClipboard.CopySecretAsync(topLevel, secret, () =>
            viewModel._toastManager
                .CreateToast("Clipboard cleared")
                .WithContent($"Your copied {what} has been cleared from the clipboard.")
                .WithDelay(3)
                .Show());
    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }


    private async void CopyTextButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            if (sender is Control { Tag: string text })
            {
                var topLevel = TopLevel.GetTopLevel(this);
                var clipboard = topLevel?.Clipboard;
                if (clipboard == null) return;
                if (DataContext is PasswordListViewModel viewModel)
                {
                    await clipboard.SetTextAsync(text);
                    viewModel._toastManager.CreateToast("Copied to clipboard!")
                                        .WithContent("The selected text has been copied.")
                                        .WithDelay(1)
                                        .Show();
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error copying password: {ex.Message}");
            if (DataContext is PasswordListViewModel viewModel)
            {
                viewModel._toastManager.CreateToast("Copy Failed")
                                  .WithContent("An unexpected error occurred while trying to copy the text.")
                                  .WithDelay(2)
                                  .ShowError();
            }
        }

    }

    private async void CopyPasswordButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            if (sender is Control { Tag: Guid passwordId })
            {
                var topLevel = TopLevel.GetTopLevel(this);
                if (topLevel?.Clipboard == null) return;

                if (DataContext is PasswordListViewModel viewModel)
                {
                    var password = await viewModel.GetPasswordAsync(passwordId);
                    if (password != null)
                    {
                        await CopySecretAsync(topLevel, viewModel, password, "password");
                        viewModel._toastManager.CreateToast("Password copied!")
                          .WithContent("Kept out of clipboard history. Clears in 30 seconds or when you lock.")
                          .WithDelay(3)
                          .Show();
                    }
                    else
                    {
                        viewModel._toastManager.CreateToast("Password Not Found")
                                         .WithContent("Could not retrieve the password. It might be missing or corrupted.")
                                         .WithDelay(1)
                                         .Show();
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error copying password: {ex.Message}");
            if (DataContext is PasswordListViewModel viewModel)
            {
                viewModel._toastManager.CreateToast("Copy Failed")
                                      .WithContent("An unexpected error occurred while trying to copy the password.")
                                      .WithDelay(2)
                                      .ShowError();
            }
        }
    }

    private async void CopyTotpButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            if (sender is not Button button || button.Tag is not string code || string.IsNullOrWhiteSpace(code)) return;

            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.Clipboard == null || DataContext is not PasswordListViewModel viewModel) return;

            await CopySecretAsync(topLevel, viewModel, code, "2FA code");
            viewModel._toastManager.CreateToast("2FA code copied!")
                .WithContent($"Valid for {PasswordVault.Services.Totp.TotpService.GetSecondsRemaining()}s. Clears from the clipboard in 30 seconds.")
                .WithDelay(3)
                .Show();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error copying 2FA code: {ex.Message}");
            if (DataContext is PasswordListViewModel viewModel)
            {
                viewModel._toastManager.CreateToast("Copy Failed")
                                  .WithContent("Could not generate the 2FA code. Check the secret key.")
                                  .WithDelay(2)
                                  .ShowError();
            }
        }
    }

    private async void CategoryChip_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            if (sender is not Button { DataContext: Password password } button || DataContext is not PasswordListViewModel viewModel) return;

            var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
            foreach (var category in await viewModel.GetCategoriesAsync())
            {
                var item = new MenuItem
                {
                    Header = category.Name,
                    Icon = new FontAwesomeIcon { Value = category.Icon, Width = 16, Height = 16, Foreground = new SolidColorBrush(Color.Parse(category.Color)) },
                };
                item.Click += async (_, _) => await viewModel.SetCategoryAsync(password, category);
                flyout.Items.Add(item);
            }
            flyout.ShowAt(button);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error opening category picker: {ex.Message}");
        }
    }

    private async void PasswordSearch_TextChanged(object? sender, TextChangedEventArgs e)
    {
        try
        {
            if (DataContext is PasswordListViewModel viewModel)
            {
                await viewModel.ExecuteSearchAsync();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Searching Password error : {ex.Message}");
            if (DataContext is PasswordListViewModel viewModel)
            {
                viewModel._toastManager.CreateToast("Searching Failed")
                                      .WithContent("An unexpected error occurred while trying to search.")
                                      .WithDelay(2)
                                      .ShowError();
            }
        }
        finally
        {

        }
    }

    private async void FilterButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            if (DataContext is PasswordListViewModel viewModel)
            {
                await viewModel.OpenFilterPopupCommand.ExecuteAsync(null);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error opening filter popup: {ex.Message}");
        }
    }

}