using ImageMagick;

namespace BrightMerge.Core.Imaging;

/// <summary>
/// デコード済み BGRA32 ピクセルバッファを保持します（UI フレームワーク非依存）。
/// </summary>
/// <param name="Width">画像幅（ピクセル）。</param>
/// <param name="Height">画像高さ（ピクセル）。</param>
/// <param name="Pixels">BGRA32 ピクセル配列。</param>
public sealed record BgraImageBuffer(int Width, int Height, byte[] Pixels);

/// <summary>
/// サムネイル表示および単体コマプレビュー表示用の BGRA32 デコーダーを提供します。
/// </summary>
public static class ImagePreviewLoader
{
    /// <summary>
    /// 指定画像を非同期で読み込み、必要に応じて自動回転・縮小して BGRA32 バッファを返します。
    /// </summary>
    /// <param name="filePath">読み込む画像パス。</param>
    /// <param name="autoOrient">EXIF Orientation 補正を適用するかどうか。</param>
    /// <param name="maxDimension">長辺の最大サイズ（0 以下の場合は原寸でデコード）。</param>
    /// <param name="cancellationToken">キャンセルトークン。</param>
    public static Task<BgraImageBuffer> LoadBgraAsync(
        string filePath,
        bool autoOrient = true,
        int maxDimension = 0,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("画像ファイルパスを指定してください。", nameof(filePath));
        }

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var image = new MagickImage(filePath);
            if (autoOrient)
            {
                image.AutoOrient();
            }

            if (maxDimension > 0 &&
                (image.Width > (uint)maxDimension || image.Height > (uint)maxDimension))
            {
                image.Thumbnail((uint)maxDimension, (uint)maxDimension);
            }

            cancellationToken.ThrowIfCancellationRequested();

            using var pixels = image.GetPixelsUnsafe();
            var bgra = pixels.ToByteArray(PixelMapping.BGRA)
                       ?? throw new InvalidOperationException($"プレビュー用ピクセルの取得に失敗しました: {filePath}");

            return new BgraImageBuffer(checked((int)image.Width), checked((int)image.Height), bgra);
        }, cancellationToken);
    }
}
