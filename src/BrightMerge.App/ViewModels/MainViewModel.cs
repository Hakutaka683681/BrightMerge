using BrightMerge.App.Services;
using BrightMerge.Core.Models;

namespace BrightMerge.App.ViewModels;

/// <summary>
/// メインウィンドウの状態および操作ロジックを提供する ViewModel です。
/// </summary>
public sealed class MainViewModel : ViewModelBase
{
    private string _statusMessage = "準備完了 — 画像またはフォルダをドロップして開始（Step 2〜3 で合成・UI 本実装）";
    private CompositeMode _selectedMode = CompositeMode.Lighten;

    /// <summary>ウィンドウタイトル（バージョン表記付き）。</summary>
    public string WindowTitle => $"{AppInfoService.ProductName} v{AppInfoService.Version}";

    /// <summary>画面表示用のバージョンラベル。</summary>
    public string VersionDisplay => $"v{AppInfoService.Version}";

    /// <summary>現在選択されている合成モード。</summary>
    public CompositeMode SelectedMode
    {
        get => _selectedMode;
        set => SetProperty(ref _selectedMode, value);
    }

    /// <summary>下部ステータスバーに表示するメッセージ。</summary>
    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }
}
