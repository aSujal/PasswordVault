using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using PasswordVault.Extensions;
using PasswordVault.Helper;
using PasswordVault.Services;
using PasswordVault.Services.AI;
using PasswordVault.Services.Auth;
using PasswordVault.Services.Crypto;
using PasswordVault.Services.Database;
using PasswordVault.Services.ImportExport;
using PasswordVault.Services.Sync;
using PasswordVault.ViewModels;
using PasswordVault.Views;
using ShadUI;

namespace PasswordVault;

public partial class App : Application
{
    private IServiceProvider _serviceProvider = null!;
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        ConfigureServices();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _serviceProvider.GetRequiredService<ThemeService>().ApplySaved();

            // Clean up any decrypted document temp files a previous run left behind (crash,
            // forced kill) before anything in this run could open new ones.
            _serviceProvider.GetRequiredService<Helper.SecureTempFileManager>().SweepStaleFiles();

            // Avoid duplicate validations from both Avalonia and the CommunityToolkit. 
            // More info: https://docs.avaloniaui.net/docs/guides/development-guides/data-validation#manage-validationplugins
            //DisableAvaloniaDataAnnotationValidation();
            var mainViewModel = _serviceProvider.GetRequiredService<MainViewModel>();
            _ = mainViewModel.InitializeAsync();

            var mainWindow = new MainWindow
            {
                DataContext = mainViewModel
            };
            desktop.MainWindow = mainWindow;

            Helper.SingleInstanceGuard.StartActivationListener(() =>
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (mainWindow.WindowState == WindowState.Minimized)
                        mainWindow.WindowState = WindowState.Normal;
                    mainWindow.Show();
                    mainWindow.Activate();
                });
            });
            // desktop.Exit += OnExit;
            desktop.Exit += (_, _) => _serviceProvider.GetRequiredService<Helper.SecureTempFileManager>().ShredAll();
            desktop.Exit += (_, _) => _serviceProvider.GetRequiredService<Helper.SecureClipboard>().ClearIfOwnedOnExit();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ConfigureServices()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICryptoService>(_ =>
            new CryptoService(new byte[32]));
        services.AddSingleton<ThemeService>();
        services.AddSingleton<ShadUI.ToastManager>();

        services.AddSingleton<DatabaseService>();
        services.AddSingleton<IDatabaseService>(sp => sp.GetRequiredService<DatabaseService>());
        services.AddSingleton<SyncService>();
        services.AddSingleton<IAuthService, AuthService>();
        services.AddSingleton<IDocumentService, DocumentService>();
        services.AddSingleton<IDocumentFolderService, DocumentFolderService>();
        services.AddSingleton<IPasswordService, PasswordService>();
        services.AddSingleton<PasswordGenerator>();
        services.AddSingleton<ICategoryService, CategoryService>();
        services.AddSingleton<IImportExportService, ImportExportService>();
        // Generous timeout: a local model may need to load into memory before its first reply
        services.AddHttpClient("Ai", c => c.Timeout = TimeSpan.FromMinutes(5));
        services.AddSingleton<IAiCategorizationService, AiCategorizationService>();

        services.AddSingleton<Helper.SecureTempFileManager>();
        services.AddSingleton<Helper.SecureClipboard>();
        services.AddSingleton<Helper.AutoLock>();

        services.AddSingleton<MainViewModel>();
        services.AddSingleton<PasswordListViewModel>();
        services.AddSingleton<AddCategoryDialogViewModel>();
        services.AddSingleton<DashboardViewModel>();
        services.AddSingleton<AddPasswordDialogViewModel>();
        services.AddSingleton<CategoryViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<SyncViewModel>();
        services.AddSingleton<DialogManager>();
        services.AddSingleton<ManageCategoriesViewModel>();
        services.AddSingleton<FilterPopupViewModel>();
        services.AddSingleton<ImportExportViewModel>();
        services.AddSingleton<BackupSettingsViewModel>();
        services.AddSingleton<AiSettingsViewModel>();
        services.AddTransient<ImportMappingViewModel>();
        services.AddSingleton<DocumentListViewModel>();
        services.AddSingleton<EditDocumentDialogViewModel>();
        services.AddSingleton<AddFolderDialogViewModel>();
        services.AddSingleton<DocumentPreviewViewModel>();

        services.AddSingleton<MainWindow>();
        services.AddSingleton<PasswordsPage>();
        services.AddSingleton<AddPasswordDialog>();
        services.AddSingleton<AddCategoryDialog>();
        services.AddSingleton<DashboardPage>();
        services.AddSingleton<SettingsPage>();
        services.AddSingleton<SyncPage>();
        services.AddTransient<ImportMappingDialog>();
        services.AddTransient<CategorySuggestionsDialog>();
        services.AddSingleton<DocumentsPage>();
        services.AddSingleton<EditDocumentDialog>();
        services.AddSingleton<AddFolderDialog>();
        services.AddSingleton<DocumentPreviewDialog>();

        _serviceProvider = services.BuildServiceProvider(validateScopes: true)
                                    .RegisterDialogs();
    }

    // private void DisableAvaloniaDataAnnotationValidation()
    // {
    //     // Get an array of plugins to remove
    //     var dataValidationPluginsToRemove =
    //         BindingPlugins.DataValidators.OfType<DataAnnotationsValidationPlugin>().ToArray();
    // 
    //     // remove each entry found
    //     foreach (var plugin in dataValidationPluginsToRemove)
    //     {
    //         BindingPlugins.DataValidators.Remove(plugin);
    //     }
    // }
}