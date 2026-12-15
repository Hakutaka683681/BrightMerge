namespace BrightMerge.Core.Models;

/// <summary>
/// 合成対象となる 1 フレーム分の入力画像情報を保持します。
/// </summary>
public sealed class ImageFrame
{
    /// <summary>
    /// 画像ファイルのフルパスを指定してインスタンスを初期化します。
    /// </summary>
    /// <param name="filePath">画像ファイルのパス。</param>
    public ImageFrame(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("画像ファイルパスを指定してください。", nameof(filePath));
        }

        FilePath = filePath;
        FileName = Path.GetFileName(filePath);
    }

    /// <summary>画像ファイルのフルパス。</summary>
    public string FilePath { get; }

    /// <summary>表示用ファイル名。</summary>
    public string FileName { get; }

    /// <summary>合成対象に含めるかどうか（false で不要コマとして除外）。</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>EXIF 等から取得した撮影日時。</summary>
    public DateTime? CapturedAt { get; set; }

    /// <summary>EXIF Orientation 補正後の画像幅（ピクセル）。</summary>
    public int Width { get; set; }

    /// <summary>EXIF Orientation 補正後の画像高さ（ピクセル）。</summary>
    public int Height { get; set; }
}
