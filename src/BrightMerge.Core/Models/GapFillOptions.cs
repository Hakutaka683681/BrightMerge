namespace BrightMerge.Core.Models;

/// <summary>
/// インターバル撮影のシャッター間隔や除外コマによって生じる星の軌跡の途切れを補間する設定です。
/// </summary>
public sealed class GapFillOptions
{
    /// <summary>最小検出感度（コントラストしきい値）。</summary>
    public const float MinThreshold = 0.02f;

    /// <summary>最大検出感度（コントラストしきい値）。</summary>
    public const float MaxThreshold = 0.50f;

    /// <summary>最小の補間対象隙間幅（ピクセル）。</summary>
    public const int MinGapSize = 2;

    /// <summary>最大の補間対象隙間幅（ピクセル）。</summary>
    public const int MaxGapSizeLimit = 48;

    /// <summary>最小の補間強度。</summary>
    public const float MinStrength = 0.10f;

    /// <summary>最大の補間強度。</summary>
    public const float MaxStrength = 1.00f;

    /// <summary>インターバル隙間補正を有効にするかどうか。</summary>
    public bool Enabled { get; set; }

    /// <summary>周辺の暗い画素と軌跡端点を判別する輝度差のしきい値（0.02〜0.50、既定値：0.10）。</summary>
    public float Threshold { get; set; } = 0.10f;

    /// <summary>補間対象とする最大隙間幅（合計ピクセル距離 2〜48、既定値：16）。</summary>
    public int MaxGapSize { get; set; } = 16;

    /// <summary>補間色の適用強度（0.10〜1.00、既定値：1.00）。</summary>
    public float Strength { get; set; } = 1.0f;

    /// <summary>
    /// パラメータを有効な境界内へ正規化します。
    /// </summary>
    public void Normalize()
    {
        if (float.IsNaN(Threshold) || float.IsInfinity(Threshold))
        {
            Threshold = 0.10f;
        }
        else
        {
            Threshold = Math.Clamp(Threshold, MinThreshold, MaxThreshold);
        }

        MaxGapSize = Math.Clamp(MaxGapSize, MinGapSize, MaxGapSizeLimit);

        if (float.IsNaN(Strength) || float.IsInfinity(Strength))
        {
            Strength = 1.0f;
        }
        else
        {
            Strength = Math.Clamp(Strength, MinStrength, MaxStrength);
        }
    }

    /// <summary>
    /// 現在の設定値の複製を作成します。
    /// </summary>
    public GapFillOptions Clone()
    {
        var copy = new GapFillOptions
        {
            Enabled = Enabled,
            Threshold = Threshold,
            MaxGapSize = MaxGapSize,
            Strength = Strength
        };
        copy.Normalize();
        return copy;
    }
}
