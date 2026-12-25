using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using BrightMerge.App.Commands;
using BrightMerge.App.Services;
using BrightMerge.App.Views;
using BrightMerge.Core.Configuration;
using BrightMerge.Core.Export;
using BrightMerge.Core.Imaging;
using BrightMerge.Core.Models;

namespace BrightMerge.App.ViewModels;

/// <summary>
/// メインウィンドウ全体の状態・コマンド・非同期合成・書き出し・設定永続化を管理します。
/// </summary>
public sealed class MainViewModel : ViewModelBase, IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly FileDialogService _dialogService;
    private readonly ThumbnailCacheService _thumbnailService;
    private readonly IImageCompositor _compositor;
    private readonly IGapFiller _gapFiller;
    private readonly IImageExporter _exporter;
    private readonly AppSettings _settings;

    private CancellationTokenSource? _compositeCts;
    private CancellationTokenSource? _singlePreviewCts;
    private CancellationTokenSource? _thumbnailCts;
    private CompositeResult? _rawCompositeResult;
    private CompositeResult? _gapFilledCompositeResult;

    private FrameItemViewModel? _selectedFrame;
    private PreviewDisplayMode _previewMode = PreviewDisplayMode.SingleFrame;
    private BitmapSource? _singlePreviewBitmap;
    private BitmapSource? _rawCompositeBitmap;
    private BitmapSource? _compositeBitmap;
    private BitmapSource? _referenceFrameBitmap;
    private BitmapSource? _referenceBitmap;
    private double _splitRatio = 0.5;
    private bool _compareBeforeGapFill = true;
    private bool _lastCompositeUsedComet;

    private bool _isLoadingFiles;
    private bool _isCompositing;
    private bool _isExporting;
    private double _progressValue;
    private string _progressText = "待機中";
    private string _statusMessage = "準備完了 — 画像またはフォルダをドラッグ＆ドロップしてください";
    private bool _disposed;

    public MainViewModel()
        : this(
            new SettingsService(),
            new FileDialogService(),
            new ThumbnailCacheService(),
            new StreamingCompositor(),
            new StarTrailGapFiller(),
            new MagickImageExporter())
    {
    }

    public MainViewModel(
        SettingsService settingsService,
        FileDialogService dialogService,
        ThumbnailCacheService thumbnailService,
        IImageCompositor compositor,
        IGapFiller gapFiller,
        IImageExporter exporter)
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _thumbnailService = thumbnailService ?? throw new ArgumentNullException(nameof(thumbnailService));
        _compositor = compositor ?? throw new ArgumentNullException(nameof(compositor));
        _gapFiller = gapFiller ?? throw new ArgumentNullException(nameof(gapFiller));
        _exporter = exporter ?? throw new ArgumentNullException(nameof(exporter));

        _settings = _settingsService.Load();

        ModeOptions =
        [
            new(CompositeMode.Lighten, "比較明（星の軌跡・花火・光跡）"),
            new(CompositeMode.Darken, "比較暗（明部抑制・動体除去）"),
            new(CompositeMode.Average, "加算平均（ノイズ低減・長時間露光風）"),
            new(CompositeMode.Screen, "スクリーン（淡い光の強調）")
        ];

        CometDirectionOptions =
        [
            new(CometFadeDirection.TailToHead, "先頭→末尾へ明るく（標準彗星）"),
            new(CometFadeDirection.HeadToTail, "先頭→末尾へ減衰（逆彗星）"),
            new(CometFadeDirection.BothEnds, "両端フェード（中央が最明）")
        ];

        SortOrderOptions =
        [
            new(FrameSortOrder.FileNameAscending, "ファイル名順"),
            new(FrameSortOrder.CapturedAtAscending, "撮影日時順 (EXIF)")
        ];

        ExportFormatOptions =
        [
            new(ExportFormat.Jpeg, "JPEG (.jpg) - 標準"),
            new(ExportFormat.Png, "PNG (.png) - 可逆圧縮"),
            new(ExportFormat.Tiff16, "16bit TIFF (.tiff) - 現像・高階調"),
            new(ExportFormat.Tiff8, "8bit TIFF (.tiff) - 標準 TIFF")
        ];

        AddFilesCommand = new AsyncRelayCommand(AddFilesAsync, () => !IsBusy);
        AddFolderCommand = new AsyncRelayCommand(AddFolderAsync, () => !IsBusy);
        ClearFramesCommand = new RelayCommand(ClearFrames, () => !IsBusy && Frames.Count > 0);
        EnableAllCommand = new RelayCommand(() => SetAllFramesEnabled(true), () => !IsBusy && Frames.Count > 0);
        DisableAllCommand = new RelayCommand(() => SetAllFramesEnabled(false), () => !IsBusy && Frames.Count > 0);
        RemoveSelectedFrameCommand = new RelayCommand(RemoveSelectedFrame, () => !IsBusy && SelectedFrame is not null);
        ResetPresetDefaultsCommand = new RelayCommand(ResetPresetDefaults, () => !IsBusy);
        StartCompositeCommand = new AsyncRelayCommand(StartCompositeAsync, () => !IsBusy && EnabledFrameCount > 0);
        CancelCompositeCommand = new RelayCommand(CancelComposite, () => IsCompositing);
        ReapplyGapFillCommand = new AsyncRelayCommand(ReapplyGapFillAsync, () => !IsBusy && _rawCompositeResult is not null && IsLightenModeSelected);
        ExportCompositeCommand = new AsyncRelayCommand(ExportCompositeAsync, () => !IsBusy && HasCompositeResult);
    }

    public ObservableCollection<FrameItemViewModel> Frames { get; } = [];

    public IReadOnlyList<ScenePresetDefinition> ScenePresets => ScenePresetCatalog.All;

    public IReadOnlyList<OptionItem<CompositeMode>> ModeOptions { get; }

    public IReadOnlyList<OptionItem<CometFadeDirection>> CometDirectionOptions { get; }

    public IReadOnlyList<OptionItem<FrameSortOrder>> SortOrderOptions { get; }

    public IReadOnlyList<OptionItem<ExportFormat>> ExportFormatOptions { get; }

    public AsyncRelayCommand AddFilesCommand { get; }

    public AsyncRelayCommand AddFolderCommand { get; }

    public RelayCommand ClearFramesCommand { get; }

    public RelayCommand EnableAllCommand { get; }

    public RelayCommand DisableAllCommand { get; }

    public RelayCommand RemoveSelectedFrameCommand { get; }

    public RelayCommand ResetPresetDefaultsCommand { get; }

    public AsyncRelayCommand StartCompositeCommand { get; }

    public RelayCommand CancelCompositeCommand { get; }

    public AsyncRelayCommand ReapplyGapFillCommand { get; }

    public AsyncRelayCommand ExportCompositeCommand { get; }

    public AppSettings InitialSettings => _settings;

    public string WindowTitle => $"{AppInfoService.ProductName} v{AppInfoService.Version}";

    public string VersionDisplay => $"v{AppInfoService.Version}";

    public ScenePresetType SelectedPreset
    {
        get => _settings.SelectedPreset;
        set
        {
            if (_settings.SelectedPreset == value)
            {
                return;
            }

            _settings.SelectedPreset = value;
            NotifyPresetSelectionChanged();
            ApplyPresetDefaults(value, isReset: false);
        }
    }

    public bool IsStarTrailPreset
    {
        get => SelectedPreset == ScenePresetType.StarTrail;
        set
        {
            if (value)
            {
                SelectedPreset = ScenePresetType.StarTrail;
            }
        }
    }

    public bool IsFireworksPreset
    {
        get => SelectedPreset == ScenePresetType.Fireworks;
        set
        {
            if (value)
            {
                SelectedPreset = ScenePresetType.Fireworks;
            }
        }
    }

    public bool IsLightTrailPreset
    {
        get => SelectedPreset == ScenePresetType.LightTrail;
        set
        {
            if (value)
            {
                SelectedPreset = ScenePresetType.LightTrail;
            }
        }
    }

    public bool IsLongExposurePreset
    {
        get => SelectedPreset == ScenePresetType.LongExposure;
        set
        {
            if (value)
            {
                SelectedPreset = ScenePresetType.LongExposure;
            }
        }
    }

    public ScenePresetDefinition ActivePresetDefinition => ScenePresetCatalog.GetDefault(SelectedPreset);

    public CompositeMode SelectedMode
    {
        get => _settings.SelectedMode;
        set
        {
            if (_settings.SelectedMode == value)
            {
                return;
            }

            _settings.SelectedMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedModeDescription));
            OnPropertyChanged(nameof(IsLightenModeSelected));
            OnPropertyChanged(nameof(ShowCometParameters));
            OnPropertyChanged(nameof(ShowGapFillParameters));
            RaiseCommandsCanExecuteChanged();
        }
    }

    public bool IsLightenModeSelected => SelectedMode == CompositeMode.Lighten;

    public double LightenThreshold
    {
        get => _settings.LightenThreshold;
        set
        {
            var clamped = Math.Round(Math.Clamp(value, 0.0, 0.60), 2);
            if (Math.Abs(_settings.LightenThreshold - clamped) < 1e-6)
            {
                return;
            }

            _settings.LightenThreshold = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LightenThresholdText));
        }
    }

    public string LightenThresholdText =>
        LightenThreshold <= 0.0
            ? "無効 (0.00)"
            : $"{LightenThreshold:F2}";

    public bool EnableCometMode
    {
        get => _settings.EnableCometMode;
        set
        {
            if (_settings.EnableCometMode == value)
            {
                return;
            }

            _settings.EnableCometMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowCometParameters));
        }
    }

    public bool ShowCometParameters => IsLightenModeSelected && EnableCometMode;

    public CometFadeDirection SelectedCometDirection
    {
        get => _settings.CometDirection;
        set
        {
            if (_settings.CometDirection == value)
            {
                return;
            }

            _settings.CometDirection = value;
            OnPropertyChanged();
        }
    }

    public int CometFadeStrengthPercent
    {
        get => (int)Math.Round(_settings.CometFadeStrength * 100.0);
        set
        {
            var clamped = Math.Clamp(value, 10, 100);
            var normalized = clamped / 100.0;
            if (Math.Abs(_settings.CometFadeStrength - normalized) < 1e-6)
            {
                return;
            }

            _settings.CometFadeStrength = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CometFadeStrengthText));
        }
    }

    public string CometFadeStrengthText => $"{CometFadeStrengthPercent}%";

    public double CometFadeCurve
    {
        get => _settings.CometFadeCurve;
        set
        {
            var clamped = Math.Round(Math.Clamp(value, CometOptions.MinCurve, CometOptions.MaxCurve), 2);
            if (Math.Abs(_settings.CometFadeCurve - clamped) < 1e-6)
            {
                return;
            }

            _settings.CometFadeCurve = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CometFadeCurveText));
        }
    }

    public string CometFadeCurveText => $"{CometFadeCurve:F2}";

    public bool EnableGapFilling
    {
        get => _settings.EnableGapFilling;
        set
        {
            if (_settings.EnableGapFilling == value)
            {
                return;
            }

            _settings.EnableGapFilling = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowGapFillParameters));
        }
    }

    public bool ShowGapFillParameters => IsLightenModeSelected && EnableGapFilling;

    public int GapFillMaxSize
    {
        get => _settings.GapFillMaxSize;
        set
        {
            var clamped = Math.Clamp(value, GapFillOptions.MinGapSize, GapFillOptions.MaxGapSizeLimit);
            if (_settings.GapFillMaxSize == clamped)
            {
                return;
            }

            _settings.GapFillMaxSize = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(GapFillMaxSizeText));
        }
    }

    public string GapFillMaxSizeText => $"{GapFillMaxSize} px";

    public double GapFillThreshold
    {
        get => _settings.GapFillThreshold;
        set
        {
            var clamped = Math.Round(Math.Clamp(value, GapFillOptions.MinThreshold, 0.40), 2);
            if (Math.Abs(_settings.GapFillThreshold - clamped) < 1e-6)
            {
                return;
            }

            _settings.GapFillThreshold = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(GapFillThresholdText));
        }
    }

    public string GapFillThresholdText => $"{GapFillThreshold:F2}";

    public int GapFillStrengthPercent
    {
        get => (int)Math.Round(_settings.GapFillStrength * 100.0);
        set
        {
            var clamped = Math.Clamp(value, 10, 100);
            var normalized = clamped / 100.0;
            if (Math.Abs(_settings.GapFillStrength - normalized) < 1e-6)
            {
                return;
            }

            _settings.GapFillStrength = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(GapFillStrengthText));
        }
    }

    public string GapFillStrengthText => $"{GapFillStrengthPercent}%";

    public string SelectedModeDescription => SelectedMode switch
    {
        CompositeMode.Lighten => "各ピクセルの最大値を採用し、星の軌跡・花火・光跡を繋ぎます。",
        CompositeMode.Darken => "各ピクセルの最小値を採用し、明るい動体や不要な光を抑えます。",
        CompositeMode.Average => "全コマの平均値を算出し、ランダムノイズ低減や長時間露光風に仕上げます。",
        CompositeMode.Screen => "淡い光や星雲・街明かりを柔らかく重ねて強調します。",
        _ => string.Empty
    };

    public FrameSortOrder SelectedSortOrder
    {
        get => _settings.SortOrder;
        set
        {
            if (_settings.SortOrder == value)
            {
                return;
            }

            _settings.SortOrder = value;
            OnPropertyChanged();
            SortFramesInPlace();
            RefreshFrameMetadataFlags();
        }
    }

    public bool AutoOrient
    {
        get => _settings.AutoOrient;
        set
        {
            if (_settings.AutoOrient == value)
            {
                return;
            }

            _settings.AutoOrient = value;
            OnPropertyChanged();
            if (SelectedFrame is not null)
            {
                _ = LoadSingleFramePreviewAsync(SelectedFrame);
            }
        }
    }

    public bool SkipMismatchedResolution
    {
        get => _settings.SkipMismatchedResolution;
        set
        {
            if (_settings.SkipMismatchedResolution == value)
            {
                return;
            }

            _settings.SkipMismatchedResolution = value;
            OnPropertyChanged();
        }
    }

    public ExportFormat SelectedExportFormat
    {
        get => _settings.ExportFormat;
        set
        {
            if (_settings.ExportFormat == value)
            {
                return;
            }

            _settings.ExportFormat = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsJpegFormatSelected));
        }
    }

    public bool IsJpegFormatSelected => SelectedExportFormat == ExportFormat.Jpeg;

    public int JpegQuality
    {
        get => _settings.JpegQuality;
        set
        {
            var clamped = Math.Clamp(value, 1, 100);
            if (_settings.JpegQuality == clamped)
            {
                return;
            }

            _settings.JpegQuality = clamped;
            OnPropertyChanged();
        }
    }

    public bool PreserveExif
    {
        get => _settings.PreserveExif;
        set
        {
            if (_settings.PreserveExif == value)
            {
                return;
            }

            _settings.PreserveExif = value;
            OnPropertyChanged();
        }
    }

    public FrameItemViewModel? SelectedFrame
    {
        get => _selectedFrame;
        set
        {
            if (!SetProperty(ref _selectedFrame, value))
            {
                return;
            }

            OnPropertyChanged(nameof(HasSelectedFrame));
            OnPropertyChanged(nameof(CanToggleSelectedInSingleMode));
            OnPropertyChanged(nameof(CurrentPreviewInfo));
            RaiseCommandsCanExecuteChanged();

            if (value is not null)
            {
                PreviewMode = PreviewDisplayMode.SingleFrame;
                _ = LoadSingleFramePreviewAsync(value);
            }
            else
            {
                SinglePreviewBitmap = null;
            }
        }
    }

    public bool HasSelectedFrame => SelectedFrame is not null;

    public PreviewDisplayMode PreviewMode
    {
        get => _previewMode;
        set
        {
            if (!SetProperty(ref _previewMode, value))
            {
                return;
            }

            OnPropertyChanged(nameof(IsSingleFrameMode));
            OnPropertyChanged(nameof(IsCompositeMode));
            OnPropertyChanged(nameof(IsBeforeAfterMode));
            OnPropertyChanged(nameof(CanToggleSelectedInSingleMode));
            OnPropertyChanged(nameof(CanCompareBeforeGapFill));
            OnPropertyChanged(nameof(EmptyHintText));
            OnPropertyChanged(nameof(CurrentPreviewInfo));
        }
    }

    public bool IsSingleFrameMode
    {
        get => PreviewMode == PreviewDisplayMode.SingleFrame;
        set
        {
            if (value)
            {
                PreviewMode = PreviewDisplayMode.SingleFrame;
            }
        }
    }

    public bool IsCompositeMode
    {
        get => PreviewMode == PreviewDisplayMode.CompositeResult;
        set
        {
            if (value)
            {
                PreviewMode = PreviewDisplayMode.CompositeResult;
            }
        }
    }

    public bool IsBeforeAfterMode
    {
        get => PreviewMode == PreviewDisplayMode.BeforeAfterSplit;
        set
        {
            if (value)
            {
                PreviewMode = PreviewDisplayMode.BeforeAfterSplit;
            }
        }
    }

    public bool CanToggleSelectedInSingleMode => IsSingleFrameMode && HasSelectedFrame;

    public bool HasGapFilledResult => _gapFilledCompositeResult is not null;

    public bool CanCompareBeforeGapFill => IsBeforeAfterMode && HasGapFilledResult;

    public bool CompareBeforeGapFill
    {
        get => _compareBeforeGapFill;
        set
        {
            if (!SetProperty(ref _compareBeforeGapFill, value))
            {
                return;
            }

            UpdateReferenceBitmapForComparison();
            OnPropertyChanged(nameof(CurrentPreviewInfo));
        }
    }

    public string BeforeLabelText =>
        CompareBeforeGapFill && HasGapFilledResult
            ? "Before（隙間補正前）"
            : "Before（基準コマ）";

    public BitmapSource? SinglePreviewBitmap
    {
        get => _singlePreviewBitmap;
        private set => SetProperty(ref _singlePreviewBitmap, value);
    }

    public BitmapSource? CompositeBitmap
    {
        get => _compositeBitmap;
        private set => SetProperty(ref _compositeBitmap, value);
    }

    public BitmapSource? ReferenceBitmap
    {
        get => _referenceBitmap;
        private set => SetProperty(ref _referenceBitmap, value);
    }

    public double SplitRatio
    {
        get => _splitRatio;
        set => SetProperty(ref _splitRatio, Math.Clamp(value, 0.02, 0.98));
    }

    public string EmptyHintText => PreviewMode switch
    {
        PreviewDisplayMode.CompositeResult => "合成結果がまだありません。\n画像を追加し、右ペインの「合成を開始」を押してください。",
        PreviewDisplayMode.BeforeAfterSplit => "Before / After 比較を行うには、まず右ペインの「合成を開始」を実行してください。",
        _ => "左ペインまたはこの画面へ画像・フォルダをドラッグ＆ドロップしてください\n（一覧のコマを選択すると単体拡大プレビューを表示します）"
    };

    public string CurrentPreviewInfo => PreviewMode switch
    {
        PreviewDisplayMode.SingleFrame when SelectedFrame is not null =>
            $"単体確認: {SelectedFrame.FileName} ({SelectedFrame.DimensionsText})",
        PreviewDisplayMode.CompositeResult when ActiveCompositeResult is not null =>
            BuildCompositePreviewInfo(ActiveCompositeResult),
        PreviewDisplayMode.BeforeAfterSplit when ActiveCompositeResult is not null =>
            HasGapFilledResult && CompareBeforeGapFill
                ? $"Before / After 比較: 隙間補正前 vs 補正後（{ActiveCompositeResult.MergedFrameCount} 枚）"
                : $"Before / After 比較: 基準コマ vs 合成結果（{ActiveCompositeResult.MergedFrameCount} 枚）",
        _ => string.Empty
    };

    public bool IsLoadingFiles
    {
        get => _isLoadingFiles;
        private set
        {
            if (SetProperty(ref _isLoadingFiles, value))
            {
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(IsNotBusy));
                RaiseCommandsCanExecuteChanged();
            }
        }
    }

    public bool IsCompositing
    {
        get => _isCompositing;
        private set
        {
            if (SetProperty(ref _isCompositing, value))
            {
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(IsNotBusy));
                RaiseCommandsCanExecuteChanged();
            }
        }
    }

    public bool IsExporting
    {
        get => _isExporting;
        private set
        {
            if (SetProperty(ref _isExporting, value))
            {
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(IsNotBusy));
                RaiseCommandsCanExecuteChanged();
            }
        }
    }

    public bool IsBusy => IsLoadingFiles || IsCompositing || IsExporting;

    public bool IsNotBusy => !IsBusy;

    private CompositeResult? ActiveCompositeResult => _gapFilledCompositeResult ?? _rawCompositeResult;

    public bool HasCompositeResult => ActiveCompositeResult is not null;

    public int EnabledFrameCount => Frames.Count(static f => f.IsEnabled);

    public string FrameSummaryText =>
        Frames.Count == 0
            ? "画像未読み込み"
            : $"有効 {EnabledFrameCount} / 全 {Frames.Count} 枚";

    public double ProgressValue
    {
        get => _progressValue;
        private set => SetProperty(ref _progressValue, value);
    }

    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public async Task AddPathsAsync(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (IsBusy)
        {
            return;
        }

        var pathList = paths.Where(static p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (pathList.Count == 0)
        {
            return;
        }

        IsLoadingFiles = true;
        StatusMessage = "画像を読み込んでいます...";

        try
        {
            var sortOrder = SelectedSortOrder;
            var autoOrient = AutoOrient;
            var loaded = await Task.Run(() =>
                ImageFrameLoader.LoadFromPaths(pathList, sortOrder, autoOrient));

            if (loaded.Count == 0)
            {
                StatusMessage = "対応形式（JPEG / PNG / TIFF）の画像が見つかりませんでした。";
                return;
            }

            var existingPaths = new HashSet<string>(
                Frames.Select(static f => f.FilePath),
                StringComparer.OrdinalIgnoreCase);

            var addedCount = 0;
            foreach (var frame in loaded)
            {
                if (existingPaths.Add(frame.FilePath))
                {
                    Frames.Add(new FrameItemViewModel(frame, Frames.Count + 1, OnFrameEnabledChanged));
                    addedCount++;
                }
            }

            UpdateInputDirectorySetting(pathList[0]);

            if (addedCount == 0)
            {
                StatusMessage = "選択された画像はすべてすでに一覧へ追加されています。";
                return;
            }

            SortFramesInPlace();
            RefreshFrameMetadataFlags();
            OnPropertyChanged(nameof(EnabledFrameCount));
            OnPropertyChanged(nameof(FrameSummaryText));
            RaiseCommandsCanExecuteChanged();

            SelectedFrame ??= Frames.FirstOrDefault();
            _ = LoadThumbnailsAsync();

            StatusMessage = $"{addedCount} 枚を追加しました（有効 {EnabledFrameCount} / 全 {Frames.Count} 枚）";
        }
        catch (Exception ex)
        {
            StatusMessage = $"読み込みエラー: {ex.Message}";
        }
        finally
        {
            IsLoadingFiles = false;
        }
    }

    public void SaveSettings(double windowWidth, double windowHeight, bool isMaximized)
    {
        _settings.WindowWidth = windowWidth;
        _settings.WindowHeight = windowHeight;
        _settings.IsMaximized = isMaximized;
        _settingsService.Save(_settings);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _compositeCts?.Cancel();
        _compositeCts?.Dispose();
        _singlePreviewCts?.Cancel();
        _singlePreviewCts?.Dispose();
        _thumbnailCts?.Cancel();
        _thumbnailCts?.Dispose();
        ReplaceCompositeResults(null, null);
        _thumbnailService.Dispose();
        _disposed = true;
    }

    private async Task AddFilesAsync()
    {
        var files = _dialogService.PickImageFiles(_settings.LastInputDirectory);
        if (files.Count > 0)
        {
            await AddPathsAsync(files);
        }
    }

    private async Task AddFolderAsync()
    {
        var folder = _dialogService.PickFolder(_settings.LastInputDirectory);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            await AddPathsAsync([folder]);
        }
    }

    private void ClearFrames()
    {
        _thumbnailCts?.Cancel();
        _singlePreviewCts?.Cancel();

        Frames.Clear();
        _thumbnailService.Clear();
        SelectedFrame = null;
        SinglePreviewBitmap = null;

        ReplaceCompositeResults(null, null);
        _lastCompositeUsedComet = false;
        _rawCompositeBitmap = null;
        _referenceFrameBitmap = null;
        CompositeBitmap = null;
        ReferenceBitmap = null;

        ProgressValue = 0;
        ProgressText = "待機中";
        OnPropertyChanged(nameof(EnabledFrameCount));
        OnPropertyChanged(nameof(FrameSummaryText));
        OnPropertyChanged(nameof(CurrentPreviewInfo));
        RaiseCommandsCanExecuteChanged();
        StatusMessage = "画像一覧をクリアしました。";
    }

    private void RemoveSelectedFrame()
    {
        if (SelectedFrame is null)
        {
            return;
        }

        var idx = Frames.IndexOf(SelectedFrame);
        var removed = SelectedFrame;
        _thumbnailService.Remove(removed.FilePath);
        Frames.Remove(removed);

        RefreshFrameMetadataFlags();
        OnPropertyChanged(nameof(EnabledFrameCount));
        OnPropertyChanged(nameof(FrameSummaryText));

        SelectedFrame = Frames.Count == 0
            ? null
            : Frames[Math.Clamp(idx, 0, Frames.Count - 1)];

        RaiseCommandsCanExecuteChanged();
        StatusMessage = $"{removed.FileName} を一覧から削除しました。";
    }

    private void SetAllFramesEnabled(bool enabled)
    {
        foreach (var frame in Frames)
        {
            frame.SetEnabledSilently(enabled);
        }

        OnFrameEnabledChanged();
    }

    private void OnFrameEnabledChanged()
    {
        RefreshFrameMetadataFlags();
        OnPropertyChanged(nameof(EnabledFrameCount));
        OnPropertyChanged(nameof(FrameSummaryText));
        RaiseCommandsCanExecuteChanged();
    }

    private async Task StartCompositeAsync()
    {
        var frameModels = Frames.Select(static f => f.Model).ToList();
        var totalEnabled = frameModels.Count(static f => f.IsEnabled);
        if (totalEnabled == 0)
        {
            StatusMessage = "合成対象として有効なコマがありません。";
            return;
        }

        _compositeCts?.Dispose();
        _compositeCts = new CancellationTokenSource();
        var token = _compositeCts.Token;

        IsCompositing = true;
        ProgressValue = 0;
        ProgressText = $"合成準備中... (0 / {totalEnabled})";
        StatusMessage = $"合成を実行中です（{totalEnabled} 枚）...";
        PreviewMode = PreviewDisplayMode.CompositeResult;

        var stopwatch = Stopwatch.StartNew();

        var usedComet = SelectedMode == CompositeMode.Lighten && EnableCometMode;

        var options = new CompositeOptions
        {
            Mode = SelectedMode,
            Preset = SelectedPreset,
            LightenThreshold = (float)LightenThreshold,
            Comet = BuildCometOptions(),
            AutoOrient = AutoOrient,
            SkipMismatchedResolution = SkipMismatchedResolution,
            PreviewCallback = snapshot =>
            {
                var liveBitmap = WpfBitmapHelper.CreateFrozenBitmap(
                    snapshot.Width,
                    snapshot.Height,
                    snapshot.Bgra32Pixels);

                Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    if (IsCompositing)
                    {
                        CompositeBitmap = liveBitmap;
                    }
                });
            }
        };

        var progress = new Progress<CompositeProgress>(p =>
        {
            ProgressValue = p.Percentage;
            ProgressText = $"{p.ProcessedCount} / {p.TotalCount} 枚 ({p.Percentage:F0}%) - {p.CurrentFileName}";
        });

        try
        {
            var rawResult = (CompositeResult)await _compositor.ComposeAsync(frameModels, options, progress, token);

            ProgressText = "プレビュー画像を生成中...";
            var rawBitmap = await Task.Run(
                () => WpfBitmapHelper.CreateFrozenBitmap(rawResult.Width, rawResult.Height, rawResult.ToBgra32Bytes()),
                token);

            CompositeResult? gapFilledResult = null;
            BitmapSource finalDisplayBitmap = rawBitmap;
            var filledPixels = 0;

            if (SelectedMode == CompositeMode.Lighten && EnableGapFilling)
            {
                ProgressText = "インターバル隙間補正を適用中...";
                var gapOutput = await _gapFiller.ApplyAsync(rawResult, BuildGapFillOptions(), token);
                gapFilledResult = gapOutput.Result;
                filledPixels = gapOutput.FilledPixelCount;
                finalDisplayBitmap = await Task.Run(
                    () => WpfBitmapHelper.CreateFrozenBitmap(
                        gapFilledResult.Width,
                        gapFilledResult.Height,
                        gapFilledResult.ToBgra32Bytes()),
                    token);
            }

            BitmapSource? refBitmap = null;
            if (!string.IsNullOrWhiteSpace(rawResult.ReferenceFramePath) &&
                File.Exists(rawResult.ReferenceFramePath))
            {
                var refBuffer = await ImagePreviewLoader.LoadBgraAsync(
                    rawResult.ReferenceFramePath,
                    AutoOrient,
                    maxDimension: 0,
                    token);
                refBitmap = WpfBitmapHelper.CreateFrozenBitmap(refBuffer.Width, refBuffer.Height, refBuffer.Pixels);
            }

            ReplaceCompositeResults(rawResult, gapFilledResult);
            _lastCompositeUsedComet = usedComet;
            _rawCompositeBitmap = rawBitmap;
            _referenceFrameBitmap = refBitmap;
            CompositeBitmap = finalDisplayBitmap;
            UpdateReferenceBitmapForComparison();

            stopwatch.Stop();
            ProgressValue = 100;
            var cometProgressSuffix = usedComet ? "＋彗星フェード" : string.Empty;
            ProgressText = gapFilledResult is not null
                ? $"完了: {rawResult.MergedFrameCount} 枚合成{cometProgressSuffix}＋隙間補正 {filledPixels:N0} px ({stopwatch.Elapsed.TotalSeconds:F1} 秒)"
                : $"完了: {rawResult.MergedFrameCount} 枚合成{cometProgressSuffix} ({stopwatch.Elapsed.TotalSeconds:F1} 秒)";
            OnPropertyChanged(nameof(CurrentPreviewInfo));

            var skipInfo = rawResult.SkippedFiles.Count > 0
                ? $" / 解像度不一致スキップ {rawResult.SkippedFiles.Count} 枚"
                : string.Empty;
            var cometInfo = usedComet ? " / 彗星モード" : string.Empty;
            var gapInfo = gapFilledResult is not null
                ? $" / 隙間補正 {filledPixels:N0} px"
                : string.Empty;

            StatusMessage = $"合成完了（{rawResult.MergedFrameCount} 枚{cometInfo}{skipInfo}{gapInfo} / {stopwatch.Elapsed.TotalSeconds:F1} 秒）";
        }
        catch (OperationCanceledException)
        {
            ProgressValue = 0;
            ProgressText = "キャンセルされました";
            StatusMessage = "合成処理をキャンセルしました。";
        }
        catch (Exception ex)
        {
            ProgressValue = 0;
            ProgressText = "エラーが発生しました";
            StatusMessage = $"合成エラー: {ex.Message}";
            MessageBox.Show(ex.Message, "合成エラー", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsCompositing = false;
            _compositeCts?.Dispose();
            _compositeCts = null;
        }
    }

    private void CancelComposite()
    {
        _compositeCts?.Cancel();
        ProgressText = "キャンセル要求を送信中...";
    }

    private async Task ReapplyGapFillAsync()
    {
        if (_rawCompositeResult is null || !IsLightenModeSelected)
        {
            return;
        }

        if (!EnableGapFilling)
        {
            ReplaceGapFilledResult(null);
            CompositeBitmap = _rawCompositeBitmap;
            UpdateReferenceBitmapForComparison();
            OnPropertyChanged(nameof(CurrentPreviewInfo));
            StatusMessage = "隙間補正を解除しました（元の比較明合成を表示中）。";
            return;
        }

        IsCompositing = true;
        ProgressValue = 50;
        ProgressText = "インターバル隙間補正を再適用中...";
        StatusMessage = "インターバル隙間補正を再計算しています...";

        var sw = Stopwatch.StartNew();
        try
        {
            var gapOutput = await _gapFiller.ApplyAsync(_rawCompositeResult, BuildGapFillOptions());
            var filledBitmap = await Task.Run(() =>
                WpfBitmapHelper.CreateFrozenBitmap(
                    gapOutput.Result.Width,
                    gapOutput.Result.Height,
                    gapOutput.Result.ToBgra32Bytes()));

            ReplaceGapFilledResult(gapOutput.Result);
            CompositeBitmap = filledBitmap;
            UpdateReferenceBitmapForComparison();

            if (PreviewMode == PreviewDisplayMode.SingleFrame)
            {
                PreviewMode = PreviewDisplayMode.CompositeResult;
            }

            sw.Stop();
            ProgressValue = 100;
            ProgressText = $"隙間補正完了: {gapOutput.FilledPixelCount:N0} px ({sw.Elapsed.TotalSeconds:F1} 秒)";
            OnPropertyChanged(nameof(CurrentPreviewInfo));
            StatusMessage = $"隙間補正を再適用しました（補間 {gapOutput.FilledPixelCount:N0} px / {sw.Elapsed.TotalSeconds:F1} 秒）";
        }
        catch (Exception ex)
        {
            ProgressValue = 0;
            ProgressText = "隙間補正エラー";
            StatusMessage = $"隙間補正エラー: {ex.Message}";
            MessageBox.Show(ex.Message, "隙間補正エラー", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsCompositing = false;
        }
    }

    private async Task ExportCompositeAsync()
    {
        var exportTarget = ActiveCompositeResult;
        if (exportTarget is null)
        {
            return;
        }

        var defaultName = $"BrightMerge_{DateTime.Now:yyyyMMdd_HHmmss}";
        var outputPath = _dialogService.PickExportSavePath(
            SelectedExportFormat,
            defaultName,
            _settings.LastExportDirectory ?? _settings.LastInputDirectory);

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return;
        }

        IsExporting = true;
        StatusMessage = $"保存しています: {Path.GetFileName(outputPath)}...";

        try
        {
            var exportOptions = new ExportOptions
            {
                Format = SelectedExportFormat,
                JpegQuality = JpegQuality,
                PreserveExif = PreserveExif,
                ReferenceExifSourcePath = exportTarget.ReferenceFramePath
            };

            await _exporter.ExportAsync(exportTarget, outputPath, exportOptions);

            _settings.LastExportDirectory = Path.GetDirectoryName(outputPath);
            _settingsService.Save(_settings);

            StatusMessage = $"保存が完了しました: {outputPath}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"保存エラー: {ex.Message}";
            MessageBox.Show(ex.Message, "保存エラー", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsExporting = false;
        }
    }

    private async Task LoadSingleFramePreviewAsync(FrameItemViewModel frame)
    {
        _singlePreviewCts?.Cancel();
        _singlePreviewCts?.Dispose();
        _singlePreviewCts = new CancellationTokenSource();
        var token = _singlePreviewCts.Token;

        try
        {
            var buffer = await ImagePreviewLoader.LoadBgraAsync(
                frame.FilePath,
                AutoOrient,
                maxDimension: 0,
                token);

            if (token.IsCancellationRequested || !ReferenceEquals(SelectedFrame, frame))
            {
                return;
            }

            SinglePreviewBitmap = WpfBitmapHelper.CreateFrozenBitmap(buffer.Width, buffer.Height, buffer.Pixels);
        }
        catch (OperationCanceledException)
        {
            // 新しい選択に置き換わった場合は無視
        }
        catch (Exception ex)
        {
            StatusMessage = $"プレビュー読み込みエラー ({frame.FileName}): {ex.Message}";
        }
    }

    private async Task LoadThumbnailsAsync()
    {
        _thumbnailCts?.Cancel();
        _thumbnailCts?.Dispose();
        _thumbnailCts = new CancellationTokenSource();
        var token = _thumbnailCts.Token;

        var targets = Frames.Where(static f => f.Thumbnail is null).ToList();
        var tasks = targets.Select(async item =>
        {
            try
            {
                var thumb = await _thumbnailService.GetThumbnailAsync(item.FilePath, AutoOrient, token);
                if (!token.IsCancellationRequested && thumb is not null)
                {
                    item.Thumbnail = thumb;
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
                // サムネイル生成に失敗してもメイン処理は継続
            }
        });

        await Task.WhenAll(tasks);
    }

    private void SortFramesInPlace()
    {
        if (Frames.Count <= 1)
        {
            return;
        }

        var selected = SelectedFrame;
        var sorted = SelectedSortOrder switch
        {
            FrameSortOrder.CapturedAtAscending => Frames
                .OrderBy(static f => f.CapturedAt ?? DateTime.MaxValue)
                .ThenBy(static f => f.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            _ => Frames
                .OrderBy(static f => f.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList()
        };

        Frames.Clear();
        foreach (var item in sorted)
        {
            Frames.Add(item);
        }

        if (selected is not null && Frames.Contains(selected))
        {
            _selectedFrame = selected;
            OnPropertyChanged(nameof(SelectedFrame));
        }
    }

    private void RefreshFrameMetadataFlags()
    {
        FrameItemViewModel? reference = null;

        for (var i = 0; i < Frames.Count; i++)
        {
            var item = Frames[i];
            item.Index = i + 1;

            if (item.IsEnabled && reference is null)
            {
                reference = item;
                item.IsReferenceFrame = true;
                item.IsResolutionMismatch = false;
            }
            else
            {
                item.IsReferenceFrame = false;
                item.IsResolutionMismatch = reference is not null &&
                                            item.Width > 0 &&
                                            item.Height > 0 &&
                                            (item.Width != reference.Width || item.Height != reference.Height);
            }
        }
    }

    private string BuildCompositePreviewInfo(CompositeResult result)
    {
        var label = (_lastCompositeUsedComet, HasGapFilledResult) switch
        {
            (true, true) => "合成結果（彗星・隙間補正済）",
            (true, false) => "合成結果（彗星モード）",
            (false, true) => "合成結果（隙間補正済）",
            _ => "合成結果"
        };

        return $"{label}: {result.Width} × {result.Height} / {result.MergedFrameCount} 枚合成";
    }

    private CometOptions BuildCometOptions() => new()
    {
        Enabled = EnableCometMode,
        Direction = SelectedCometDirection,
        FadeStrength = CometFadeStrengthPercent / 100.0f,
        FadeCurve = (float)CometFadeCurve
    };

    private GapFillOptions BuildGapFillOptions() => new()
    {
        Enabled = EnableGapFilling,
        MaxGapSize = GapFillMaxSize,
        Threshold = (float)GapFillThreshold,
        Strength = GapFillStrengthPercent / 100.0f
    };

    private void UpdateReferenceBitmapForComparison()
    {
        ReferenceBitmap = CompareBeforeGapFill && _gapFilledCompositeResult is not null && _rawCompositeBitmap is not null
            ? _rawCompositeBitmap
            : _referenceFrameBitmap;
        OnPropertyChanged(nameof(BeforeLabelText));
    }

    private void ReplaceCompositeResults(CompositeResult? nextRaw, CompositeResult? nextGapFilled)
    {
        var prevGap = _gapFilledCompositeResult;
        var prevRaw = _rawCompositeResult;

        _gapFilledCompositeResult = nextGapFilled;
        _rawCompositeResult = nextRaw;

        if (!ReferenceEquals(prevGap, nextGapFilled))
        {
            prevGap?.Dispose();
        }

        if (!ReferenceEquals(prevRaw, nextRaw))
        {
            prevRaw?.Dispose();
        }

        OnPropertyChanged(nameof(HasCompositeResult));
        OnPropertyChanged(nameof(HasGapFilledResult));
        OnPropertyChanged(nameof(CanCompareBeforeGapFill));
        OnPropertyChanged(nameof(BeforeLabelText));
        RaiseCommandsCanExecuteChanged();
    }

    private void ReplaceGapFilledResult(CompositeResult? nextGapFilled)
    {
        var prevGap = _gapFilledCompositeResult;
        _gapFilledCompositeResult = nextGapFilled;
        if (!ReferenceEquals(prevGap, nextGapFilled))
        {
            prevGap?.Dispose();
        }

        OnPropertyChanged(nameof(HasCompositeResult));
        OnPropertyChanged(nameof(HasGapFilledResult));
        OnPropertyChanged(nameof(CanCompareBeforeGapFill));
        OnPropertyChanged(nameof(BeforeLabelText));
        RaiseCommandsCanExecuteChanged();
    }

    private void UpdateInputDirectorySetting(string firstDroppedPath)
    {
        _settings.LastInputDirectory = Directory.Exists(firstDroppedPath)
            ? firstDroppedPath
            : Path.GetDirectoryName(firstDroppedPath);
    }

    private void ResetPresetDefaults()
    {
        ApplyPresetDefaults(SelectedPreset, isReset: true);
    }

    private void ApplyPresetDefaults(ScenePresetType presetType, bool isReset)
    {
        var preset = ScenePresetCatalog.GetDefault(presetType);
        SelectedMode = preset.DefaultMode;
        LightenThreshold = preset.DefaultLightenThreshold;
        EnableCometMode = false;
        SelectedCometDirection = CometFadeDirection.TailToHead;
        CometFadeStrengthPercent = (int)Math.Round(CometOptions.DefaultStrength * 100.0f);
        CometFadeCurve = CometOptions.DefaultCurve;
        EnableGapFilling = preset.DefaultEnableGapFilling;
        GapFillMaxSize = preset.DefaultGapFillMaxSize;
        GapFillThreshold = preset.DefaultGapFillThreshold;
        GapFillStrengthPercent = (int)Math.Round(preset.DefaultGapFillStrength * 100.0f);

        StatusMessage = isReset
            ? $"「{preset.DisplayName}」プリセットの推奨設定へ戻しました。"
            : $"用途プリセットを「{preset.DisplayName}」へ切り替えました。";
    }

    private void NotifyPresetSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedPreset));
        OnPropertyChanged(nameof(IsStarTrailPreset));
        OnPropertyChanged(nameof(IsFireworksPreset));
        OnPropertyChanged(nameof(IsLightTrailPreset));
        OnPropertyChanged(nameof(IsLongExposurePreset));
        OnPropertyChanged(nameof(ActivePresetDefinition));
    }

    private void RaiseCommandsCanExecuteChanged()
    {
        AddFilesCommand.RaiseCanExecuteChanged();
        AddFolderCommand.RaiseCanExecuteChanged();
        ClearFramesCommand.RaiseCanExecuteChanged();
        EnableAllCommand.RaiseCanExecuteChanged();
        DisableAllCommand.RaiseCanExecuteChanged();
        RemoveSelectedFrameCommand.RaiseCanExecuteChanged();
        ResetPresetDefaultsCommand.RaiseCanExecuteChanged();
        StartCompositeCommand.RaiseCanExecuteChanged();
        CancelCompositeCommand.RaiseCanExecuteChanged();
        ReapplyGapFillCommand.RaiseCanExecuteChanged();
        ExportCompositeCommand.RaiseCanExecuteChanged();
    }
}
