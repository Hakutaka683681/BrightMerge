namespace BrightMerge.Core.Models;

/// <summary>
/// 撮影シーン別の用途プリセット定義を保持します。
/// </summary>
/// <param name="Type">用途プリセット種別。</param>
/// <param name="DisplayName">画面表示用の日本語プリセット名。</param>
/// <param name="Description">想定撮影シーンおよび合成の特徴。</param>
/// <param name="DefaultMode">推奨される既定の合成アルゴリズム。</param>
public sealed record ScenePresetDefinition(
    ScenePresetType Type,
    string DisplayName,
    string Description,
    CompositeMode DefaultMode);

/// <summary>
/// 利用可能な用途プリセットの一覧および検索を提供します。
/// </summary>
public static class ScenePresetCatalog
{
    private static readonly IReadOnlyList<ScenePresetDefinition> Presets =
    [
        new(
            ScenePresetType.StarTrail,
            "星空・星景",
            "星の日周運動や天の川・流星群の軌跡を比較明合成で鮮明に繋ぎます。",
            CompositeMode.Lighten),
        new(
            ScenePresetType.Fireworks,
            "花火",
            "複数の打上花火を比較明合成で1枚に重ねます。",
            CompositeMode.Lighten),
        new(
            ScenePresetType.LightTrail,
            "都市・車の光跡 / ホタル",
            "ヘッドライトのレーザービームやホタルの光跡を比較明合成で描きます。",
            CompositeMode.Lighten),
        new(
            ScenePresetType.LongExposure,
            "風景・長時間露光風",
            "加算平均により水面・滝・雲を滑らかに表現し、ランダムノイズを低減します。",
            CompositeMode.Average)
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
}
