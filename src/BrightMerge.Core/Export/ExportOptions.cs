using BrightMerge.Core.Models;

namespace BrightMerge.Core.Export;

/// <summary>
/// 合成結果画像の書き出し設定を定義します。
/// </summary>
public sealed class ExportOptions
{
    /// <summary>出力ファイル形式（既定値：JPEG）。</summary>
    public ExportFormat Format { get; set; } = ExportFormat.Jpeg;

    /// <summary>JPEG 書き出し時の品質（1〜100、既定値：95）。</summary>
    public int JpegQuality { get; set; } = 95;

    /// <summary>基準コマの EXIF メタデータを出力ファイルへ引き継ぐかどうか。</summary>
    public bool PreserveExif { get; set; } = true;

    /// <summary>EXIF 引き継ぎ元となる基準画像のパス。</summary>
    public string? ReferenceExifSourcePath { get; set; }
}
