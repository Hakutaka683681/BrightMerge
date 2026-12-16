using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BrightMerge.App.Services;

/// <summary>
/// BGRA32 バイト配列からクロススレッド安全なフリーズ済み WPF <see cref="BitmapSource"/> を生成します。
/// </summary>
public static class WpfBitmapHelper
{
    public static BitmapSource CreateFrozenBitmap(int width, int height, byte[] bgra32)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentNullException.ThrowIfNull(bgra32);

        var stride = checked(width * 4);
        var bitmap = BitmapSource.Create(
            width,
            height,
            96.0,
            96.0,
            PixelFormats.Bgra32,
            palette: null,
            pixels: bgra32,
            stride: stride);

        bitmap.Freeze();
        return bitmap;
    }
}
