using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace PasswordVault.Views;

public partial class DashboardPage : UserControl
{
    public DashboardPage()
    {
        InitializeComponent();
    }
    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void EntryRow_Tapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (sender is Control { Tag: PasswordVault.Models.Password password } && DataContext is PasswordVault.ViewModels.DashboardViewModel vm)
            vm.OpenPasswordCommand.Execute(password);
    }
}