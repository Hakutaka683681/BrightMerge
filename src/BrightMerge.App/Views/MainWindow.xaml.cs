using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using BrightMerge.App.ViewModels;

namespace BrightMerge.App.Views;

/// <summary>
/// アプリケーションのメインウィンドウです。
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();

        _viewModel = new MainViewModel();
        DataContext = _viewModel;

        var settings = _viewModel.InitialSettings;
        Width = settings.WindowWidth;
        Height = settings.WindowHeight;
        if (settings.IsMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private void Window_PreviewDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            return;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is string[] droppedPaths && droppedPaths.Length > 0)
        {
            e.Handled = true;
            await _viewModel.AddPathsAsync(droppedPaths);
        }
    }

    private void FramesListBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && _viewModel.SelectedFrame is not null)
        {
            _viewModel.SelectedFrame.IsEnabled = !_viewModel.SelectedFrame.IsEnabled;
            e.Handled = true;
        }
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        var bounds = WindowState == WindowState.Normal
            ? new Rect(Left, Top, ActualWidth, ActualHeight)
            : RestoreBounds;

        _viewModel.SaveSettings(
            bounds.Width > 0 ? bounds.Width : Width,
            bounds.Height > 0 ? bounds.Height : Height,
            WindowState == WindowState.Maximized);

        _viewModel.Dispose();
    }
}
