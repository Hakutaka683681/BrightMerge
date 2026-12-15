namespace BrightMerge.Core.Models;

/// <summary>
/// 読み込み済みフレームの並び替え基準を表します。
/// </summary>
public enum FrameSortOrder
{
    /// <summary>ファイル名の昇順（大文字・小文字を区別しない自然順相当の辞書順）。</summary>
    FileNameAscending,

    /// <summary>撮影日時（EXIF 優先、未記録時はファイル更新日時）の昇順。</summary>
    CapturedAtAscending
}
