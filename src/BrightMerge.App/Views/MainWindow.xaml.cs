using System.Windows;
using BrightMerge.App.ViewModels;

namespace BrightMerge.App.Views;

/// <summary>
/// アプリケーションのメインウィンドウです。
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }
}
