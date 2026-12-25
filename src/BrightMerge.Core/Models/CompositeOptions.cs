namespace BrightMerge.Core.Models;

/// <summary>
/// ストリーミング合成処理の動作設定を定義します。
/// </summary>
public sealed class CompositeOptions
{
    /// <summary>比較明合成時の明部しきい値の上限。</summary>
    public const float MaxLightenThreshold = 0.80f;

    /// <summary>合成アルゴリズム（既定値：比較明）。</summary>
    public CompositeMode Mode { get; set; } = CompositeMode.Lighten;

    /// <summary>用途プリセット種別（既定値：星空・星景）。</summary>
    public ScenePresetType Preset { get; set; } = ScenePresetType.StarTrail;

    /// <summary>比較明合成時に後続フレームを採用する最小輝度しきい値（0.0 で無効）。</summary>
    public float LightenThreshold { get; set; } = 0.0f;

    /// <summary>EXIF Orientation に応じた自動回転・反転を行うかどうか。</summary>
    public bool AutoOrient { get; set; } = true;

    /// <summary>基準フレームと解像度が異なる画像をスキップするかどうか。</summary>
    public bool SkipMismatchedResolution { get; set; } = true;

    /// <summary>合成途中のリアルタイムプレビュー通知コールバック（任意）。</summary>
    public Action<PreviewSnapshot>? PreviewCallback { get; set; }

    /// <summary>リアルタイムプレビュー通知の最小間隔（既定値：250ms）。</summary>
    public TimeSpan PreviewMinInterval { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>リアルタイムプレビュー生成時の長辺最大ピクセル数（既定値：1600）。</summary>
    public int MaxLivePreviewDimension { get; set; } = 1600;

    /// <summary>比較明合成時に適用する彗星モード（フェード合成）設定。</summary>
    public CometOptions Comet { get; set; } = new();

    /// <summary>比較明合成後に適用するインターバル隙間補正設定。</summary>
    public GapFillOptions GapFill { get; set; } = new();
}
