namespace BrightMerge.Core.Models;

/// <summary>
/// インターバル撮影写真の合成アルゴリズム種別を表します。
/// </summary>
public enum CompositeMode
{
    /// <summary>比較明（各ピクセルの最大値を採用：星景・花火・光跡向け）。</summary>
    Lighten,

    /// <summary>比較暗（各ピクセルの最小値を採用：動く被写体の抑制向け）。</summary>
    Darken,

    /// <summary>加算平均（全フレームの平均値を算出：ノイズ低減・長時間露光風向け）。</summary>
    Average,

    /// <summary>スクリーン（淡い光の強調向け）。</summary>
    Screen
}
