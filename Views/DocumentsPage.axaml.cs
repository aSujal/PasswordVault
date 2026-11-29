using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using PasswordVault.Models;
using PasswordVault.ViewModels;
using ShadUI;

namespace PasswordVault.Views;

public partial class DocumentsPage : UserControl
{
    public DocumentsPage()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => SetDropOverlay(false));
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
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

    // Files dropped anywhere on the page go into the selected folder (the root for All/Favorites/
    // Attached). Trash is the one view that can't receive files.
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var accepts = e.DataTransfer.Contains(DataFormat.File)
            && DataContext is DocumentListViewModel { IsTrashView: false };
        e.DragEffects = accepts ? DragDropEffects.Copy : DragDropEffects.None;
        SetDropOverlay(accepts);
        e.Handled = true;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        SetDropOverlay(false);
        if (DataContext is not DocumentListViewModel { IsTrashView: false } viewModel) return;
        try
        {
            var paths = (e.DataTransfer.TryGetFiles() ?? [])
                .OfType<IStorageFile>()
                .Select(f => f.TryGetLocalPath())
                .OfType<string>()
                .ToList();
            if (paths.Count > 0) await viewModel.AddFilesAsync(paths);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Drop error: {ex.Message}");
            viewModel._toastManager.CreateToast("Add Failed")
                .WithContent("The dropped files couldn't be added.")
                .ShowError();
        }
    }

    private void SetDropOverlay(bool visible)
    {
        var overlay = this.FindControl<Border>("DropOverlay");
        if (overlay != null) overlay.IsVisible = visible;
        var target = this.FindControl<TextBlock>("DropTargetText");
        if (target != null && DataContext is DocumentListViewModel vm)
            target.Text = vm.SelectedNode is { IsPseudoNode: false } node ? $"Into {node.Name}" : "Into All Documents";
    }

    // Double-clicking a row previews it, unless the double-click landed on one of its buttons.
    private void DocumentRow_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: VaultDocument document } row || DataContext is not DocumentListViewModel viewModel) return;
        for (var v = e.Source as Visual; v != null && v != row; v = v.GetVisualParent())
            if (v is Button or CheckBox) return;
        viewModel.PreviewDocumentCommand.Execute(document);
    }

    private async void AddDocumentButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null || DataContext is not DocumentListViewModel viewModel) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select Documents to Add",
                AllowMultiple = true,
            });

            if (files == null || files.Count == 0) return;

            await viewModel.AddFilesAsync([.. files.Select(f => f.Path.LocalPath)]);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Add document error: {ex.Message}");
            if (DataContext is DocumentListViewModel viewModel)
            {
                viewModel._toastManager.CreateToast("Add Failed")
                    .WithContent("An unexpected error occurred while adding documents.")
                    .ShowError();
            }
        }
    }

    // All/Favorites/Attached/Trash are fixed views, not folders - nothing to edit or delete.
    private void FolderContextMenu_Opening(object? sender, CancelEventArgs e) =>
        e.Cancel = sender is ContextMenu { DataContext: DocumentFolderNode { IsPseudoNode: true } };

    private async void DocumentSearch_TextChanged(object? sender, TextChangedEventArgs e)
    {
        try
        {
            if (DataContext is DocumentListViewModel viewModel)
            {
                await viewModel.ExecuteSearchAsync();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Searching documents error: {ex.Message}");
        }
    }
}
