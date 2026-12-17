using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BrightMerge.App.Views;

/// <summary>
/// 拡大・縮小、ドラッグ移動、および Before / After スライダー比較を提供するプレビューコントロールです。
/// </summary>
public partial class ZoomPanCompareView : UserControl
{
    private const double MinZoom = 0.03;
    private const double MaxZoom = 16.0;
    private const double SplitHitTolerancePx = 14.0;

    public static readonly DependencyProperty DisplayModeProperty = DependencyProperty.Register(
        nameof(DisplayMode),
        typeof(PreviewDisplayMode),
        typeof(ZoomPanCompareView),
        new PropertyMetadata(PreviewDisplayMode.SingleFrame, OnVisualInputsChanged));

    public static readonly DependencyProperty SingleBitmapProperty = DependencyProperty.Register(
        nameof(SingleBitmap),
        typeof(BitmapSource),
        typeof(ZoomPanCompareView),
        new PropertyMetadata(null, OnVisualInputsChanged));

    public static readonly DependencyProperty CompositeBitmapProperty = DependencyProperty.Register(
        nameof(CompositeBitmap),
        typeof(BitmapSource),
        typeof(ZoomPanCompareView),
        new PropertyMetadata(null, OnVisualInputsChanged));

    public static readonly DependencyProperty ReferenceBitmapProperty = DependencyProperty.Register(
        nameof(ReferenceBitmap),
        typeof(BitmapSource),
        typeof(ZoomPanCompareView),
        new PropertyMetadata(null, OnVisualInputsChanged));

    public static readonly DependencyProperty SplitRatioProperty = DependencyProperty.Register(
        nameof(SplitRatio),
        typeof(double),
        typeof(ZoomPanCompareView),
        new FrameworkPropertyMetadata(
            0.5,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnSplitRatioChanged,
            CoerceSplitRatio));

    public static readonly DependencyProperty EmptyHintTextProperty = DependencyProperty.Register(
        nameof(EmptyHintText),
        typeof(string),
        typeof(ZoomPanCompareView),
        new PropertyMetadata("左ペインまたはこの画面へ画像・フォルダをドラッグ＆ドロップしてください", OnVisualInputsChanged));

    public static readonly DependencyProperty BeforeLabelTextProperty = DependencyProperty.Register(
        nameof(BeforeLabelText),
        typeof(string),
        typeof(ZoomPanCompareView),
        new PropertyMetadata("Before（基準コマ）"));

    private readonly MatrixTransform _imageTransform = new();
    private bool _isPanning;
    private bool _isDraggingSplit;
    private Point _lastPointerPos;
    private int _lastFittedPixelWidth;
    private int _lastFittedPixelHeight;

    public ZoomPanCompareView()
    {
        InitializeComponent();
        PrimaryImage.RenderTransform = _imageTransform;
        BeforeImage.RenderTransform = _imageTransform;
    }

    public PreviewDisplayMode DisplayMode
    {
        get => (PreviewDisplayMode)GetValue(DisplayModeProperty);
        set => SetValue(DisplayModeProperty, value);
    }

    public BitmapSource? SingleBitmap
    {
        get => (BitmapSource?)GetValue(SingleBitmapProperty);
        set => SetValue(SingleBitmapProperty, value);
    }

    public BitmapSource? CompositeBitmap
    {
        get => (BitmapSource?)GetValue(CompositeBitmapProperty);
        set => SetValue(CompositeBitmapProperty, value);
    }

    public BitmapSource? ReferenceBitmap
    {
        get => (BitmapSource?)GetValue(ReferenceBitmapProperty);
        set => SetValue(ReferenceBitmapProperty, value);
    }

    public double SplitRatio
    {
        get => (double)GetValue(SplitRatioProperty);
        set => SetValue(SplitRatioProperty, value);
    }

    public string EmptyHintText
    {
        get => (string)GetValue(EmptyHintTextProperty);
        set => SetValue(EmptyHintTextProperty, value);
    }

    public string BeforeLabelText
    {
        get => (string)GetValue(BeforeLabelTextProperty);
        set => SetValue(BeforeLabelTextProperty, value);
    }

    public void FitToViewport()
    {
        var active = PrimaryImage.Source as BitmapSource;
        if (active is null || active.PixelWidth <= 0 || active.PixelHeight <= 0)
        {
            return;
        }

        var vw = ViewportGrid.ActualWidth;
        var vh = ViewportGrid.ActualHeight;
        if (vw <= 1 || vh <= 1)
        {
            return;
        }

        var scale = Math.Min(vw / active.PixelWidth, vh / active.PixelHeight);
        scale = Math.Clamp(scale, MinZoom, MaxZoom);

        var offsetX = (vw - active.PixelWidth * scale) * 0.5;
        var offsetY = (vh - active.PixelHeight * scale) * 0.5;

        ApplyMatrix(new Matrix(scale, 0, 0, scale, offsetX, offsetY));
        _lastFittedPixelWidth = active.PixelWidth;
        _lastFittedPixelHeight = active.PixelHeight;
    }

    public void SetActualSize()
    {
        var active = PrimaryImage.Source as BitmapSource;
        if (active is null || active.PixelWidth <= 0 || active.PixelHeight <= 0)
        {
            return;
        }

        var vw = ViewportGrid.ActualWidth;
        var vh = ViewportGrid.ActualHeight;
        var offsetX = (vw - active.PixelWidth) * 0.5;
        var offsetY = (vh - active.PixelHeight) * 0.5;

        ApplyMatrix(new Matrix(1.0, 0, 0, 1.0, offsetX, offsetY));
    }

    private static object CoerceSplitRatio(DependencyObject d, object baseValue)
    {
        var val = (double)baseValue;
        if (double.IsNaN(val) || double.IsInfinity(val))
        {
            return 0.5;
        }

        return Math.Clamp(val, 0.02, 0.98);
    }

    private static void OnVisualInputsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ZoomPanCompareView view)
        {
            view.RefreshLayers();
        }
    }

    private static void OnSplitRatioChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ZoomPanCompareView view)
        {
            view.UpdateSplitOverlayGeometry();
        }
    }

    private void RefreshLayers()
    {
        BitmapSource? primarySource = DisplayMode switch
        {
            PreviewDisplayMode.SingleFrame => SingleBitmap,
            PreviewDisplayMode.CompositeResult => CompositeBitmap,
            PreviewDisplayMode.BeforeAfterSplit => CompositeBitmap,
            _ => SingleBitmap
        };

        PrimaryImage.Source = primarySource;

        var showSplit = DisplayMode == PreviewDisplayMode.BeforeAfterSplit &&
                        CompositeBitmap is not null &&
                        ReferenceBitmap is not null;

        BeforeImage.Source = showSplit ? ReferenceBitmap : null;
        BeforeClipContainer.Visibility = showSplit ? Visibility.Visible : Visibility.Collapsed;
        SplitOverlayCanvas.Visibility = showSplit ? Visibility.Visible : Visibility.Collapsed;
        SplitSliderPanel.Visibility = showSplit ? Visibility.Visible : Visibility.Collapsed;

        if (primarySource is null)
        {
            EmptyStateText.Text = EmptyHintText;
            EmptyStateOverlay.Visibility = Visibility.Visible;
            _lastFittedPixelWidth = 0;
            _lastFittedPixelHeight = 0;
        }
        else
        {
            EmptyStateOverlay.Visibility = Visibility.Collapsed;
            if (_lastFittedPixelWidth != primarySource.PixelWidth ||
                _lastFittedPixelHeight != primarySource.PixelHeight)
            {
                FitToViewport();
            }
        }

        UpdateSplitOverlayGeometry();
    }

    private void UpdateSplitOverlayGeometry()
    {
        if (SplitOverlayCanvas.Visibility != Visibility.Visible)
        {
            return;
        }

        var vw = ViewportGrid.ActualWidth;
        var vh = ViewportGrid.ActualHeight;
        if (vw <= 1 || vh <= 1)
        {
            return;
        }

        var splitX = vw * SplitRatio;
        BeforeClipContainer.Clip = new RectangleGeometry(new Rect(0, 0, splitX, vh));

        SplitLine.Height = vh;
        Canvas.SetLeft(SplitLine, splitX - 1.0);
        Canvas.SetTop(SplitLine, 0);

        Canvas.SetLeft(SplitHandle, splitX - (SplitHandle.Width * 0.5));
        Canvas.SetTop(SplitHandle, (vh - SplitHandle.Height) * 0.5);

        AfterBadge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(AfterBadge, Math.Max(12, vw - AfterBadge.DesiredSize.Width - 12));
    }

    private void ApplyMatrix(Matrix matrix)
    {
        _imageTransform.Matrix = matrix;

        var scale = matrix.M11;
        var scalingMode = scale >= 2.0 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality;
        RenderOptions.SetBitmapScalingMode(PrimaryImage, scalingMode);
        RenderOptions.SetBitmapScalingMode(BeforeImage, scalingMode);

        ZoomPercentText.Text = $"{Math.Round(scale * 100.0)}%";
    }

    private void ZoomAroundPoint(double factor, Point center)
    {
        if (PrimaryImage.Source is null)
        {
            return;
        }

        var matrix = _imageTransform.Matrix;
        var currentScale = matrix.M11;
        var targetScale = Math.Clamp(currentScale * factor, MinZoom, MaxZoom);
        var actualFactor = targetScale / currentScale;

        if (Math.Abs(actualFactor - 1.0) < 1e-6)
        {
            return;
        }

        matrix.ScaleAt(actualFactor, actualFactor, center.X, center.Y);
        ApplyMatrix(matrix);
    }

    private bool IsNearSplitDivider(double x)
    {
        if (SplitOverlayCanvas.Visibility != Visibility.Visible)
        {
            return false;
        }

        var splitX = ViewportGrid.ActualWidth * SplitRatio;
        return Math.Abs(x - splitX) <= SplitHitTolerancePx;
    }

    private void FitButton_Click(object sender, RoutedEventArgs e) => FitToViewport();

    private void ActualSizeButton_Click(object sender, RoutedEventArgs e) => SetActualSize();

    private void ZoomInButton_Click(object sender, RoutedEventArgs e) =>
        ZoomAroundPoint(1.25, new Point(ViewportGrid.ActualWidth * 0.5, ViewportGrid.ActualHeight * 0.5));

    private void ZoomOutButton_Click(object sender, RoutedEventArgs e) =>
        ZoomAroundPoint(1.0 / 1.25, new Point(ViewportGrid.ActualWidth * 0.5, ViewportGrid.ActualHeight * 0.5));

    private void ViewportGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (PrimaryImage.Source is not null &&
            _lastFittedPixelWidth == 0 &&
            _lastFittedPixelHeight == 0)
        {
            FitToViewport();
        }

        UpdateSplitOverlayGeometry();
    }

    private void ViewportGrid_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        var factor = e.Delta > 0 ? 1.18 : 1.0 / 1.18;
        ZoomAroundPoint(factor, e.GetPosition(ViewportGrid));
        e.Handled = true;
    }

    private void ViewportGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var pos = e.GetPosition(ViewportGrid);

        if (e.ClickCount == 2 && !IsNearSplitDivider(pos.X))
        {
            FitToViewport();
            e.Handled = true;
            return;
        }

        if (IsNearSplitDivider(pos.X))
        {
            _isDraggingSplit = true;
            ViewportGrid.Cursor = Cursors.SizeWE;
            ViewportGrid.CaptureMouse();
            e.Handled = true;
            return;
        }

        if (PrimaryImage.Source is not null)
        {
            _isPanning = true;
            _lastPointerPos = pos;
            ViewportGrid.Cursor = Cursors.Hand;
            ViewportGrid.CaptureMouse();
            e.Handled = true;
        }
    }

    private void ViewportGrid_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is MouseButton.Middle or MouseButton.Right && PrimaryImage.Source is not null)
        {
            _isPanning = true;
            _lastPointerPos = e.GetPosition(ViewportGrid);
            ViewportGrid.Cursor = Cursors.Hand;
            ViewportGrid.CaptureMouse();
            e.Handled = true;
        }
    }

    private void ViewportGrid_MouseMove(object sender, MouseEventArgs e)
    {
        var pos = e.GetPosition(ViewportGrid);

        if (_isDraggingSplit)
        {
            var vw = ViewportGrid.ActualWidth;
            if (vw > 1)
            {
                SplitRatio = Math.Clamp(pos.X / vw, 0.02, 0.98);
            }
            return;
        }

        if (_isPanning)
        {
            var delta = pos - _lastPointerPos;
            _lastPointerPos = pos;

            var matrix = _imageTransform.Matrix;
            matrix.Translate(delta.X, delta.Y);
            ApplyMatrix(matrix);
            return;
        }

        ViewportGrid.Cursor = IsNearSplitDivider(pos.X) ? Cursors.SizeWE : Cursors.Arrow;
    }

    private void ViewportGrid_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        EndPointerInteraction();
    }

    private void ViewportGrid_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is MouseButton.Middle or MouseButton.Right)
        {
            EndPointerInteraction();
        }
    }

    private void EndPointerInteraction()
    {
        if (_isDraggingSplit || _isPanning)
        {
            _isDraggingSplit = false;
            _isPanning = false;
            ViewportGrid.ReleaseMouseCapture();
            ViewportGrid.Cursor = Cursors.Arrow;
        }
    }
}
