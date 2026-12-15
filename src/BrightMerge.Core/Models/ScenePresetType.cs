namespace BrightMerge.Core.Models;

/// <summary>
/// 撮影ジャンルに応じた用途プリセット種別を表します。
/// </summary>
public enum ScenePresetType
{
    /// <summary>星空・星景（日周運動・軌跡合成向け）。</summary>
    StarTrail,

    /// <summary>打上花火（多重合成向け）。</summary>
    Fireworks,

    /// <summary>都市・車の光跡 / ホタル。</summary>
    LightTrail,

    /// <summary>風景・滝・水面・雲（長時間露光風）。</summary>
    LongExposure
}
