using System.Windows.Media.Imaging;
using BrightMerge.Core.Models;

namespace BrightMerge.App.ViewModels;

/// <summary>
/// 一覧に表示する 1 コマ分の状態とサムネイルを管理する ViewModel です。
/// </summary>
public sealed class FrameItemViewModel : ViewModelBase
{
    private readonly Action _onEnabledChanged;
    private int _index;
    private BitmapSource? _thumbnail;
    private bool _isReferenceFrame;
    private bool _isResolutionMismatch;

    public FrameItemViewModel(ImageFrame model, int index, Action onEnabledChanged)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        _index = index;
        _onEnabledChanged = onEnabledChanged ?? throw new ArgumentNullException(nameof(onEnabledChanged));
    }

    public ImageFrame Model { get; }

    public string FilePath => Model.FilePath;

    public string FileName => Model.FileName;

    public int Width => Model.Width;

    public int Height => Model.Height;

    public DateTime? CapturedAt => Model.CapturedAt;

    public int Index
    {
        get => _index;
        set
        {
            if (SetProperty(ref _index, value))
            {
                OnPropertyChanged(nameof(IndexDisplay));
            }
        }
    }

    public string IndexDisplay => $"#{Index:D3}";

    public string DimensionsText => Width > 0 && Height > 0 ? $"{Width} × {Height}" : "寸法不明";

    public string CapturedAtText => CapturedAt?.ToString("yyyy/MM/dd HH:mm:ss") ?? string.Empty;

    public bool IsEnabled
    {
        get => Model.IsEnabled;
        set
        {
            if (Model.IsEnabled == value)
            {
                return;
            }

            Model.IsEnabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ItemOpacity));
            _onEnabledChanged();
        }
    }

    public double ItemOpacity => IsEnabled ? 1.0 : 0.45;

    public BitmapSource? Thumbnail
    {
        get => _thumbnail;
        set => SetProperty(ref _thumbnail, value);
    }

    public bool IsReferenceFrame
    {
        get => _isReferenceFrame;
        set => SetProperty(ref _isReferenceFrame, value);
    }

    public bool IsResolutionMismatch
    {
        get => _isResolutionMismatch;
        set => SetProperty(ref _isResolutionMismatch, value);
    }

    public void SetEnabledSilently(bool enabled)
    {
        if (Model.IsEnabled == enabled)
        {
            return;
        }

        Model.IsEnabled = enabled;
        OnPropertyChanged(nameof(IsEnabled));
        OnPropertyChanged(nameof(ItemOpacity));
    }
}
