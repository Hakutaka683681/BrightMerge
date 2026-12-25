using BrightMerge.Core.Models;

namespace BrightMerge.Core.Configuration;

/// <summary>
/// ポータブル運用向けに `.exe` 同階層の `settings.json` へ保存するアプリケーション設定です。
/// </summary>
public sealed class AppSettings
{
    /// <summary>選択中の用途プリセット。</summary>
    public ScenePresetType SelectedPreset { get; set; } = ScenePresetType.StarTrail;

    /// <summary>選択中の合成アルゴリズム。</summary>
    public CompositeMode SelectedMode { get; set; } = CompositeMode.Lighten;

    /// <summary>比較明合成時の明部しきい値（0.00〜0.80）。</summary>
    public double LightenThreshold { get; set; } = 0.0;

    /// <summary>読み込み画像の並び替え順。</summary>
    public FrameSortOrder SortOrder { get; set; } = FrameSortOrder.FileNameAscending;

    /// <summary>EXIF Orientation による自動回転補正を行うかどうか。</summary>
    public bool AutoOrient { get; set; } = true;

    /// <summary>解像度不一致の画像をスキップするかどうか。</summary>
    public bool SkipMismatchedResolution { get; set; } = true;

    /// <summary>書き出し時のファイル形式。</summary>
    public ExportFormat ExportFormat { get; set; } = ExportFormat.Jpeg;

    /// <summary>JPEG 書き出し品質（1〜100）。</summary>
    public int JpegQuality { get; set; } = 95;

    /// <summary>基準コマの EXIF メタデータを引き継ぐかどうか。</summary>
    public bool PreserveExif { get; set; } = true;

    /// <summary>前回画像またはフォルダを開いたディレクトリ。</summary>
    public string? LastInputDirectory { get; set; }

    /// <summary>前回合成結果を書き出したディレクトリ。</summary>
    public string? LastExportDirectory { get; set; }

    /// <summary>メインウィンドウの幅。</summary>
    public double WindowWidth { get; set; } = 1360;

    /// <summary>メインウィンドウの高さ。</summary>
    public double WindowHeight { get; set; } = 840;

    /// <summary>メインウィンドウが最大化されていたかどうか。</summary>
    public bool IsMaximized { get; set; }

    /// <summary>比較明合成時に彗星モード（フェード合成）を有効にするかどうか。</summary>
    public bool EnableCometMode { get; set; }

    /// <summary>彗星モードのフェード方向。</summary>
    public CometFadeDirection CometDirection { get; set; } = CometFadeDirection.TailToHead;

    /// <summary>彗星モードの減衰率（フェード強度 0.10〜1.00）。</summary>
    public double CometFadeStrength { get; set; } = CometOptions.DefaultStrength;

    /// <summary>彗星モードの減衰カーブ（0.50〜3.00）。</summary>
    public double CometFadeCurve { get; set; } = CometOptions.DefaultCurve;

    /// <summary>比較明合成時にインターバル隙間補正を有効にするかどうか。</summary>
    public bool EnableGapFilling { get; set; }

    /// <summary>インターバル隙間補正の最大隙間幅（合計ピクセル距離 2〜48）。</summary>
    public int GapFillMaxSize { get; set; } = 16;

    /// <summary>インターバル隙間補正の検出感度しきい値（0.02〜0.50）。</summary>
    public double GapFillThreshold { get; set; } = 0.10;

    /// <summary>インターバル隙間補正の適用強度（0.10〜1.00）。</summary>
    public double GapFillStrength { get; set; } = 1.0;

    /// <summary>
    /// 不正な値や範囲外の値を安全な既定範囲へ正規化します。
    /// </summary>
    public void Normalize()
    {
        if (!Enum.IsDefined(SelectedPreset))
        {
            SelectedPreset = ScenePresetType.StarTrail;
        }

        if (!Enum.IsDefined(SelectedMode))
        {
            SelectedMode = CompositeMode.Lighten;
        }

        if (double.IsNaN(LightenThreshold) || double.IsInfinity(LightenThreshold))
        {
            LightenThreshold = 0.0;
        }
        else
        {
            LightenThreshold = Math.Clamp(LightenThreshold, 0.0, CompositeOptions.MaxLightenThreshold);
        }

        if (!Enum.IsDefined(SortOrder))
        {
            SortOrder = FrameSortOrder.FileNameAscending;
        }

        if (!Enum.IsDefined(ExportFormat))
        {
            ExportFormat = ExportFormat.Jpeg;
        }

        JpegQuality = Math.Clamp(JpegQuality, 1, 100);

        if (double.IsNaN(WindowWidth) || double.IsInfinity(WindowWidth) || WindowWidth < 960)
        {
            WindowWidth = 1360;
        }

        if (double.IsNaN(WindowHeight) || double.IsInfinity(WindowHeight) || WindowHeight < 640)
        {
            WindowHeight = 840;
        }

        if (!Enum.IsDefined(CometDirection))
        {
            CometDirection = CometFadeDirection.TailToHead;
        }

        if (double.IsNaN(CometFadeStrength) || double.IsInfinity(CometFadeStrength))
        {
            CometFadeStrength = CometOptions.DefaultStrength;
        }
        else
        {
            CometFadeStrength = Math.Clamp(CometFadeStrength, CometOptions.MinStrength, CometOptions.MaxStrength);
        }

        if (double.IsNaN(CometFadeCurve) || double.IsInfinity(CometFadeCurve))
        {
            CometFadeCurve = CometOptions.DefaultCurve;
        }
        else
        {
            CometFadeCurve = Math.Clamp(CometFadeCurve, CometOptions.MinCurve, CometOptions.MaxCurve);
        }

        GapFillMaxSize = Math.Clamp(GapFillMaxSize, GapFillOptions.MinGapSize, GapFillOptions.MaxGapSizeLimit);

        if (double.IsNaN(GapFillThreshold) || double.IsInfinity(GapFillThreshold))
        {
            GapFillThreshold = 0.10;
        }
        else
        {
            GapFillThreshold = Math.Clamp(GapFillThreshold, GapFillOptions.MinThreshold, GapFillOptions.MaxThreshold);
        }

        if (double.IsNaN(GapFillStrength) || double.IsInfinity(GapFillStrength))
        {
            GapFillStrength = 1.0;
        }
        else
        {
            GapFillStrength = Math.Clamp(GapFillStrength, GapFillOptions.MinStrength, GapFillOptions.MaxStrength);
        }
    }
}
