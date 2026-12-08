using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SnowDownloader.Core.Models;
using SnowDownloader.WinUI.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace SnowDownloader.WinUI.Views;

/// <summary>Página Converter: formato, arquivos, fila de conversões.</summary>
public sealed partial class ConvertPage : UserControl
{
    private readonly ConvertViewModel _viewModel = App.ViewModel.Convert;

    public ConvertPage()
    {
        InitializeComponent();
        DataContext = _viewModel;
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _viewModel.SelectedJobs = JobsList.SelectedItems.Cast<JobItem>().ToList();
        _viewModel.CancelSelectedCommand.RaiseCanExecuteChanged();
    }

    private void OnItemDoubleTapped(object sender, Microsoft.UI.Xaml.Input.DoubleTappedRoutedEventArgs e) =>
        _viewModel.OpenFileCommand.Execute(null);

    private void OnOpenFileClicked(object sender, RoutedEventArgs e) => _viewModel.OpenFileCommand.Execute(null);
    private void OnShowInFolderClicked(object sender, RoutedEventArgs e) => _viewModel.ShowInFolderCommand.Execute(null);
    private void OnCopyPathsClicked(object sender, RoutedEventArgs e) => _viewModel.CopyPathsCommand.Execute(null);
    private void OnCancelClicked(object sender, RoutedEventArgs e) => _viewModel.CancelSelectedCommand.Execute(null);
    private void OnRetryClicked(object sender, RoutedEventArgs e) => _viewModel.RetrySelectedCommand.Execute(null);
    private void OnRemoveClicked(object sender, RoutedEventArgs e) => _viewModel.RemoveSelectedCommand.Execute(null);

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Soltar para converter";
    }

    // Arrastar arquivos (ou uma pasta inteira) para a janela.
    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var items = await e.DataView.GetStorageItemsAsync();
        var paths = items.Select(i => i.Path).ToList();
        if (paths.Count == 0)
        {
            return;
        }

        await _viewModel.AddFilesAsync(paths);
    }
}
