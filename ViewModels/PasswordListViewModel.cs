using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PasswordVault.Helper;
using PasswordVault.Models;
using PasswordVault.Services;
using PasswordVault.Services.Auth;
using PasswordVault.Services.Database;
using PasswordVault.Services.Crypto;
using PasswordVault.Services.AI;
using PasswordVault.Services.Totp;
using ShadUI;

namespace PasswordVault.ViewModels;

public partial class PasswordListViewModel : ViewModelBase
{
    private readonly DialogManager _dialogManager;
    private readonly AddPasswordDialogViewModel _addPasswordViewModel;
    private readonly IPasswordService _passwordService;
    private readonly IDocumentService _documentService;
    private readonly IAuthService _authService;
    private readonly ICryptoService _cryptoService;
    private readonly ICategoryService _categoryService;
    private readonly IAiCategorizationService _aiService;
    public readonly ToastManager _toastManager;
    public SecureClipboard SecureClipboard { get; }

    public ManageCategoriesViewModel ManageCategoriesVM { get; }

    [ObservableProperty]
    private FilterPopupViewModel _filterViewModel;

    [ObservableProperty]
    private int _activeFilterCount;

    public ListViewOptions ViewOptions { get; } = ListViewOptions.Load();

    [ObservableProperty]
    private bool _isFilterActive;

    [ObservableProperty]
    private ObservableCollection<Password> _passwords = [];

    [ObservableProperty]
    private string? _searchText;

    [ObservableProperty]
    private bool _isSearching;

    [ObservableProperty]
    private bool _isSelectionMode;

    [ObservableProperty]
    private int _selectedCount;

    [ObservableProperty]
    private bool _isAllSelected;

    // AI Categorization State
    public bool IsAiEnabled => _aiService.IsConfigured;
    [ObservableProperty] private bool _isCategorizingPasswords;
    [ObservableProperty] private int _categorizationProgress;

    // Manual bulk categorization
    [ObservableProperty] private ObservableCollection<Category> _bulkCategoryOptions = [];
    [ObservableProperty] private Category? _bulkSelectedCategory;

    public PasswordListViewModel(
        DialogManager dialogManager,
        AddPasswordDialogViewModel addPasswordViewModel,
        IPasswordService passwordService,
        IDocumentService documentService,
        IAuthService authService,
        ICryptoService cryptoService,
        ICategoryService categoryService,
        ToastManager toastManager,
        FilterPopupViewModel filterPopupViewModel,
        IAiCategorizationService aiService,
        ManageCategoriesViewModel manageCategoriesViewModel,
        SecureClipboard secureClipboard
        )
    {
        SecureClipboard = secureClipboard;
        _dialogManager = dialogManager;
        _addPasswordViewModel = addPasswordViewModel;
        _passwordService = passwordService;
        _documentService = documentService;
        _authService = authService;
        _cryptoService = cryptoService;
        _categoryService = categoryService;
        _aiService = aiService;
        _aiService.SettingsChanged += (s, e) => OnPropertyChanged(nameof(IsAiEnabled));
        _toastManager = toastManager;
        _filterViewModel = filterPopupViewModel;
        ManageCategoriesVM = manageCategoriesViewModel;
        _authService.Authenticated += OnAuthenticated;
        _addPasswordViewModel.PasswordAddedSuccessfully += async (s, e) => await ApplyFiltersAsync();
        _addPasswordViewModel.PasswordUpdatedSuccessfully += async (s, e) => await ApplyFiltersAsync();
        _categoryService.CategoriesChanged += async (s, e) => await ApplyFiltersAsync();
        _filterViewModel.FiltersApplied += async (s, e) => await ApplyFiltersAsync();

        var totpTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        totpTimer.Tick += (s, e) => RefreshTotpCodes();
        totpTimer.Start();
    }

    private void RefreshTotpCodes()
    {
        foreach (var password in Passwords)
        {
            if (string.IsNullOrEmpty(password.LiveTwoFactorSecret))
            {
                password.CurrentTotpCode = null;
                continue;
            }

            password.CurrentTotpCode = TotpService.GenerateCode(
                password.LiveTwoFactorSecret, password.TwoFactorAlgorithm, password.TwoFactorDigits, password.TwoFactorPeriod);
            password.TotpSecondsRemaining = TotpService.GetSecondsRemaining(password.TwoFactorPeriod);
            password.TotpProgressFraction = password.TotpSecondsRemaining / (double)Math.Max(1, password.TwoFactorPeriod);
        }
    }

    public void OnAuthenticated(object? sender, EventArgs e)
    {
        LoadInitialPasswordsAsync();
    }

    private async void LoadInitialPasswordsAsync()
    {
        IsSearching = true;
        try
        {
            var allPasswords = await _passwordService.GetAllPasswordsAsync();
            foreach (var password in allPasswords)
            {
                CalculatePasswordStrength(password);
            }
            Passwords = new ObservableCollection<Password>(allPasswords);
            RefreshTotpCodes();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading passwords: {ex.Message}");
            Passwords = [];
        }
        finally
        {
            IsSearching = false;
        }
    }

    private void CalculatePasswordStrength(Password password)
    {
        DecryptLiveTwoFactorSecret(password);

        if (string.IsNullOrEmpty(password.EncryptedPassword)) return;

        Task.Run(() =>
        {
            try
            {
                var decrypted = _cryptoService.DecryptPassword(password.EncryptedPassword);
                var strength = Helper.PasswordGenerator.EvaluatePasswordStrength(decrypted);

                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    password.StrengthText = strength.Level;
                    password.StrengthColor = strength.Score switch
                    {
                        < 30 => "Red",           // Very Weak
                        < 50 => "DarkOrange",    // Weak
                        < 70 => "Orange",        // Moderate
                        < 90 => "LightGreen",    // Strong
                        _ => "Green"             // Very Strong
                    };
                });
            }
            catch
            {
                Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    password.StrengthColor = "Transparent";
                });
            }
        });
    }

    private void DecryptLiveTwoFactorSecret(Password password)
    {
        password.LiveTwoFactorSecret = string.IsNullOrEmpty(password.TwoFactorSecret)
            ? null
            : _cryptoService.DecryptPassword(password.TwoFactorSecret);
    }

    public async Task ExecuteSearchAsync()
    {
        await ApplyFiltersAsync();
    }

    private async Task ApplyFiltersAsync()
    {
        IsSearching = true;
        try
        {
            IEnumerable<Password> passwords;
            var searchTerm = SearchText;
            if (string.IsNullOrWhiteSpace(searchTerm))
            {
                passwords = await _passwordService.GetAllPasswordsAsync();
            }
            else
            {
                passwords = await _passwordService.SearchPasswordsAsync(searchTerm);
            }

            foreach (var password in passwords) CalculatePasswordStrength(password);
            passwords = ApplyInMemoryFilters(passwords);
            Passwords = new ObservableCollection<Password>(passwords);
            RefreshTotpCodes();

            IsFilterActive = FilterViewModel.IsAnyFilterActive;
            ActiveFilterCount = CalculateActiveFilterCount();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error applying filters: {ex.Message}");
            Passwords = [];
        }
        finally
        {
            IsSearching = false;
        }
    }

    private IEnumerable<Password> ApplyInMemoryFilters(IEnumerable<Password> passwords)
    {
        var filtered = passwords;

        // Category filter
        if (FilterViewModel.SelectedCategory != null)
        {
            filtered = filtered.Where(p => p.Category?.Id == FilterViewModel.SelectedCategory.Id);
        }

        // Favorites filter
        if (FilterViewModel.ShowFavoritesOnly)
        {
            filtered = filtered.Where(p => p.IsFavorite);
        }

        // Sort
        filtered = FilterViewModel.SelectedSortOption switch
        {
            "Title A-Z" => filtered.OrderBy(p => p.Title),
            "Title Z-A" => filtered.OrderByDescending(p => p.Title),
            "Oldest First" => filtered.OrderBy(p => p.CreatedAt),
            "Last Used" => filtered.OrderByDescending(p => p.LastUsed),
            _ => filtered.OrderByDescending(p => p.CreatedAt) // "Newest First" default
        };

        return filtered;
    }

    private int CalculateActiveFilterCount()
    {
        int count = 0;
        if (FilterViewModel.SelectedCategory != null) count++;
        if (FilterViewModel.ShowFavoritesOnly) count++;
        if (FilterViewModel.SelectedSortOption != "Newest First") count++;
        return count;
    }

    [RelayCommand]
    private async Task OpenFilterPopupAsync()
    {
        await FilterViewModel.LoadCategoriesAsync();
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await ApplyFiltersAsync();
    }

    // Empty-state support: the list shows a hint instead of a blank area when it has no rows.
    public bool IsListEmpty => Passwords.Count == 0 && !IsSearching;
    public bool IsNarrowed => !string.IsNullOrWhiteSpace(SearchText) || IsFilterActive;
    public bool IsVaultEmpty => IsListEmpty && !IsNarrowed;
    public bool IsNoMatches => IsListEmpty && IsNarrowed;
    public string CountText => Passwords.Count == 1 ? "1 item" : $"{Passwords.Count} items";

    partial void OnPasswordsChanged(ObservableCollection<Password>? oldValue, ObservableCollection<Password> newValue)
    {
        if (oldValue != null) oldValue.CollectionChanged -= OnPasswordsCollectionChanged;
        newValue.CollectionChanged += OnPasswordsCollectionChanged;
        NotifyListState();
    }

    private void OnPasswordsCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => NotifyListState();
    partial void OnIsSearchingChanged(bool value) => NotifyListState();
    partial void OnSearchTextChanged(string? value) => NotifyListState();
    partial void OnIsFilterActiveChanged(bool value) => NotifyListState();

    private void NotifyListState()
    {
        OnPropertyChanged(nameof(IsListEmpty));
        OnPropertyChanged(nameof(IsNarrowed));
        OnPropertyChanged(nameof(IsVaultEmpty));
        OnPropertyChanged(nameof(IsNoMatches));
        OnPropertyChanged(nameof(CountText));
    }

    // ClearFilters raises FiltersApplied, which reloads the list with the now-empty search.
    [RelayCommand]
    private void ClearSearchAndFilters()
    {
        SearchText = null;
        FilterViewModel.ClearFiltersCommand.Execute(null);
    }

    [RelayCommand]
    public async Task ShowAddPasswordDialog()
    {
        await _addPasswordViewModel.InitializeAsync();
        _dialogManager.CreateDialog(_addPasswordViewModel)
            .WithMinWidth(500)
            .WithSuccessCallback(() =>
            {
            })
            .WithCancelCallback(() =>
            {
            })
            .Dismissible()
            .Show();
    }

    [RelayCommand]
    private void EditPassword(Password? passwordToEdit)
    {
        if (passwordToEdit == null) return;

        _addPasswordViewModel.SetPasswordToEdit(passwordToEdit);

        _dialogManager.CreateDialog(_addPasswordViewModel)
            .WithMinWidth(500)
            .WithSuccessCallback(async () =>
            {
                await RefreshAsync();
            })
            .WithCancelCallback(() =>
            {
            })
            .Dismissible()
            .Show();
    }

    [RelayCommand]
    private async Task DuplicatePassword(Password? source)
    {
        if (source == null) return;
        try
        {
            var duplicate = new Password
            {
                Title = source.Title + " (Copy)",
                Username = source.Username,
                EncryptedPassword = source.EncryptedPassword,
                Url = source.Url,
                Notes = source.Notes,
                Category = source.Category,
                Tags = [.. source.Tags],
                IsFavorite = source.IsFavorite,
                TwoFactorSecret = source.TwoFactorSecret,
            };

            await _passwordService.AddPasswordAsync(duplicate);

            var sourceDocuments = await _documentService.GetDocumentsForPasswordAsync(source.Id);
            foreach (var d in sourceDocuments)
            {
                using var content = await _documentService.OpenDocumentAsync(d.Id);
                await _documentService.AddDocumentAsync(new VaultDocument
                {
                    PasswordId = duplicate.Id,
                    FolderId = d.FolderId,
                    FileName = d.FileName,
                    ContentType = d.ContentType,
                    SizeBytes = d.SizeBytes,
                }, content);
            }

            await RefreshAsync();

            _toastManager.CreateToast("Duplicated")
                .WithContent($"'{source.Title}' has been duplicated.")
                .ShowSuccess();
        }
        catch (Exception ex)
        {
            _toastManager.CreateToast("Duplicate Failed")
                .WithContent($"Could not duplicate entry: {ex.Message}")
                .ShowError();
        }
    }

    [RelayCommand]
    private async Task DeletePassword(Password password)
    {
        if (password == null) return;

        try
        {
            await _passwordService.DeletePasswordAsync(password.Id);
            Passwords.Remove(password);

            _toastManager.CreateToast("Password Deleted")
                .WithContent($"{password.Title} has been deleted.")
                .WithDelay(2)
                .Show();
        }
        catch (Exception ex)
        {
            _toastManager.CreateToast("Delete Failed")
                .WithContent($"Failed to delete password: {ex.Message}")
                .WithDelay(2)
                .ShowError();
        }
    }

    [RelayCommand]
    public void ConfirmDeletePassword(Password? passwordToDelete)
    {
        if (passwordToDelete == null || passwordToDelete.Id == Guid.Empty) return;

        _dialogManager.CreateDialog("Confirm Deletion", $"Are you sure you want to delete the password entry for '{passwordToDelete.Title}'?")
            .WithPrimaryButton("Continue", async () => await DeletePasswordAsync(passwordToDelete), DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel")
            .Dismissible()
            .Show();
    }

    private async Task DeletePasswordAsync(Password? passwordToDelete)
    {
        try
        {
            if (passwordToDelete == null || passwordToDelete.Id == Guid.Empty) return;
            await _passwordService.DeletePasswordAsync(passwordToDelete.Id);
            await RefreshAsync();
            _toastManager.CreateToast("Deleted").WithContent($"Password '{passwordToDelete.Title}' has been deleted.").ShowSuccess();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error deleting password: {ex.Message}");
            _toastManager.CreateToast("Error").WithContent("Failed to delete password. Please try again").ShowError();
        }
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync(Password? password)
    {
        if (password == null) return;
        password.IsFavorite = !password.IsFavorite;
        try
        {
            await _passwordService.UpdatePasswordAsync(password);
            var index = Passwords.IndexOf(password);
            if (index != -1)
            {
                Passwords[index] = Passwords[index];
            }
        }
        catch (Exception ex)
        {
            password.IsFavorite = !password.IsFavorite;
            Console.WriteLine($"Error updating favorite status: {ex.Message}");
        }
    }

    // Shows the plaintext in the list for a short peek, then masks it again on its own.
    // Concurrent so the button stays clickable (to hide early) while the auto-hide delay runs.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleRevealPassword(Password password)
    {
        if (password.RevealedPassword != null)
        {
            password.RevealedPassword = null;
            return;
        }

        string revealed;
        try
        {
            revealed = await GetPasswordAsync(password.Id);
        }
        catch (Exception)
        {
            _toastManager.CreateToast("Couldn't Show Password")
                .WithContent("The password could not be decrypted.")
                .WithDelay(2)
                .ShowError();
            return;
        }

        password.RevealedPassword = revealed;
        await Task.Delay(TimeSpan.FromSeconds(15));
        // A hide-and-show in the meantime decrypts a fresh string, so this only masks our own reveal.
        if (ReferenceEquals(password.RevealedPassword, revealed))
            password.RevealedPassword = null;
    }

    public Task<IEnumerable<Category>> GetCategoriesAsync() => _categoryService.GetAllCategoriesAsync();

    public async Task SetCategoryAsync(Password password, Category category)
    {
        var previous = password.Category;
        password.Category = category;
        try
        {
            await _passwordService.UpdatePasswordAsync(password);
            var index = Passwords.IndexOf(password);
            if (index != -1)
            {
                Passwords[index] = Passwords[index];
            }
        }
        catch (Exception ex)
        {
            password.Category = previous;
            _toastManager.CreateToast("Categorize Failed")
                .WithContent($"Failed to update category: {ex.Message}")
                .ShowError();
        }
    }

    public async Task<string> GetPasswordAsync(Guid? passwordId)
    {
        if (passwordId == null) return string.Empty;
        try
        {
            return await _passwordService.GetDecryptedPasswordAsync(passwordId.Value);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error decrypting/copying password: {ex.Message}");
            throw new InvalidOperationException("Failed to retrieve password", ex);
        }
    }

    [RelayCommand]
    private void ToggleSelectionMode()
    {
        IsSelectionMode = !IsSelectionMode;
        if (!IsSelectionMode)
        {
            ClearSelections();
        }
    }

    [RelayCommand]
    private void SelectionChanged()
    {
        UpdateSelectedCount();
    }

    [RelayCommand]
    private void SelectAll()
    {
        IsAllSelected = !IsAllSelected;
        foreach (var password in Passwords)
        {
            password.IsSelected = IsAllSelected;
        }
        UpdateSelectedCount();
    }

    public void UpdateSelectedCount()
    {
        SelectedCount = Passwords.Count(p => p.IsSelected);
        IsAllSelected = Passwords.Count > 0 && SelectedCount == Passwords.Count;
    }

    private void ClearSelections()
    {
        foreach (var password in Passwords)
        {
            password.IsSelected = false;
        }
        SelectedCount = 0;
        IsAllSelected = false;
    }

    [RelayCommand]
    private void ConfirmDeleteSelected()
    {
        if (SelectedCount == 0) return;

        _dialogManager.CreateDialog("Confirm Deletion", $"Are you sure you want to delete {SelectedCount} password(s)? This action cannot be undone.")
            .WithPrimaryButton("Delete", async () => await DeleteSelectedAsync(), DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel")
            .Dismissible()
            .Show();
    }

    private async Task DeleteSelectedAsync()
    {
        try
        {
            var selectedIds = Passwords.Where(p => p.IsSelected).Select(p => p.Id).ToList();
            var count = await _passwordService.DeleteMultiplePasswordsAsync(selectedIds);

            IsSelectionMode = false;
            ClearSelections();
            await RefreshAsync();

            _toastManager.CreateToast("Deleted")
                .WithContent($"{count} password(s) deleted successfully.")
                .ShowSuccess();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error deleting passwords: {ex.Message}");
            _toastManager.CreateToast("Error")
                .WithContent("Failed to delete selected passwords. Please try again.")
                .ShowError();
        }
    }

    [RelayCommand]
    private async Task OpenBulkCategorizePopupAsync()
    {
        var categories = await _categoryService.GetAllCategoriesAsync();
        BulkCategoryOptions = new ObservableCollection<Category>(categories);
    }

    [RelayCommand]
    private async Task ApplyBulkCategoryAsync()
    {
        if (BulkSelectedCategory == null) return;

        var targetPasswords = Passwords.Where(p => p.IsSelected).ToList();
        if (targetPasswords.Count == 0) return;

        try
        {
            foreach (var password in targetPasswords)
            {
                password.Category = BulkSelectedCategory;
                await _passwordService.UpdatePasswordAsync(password);
            }

            IsSelectionMode = false;
            ClearSelections();
            BulkSelectedCategory = null;
            await RefreshAsync();

            _toastManager.CreateToast("Categorized")
                .WithContent($"Updated category for {targetPasswords.Count} entries.")
                .ShowSuccess();
        }
        catch (Exception ex)
        {
            _toastManager.CreateToast("Categorize Failed")
                .WithContent($"Failed to update categories: {ex.Message}")
                .ShowError();
        }
    }

    [RelayCommand]
    private async Task AutoCategorizeSelected()
    {
        var targetPasswords = Passwords.Where(p => !IsSelectionMode || p.IsSelected).ToList();
        if (targetPasswords.Count == 0) return;

        IsCategorizingPasswords = true;
        CategorizationProgress = 0;
        try
        {
            var categories = (await _categoryService.GetAllCategoriesAsync()).ToList();
            var results = await _aiService.CategorizeAsync(
                [.. targetPasswords.Select(p => (p.Title, p.Url))],
                [.. categories.Select(c => c.Name)],
                progress => CategorizationProgress = progress);

            var suggestions = targetPasswords.Zip(results)
                .Where(x => x.Second != null && !x.Second.Equals(x.First.Category?.Name, StringComparison.OrdinalIgnoreCase))
                .Select(x => new CategorySuggestion(x.First, x.Second!,
                    isNew: !categories.Any(c => c.Name.Equals(x.Second, StringComparison.OrdinalIgnoreCase))))
                .ToList();

            if (suggestions.Count == 0)
            {
                _toastManager.CreateToast("Nothing to change")
                    .WithContent("The AI agrees with the current categories.")
                    .ShowInfo();
                return;
            }

            _dialogManager.CreateDialog(new CategorySuggestionsViewModel(_dialogManager, suggestions))
                .WithMinWidth(600)
                .WithSuccessCallback(async () => await ApplyCategorySuggestionsAsync([.. suggestions.Where(s => s.IsSelected)], categories))
                .Dismissible()
                .Show();
        }
        catch (Exception ex)
        {
            _toastManager.CreateToast("AI Categorization Error")
                .WithContent(ex.Message)
                .ShowError();
        }
        finally
        {
            IsCategorizingPasswords = false;
        }
    }

    private async Task ApplyCategorySuggestionsAsync(List<CategorySuggestion> accepted, List<Category> categories)
    {
        try
        {
            foreach (var suggestion in accepted)
            {
                var category = categories.FirstOrDefault(c => c.Name.Equals(suggestion.Category, StringComparison.OrdinalIgnoreCase));
                if (category == null)
                {
                    category = await _categoryService.AddCategoryAsync(new Category { Name = suggestion.Category });
                    categories.Add(category);
                }

                suggestion.Password.Category = category;
                await _passwordService.UpdatePasswordAsync(suggestion.Password);
            }

            if (IsSelectionMode)
            {
                IsSelectionMode = false;
                ClearSelections();
            }

            await RefreshAsync();

            _toastManager.CreateToast("AI Categorization Complete")
                .WithContent($"Updated categories for {accepted.Count} entries.")
                .ShowSuccess();
        }
        catch (Exception ex)
        {
            _toastManager.CreateToast("AI Categorization Error")
                .WithContent(ex.Message)
                .ShowError();
        }
    }
}
