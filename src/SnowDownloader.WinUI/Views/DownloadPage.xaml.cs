using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SnowDownloader.Core.Models;
using SnowDownloader.Core.Services;
using SnowDownloader.WinUI.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace SnowDownloader.WinUI.Views;

/// <summary>Página Baixar: colar link, opções, fila de downloads.</summary>
public sealed partial class DownloadPage : UserControl
{
    private readonly DownloadViewModel _viewModel = App.ViewModel.Download;
    private int _prevUrlLength;
    private long _pasteGeneration;

    public DownloadPage()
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
    private void OnConvertFileClicked(object sender, RoutedEventArgs e) => _viewModel.ConvertSelected();
    private void OnCopyLinksClicked(object sender, RoutedEventArgs e) => _viewModel.CopyLinksCommand.Execute(null);
    private void OnCancelClicked(object sender, RoutedEventArgs e) => _viewModel.CancelSelectedCommand.Execute(null);
    private void OnRetryClicked(object sender, RoutedEventArgs e) => _viewModel.RetrySelectedCommand.Execute(null);
    private void OnRemoveClicked(object sender, RoutedEventArgs e) => _viewModel.RemoveSelectedCommand.Execute(null);

    // "Colou e foi": quando entra um bloco grande de texto de uma vez (colar),
    // espera um instante e começa a baixar sozinho. Digitar à mão não dispara.
    private void OnUrlTextChanged(object sender, TextChangedEventArgs e)
    {
        var text = UrlTextBox.Text;
        var grew = text.Length - _prevUrlLength;
        _prevUrlLength = text.Length;
        if (grew < 8)
        {
            return;
        }

        var generation = ++_pasteGeneration;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            if (generation != _pasteGeneration)
            {
                return; // chegou mais texto, esse disparo ficou velho
            }

            await _viewModel.AddUrlsAsync(App.CurrentWindow(), UrlTextBox.Text, silent: true);
        };
        timer.Start();
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Soltar para baixar os links";
    }

    // Arrastar arquivos .txt com links para a janela.
    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var items = await e.DataView.GetStorageItemsAsync();
        var found = new List<string>();
        foreach (var item in items.OfType<StorageFile>())
        {
            try
            {
                var properties = await item.GetBasicPropertiesAsync();
                if (properties.Size > 4 * 1024 * 1024)
                {
                    continue;
                }

                var text = await FileIO.ReadTextAsync(item);
                found.AddRange(UrlHelper.ExtractUrls(text));
            }
            catch
            {
                // Ignora arquivos que não dá para ler.
            }
        }

        if (found.Count == 0)
        {
            App.ViewModel.StatusText = "Não achei links nos arquivos arrastados (use um .txt com um link por linha).";
            return;
        }

        await _viewModel.EnqueueAsync(App.CurrentWindow(), found);
    }
}
