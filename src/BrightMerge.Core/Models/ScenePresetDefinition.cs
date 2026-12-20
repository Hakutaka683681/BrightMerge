namespace BrightMerge.Core.Models;

/// <summary>
/// 撮影シーン別の用途プリセット定義を保持します。
/// </summary>
/// <param name="Type">用途プリセット種別。</param>
/// <param name="DisplayName">画面表示用の日本語プリセット名。</param>
/// <param name="ShortLabel">ヘッダー切り替えタブ用の短縮表示名。</param>
/// <param name="Description">想定撮影シーンおよび合成の特徴。</param>
/// <param name="UsageTip">推奨パラメータや撮影・合成時のヒント。</param>
/// <param name="DefaultMode">推奨される既定の合成アルゴリズム。</param>
/// <param name="DefaultEnableGapFilling">既定でインターバル隙間補正を有効にするかどうか。</param>
/// <param name="DefaultGapFillMaxSize">既定の最大隙間幅（ピクセル距離）。</param>
/// <param name="DefaultGapFillThreshold">既定の隙間検出感度しきい値。</param>
/// <param name="DefaultGapFillStrength">既定の隙間補正強度。</param>
/// <param name="DefaultLightenThreshold">比較明合成時の既定の明部しきい値（0.0 で無効）。</param>
public sealed record ScenePresetDefinition(
    ScenePresetType Type,
    string DisplayName,
    string ShortLabel,
    string Description,
    string UsageTip,
    CompositeMode DefaultMode,
    bool DefaultEnableGapFilling,
    int DefaultGapFillMaxSize,
    float DefaultGapFillThreshold,
    float DefaultGapFillStrength,
    float DefaultLightenThreshold);

/// <summary>
/// 利用可能な用途プリセットの一覧・検索・既定オプション生成を提供します。
/// </summary>
public static class ScenePresetCatalog
{
    private static readonly IReadOnlyList<ScenePresetDefinition> Presets =
    [
        new(
            ScenePresetType.StarTrail,
            "星空・星景",
            "★ 星空",
            "星の日周運動や天の川・流星群の軌跡を比較明合成で鮮明に繋ぎます。",
            "推奨: 比較明 + 隙間補正ON（しきい値 0.10 / 幅 16px）。微光星まで残すため明部しきい値は 0.00 です。",
            CompositeMode.Lighten,
            DefaultEnableGapFilling: true,
            DefaultGapFillMaxSize: 16,
            DefaultGapFillThreshold: 0.10f,
            DefaultGapFillStrength: 1.0f,
            DefaultLightenThreshold: 0.0f),
        new(
            ScenePresetType.Fireworks,
            "花火",
            "花火",
            "複数の打上花火を比較明合成で1枚に重ね、夜空の白飛びや煙のかぶりを抑えます。",
            "推奨: 比較明 + 隙間補正OFF + 明部しきい値 0.15。煙や背景の明るさ上昇を抑えながら花火だけを重ねます。",
            CompositeMode.Lighten,
            DefaultEnableGapFilling: false,
            DefaultGapFillMaxSize: 16,
            DefaultGapFillThreshold: 0.10f,
            DefaultGapFillStrength: 1.0f,
            DefaultLightenThreshold: 0.15f),
        new(
            ScenePresetType.LightTrail,
            "都市・車の光跡 / ホタル",
            "光跡・ホタル",
            "ヘッドライトのレーザービームやホタルの光跡を比較明合成でくっきり描きます。",
            "推奨: 比較明 + 隙間補正OFF + 明部しきい値 0.12。街灯ノイズを抑えて光跡を抽出します。",
            CompositeMode.Lighten,
            DefaultEnableGapFilling: false,
            DefaultGapFillMaxSize: 12,
            DefaultGapFillThreshold: 0.10f,
            DefaultGapFillStrength: 1.0f,
            DefaultLightenThreshold: 0.12f),
        new(
            ScenePresetType.LongExposure,
            "風景・長時間露光風",
            "長時間露光風",
            "加算平均により水面・滝・雲を滑らかに表現し、ランダムノイズを低減します。",
            "推奨: 加算平均（隙間補正・明部しきい値は未使用）。三脚固定で連写した風景写真に適しています。",
            CompositeMode.Average,
            DefaultEnableGapFilling: false,
            DefaultGapFillMaxSize: 16,
            DefaultGapFillThreshold: 0.10f,
            DefaultGapFillStrength: 1.0f,
            DefaultLightenThreshold: 0.0f)
    ];

    /// <summary>定義済みの全用途プリセット一覧。</summary>
    public static IReadOnlyList<ScenePresetDefinition> All => Presets;

    /// <summary>
    /// 指定したプリセット種別に対応する定義を取得します。
    /// </summary>
    public static ScenePresetDefinition GetDefault(ScenePresetType presetType)
    {
        foreach (var preset in Presets)
        {
            if (preset.Type == presetType)
            {
                return preset;
            }
        }

        return Presets[0];
    }

    /// <summary>
    /// 指定したプリセットの既定値を反映した <see cref="CompositeOptions"/> を生成します。
    /// </summary>
    public static CompositeOptions CreateCompositeOptions(ScenePresetType presetType)
    {
        var preset = GetDefault(presetType);
        return new CompositeOptions
        {
            Mode = preset.DefaultMode,
            Preset = preset.Type,
            LightenThreshold = preset.DefaultLightenThreshold,
            GapFill = new GapFillOptions
            {
                Enabled = preset.DefaultEnableGapFilling,
                MaxGapSize = preset.DefaultGapFillMaxSize,
                Threshold = preset.DefaultGapFillThreshold,
                Strength = preset.DefaultGapFillStrength
            }
        };
    }
}
