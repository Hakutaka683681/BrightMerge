namespace BrightMerge.Core.Models;

/// <summary>
/// 合成結果の書き出しファイル形式を表します。
/// </summary>
public enum ExportFormat
{
    /// <summary>JPEG 形式。</summary>
    Jpeg,

    /// <summary>PNG 形式。</summary>
    Png,

    /// <summary>8bit TIFF 形式。</summary>
    Tiff8,

    /// <summary>16bit TIFF 形式（後処理・現像向け高階調出力）。</summary>
    Tiff16
}
