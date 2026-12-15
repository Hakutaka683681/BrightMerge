namespace BrightMerge.Core.Models;

/// <summary>
/// ストリーミング合成処理の動作設定を定義します。
/// </summary>
public sealed class CompositeOptions
{
    /// <summary>合成アルゴリズム（既定値：比較明）。</summary>
    public CompositeMode Mode { get; set; } = CompositeMode.Lighten;

    /// <summary>用途プリセット種別（既定値：星空・星景）。</summary>
    public ScenePresetType Preset { get; set; } = ScenePresetType.StarTrail;

    /// <summary>EXIF Orientation に応じた自動回転・反転を行うかどうか。</summary>
    public bool AutoOrient { get; set; } = true;

    /// <summary>基準フレームと解像度が異なる画像をスキップするかどうか。</summary>
    public bool SkipMismatchedResolution { get; set; } = true;
}
