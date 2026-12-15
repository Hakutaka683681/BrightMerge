using BrightMerge.Core.Imaging;
using BrightMerge.Core.Models;
using ImageMagick;

namespace BrightMerge.Core.Export;

/// <summary>
/// <see cref="MagickImage"/> を用いて高階調（16bit TIFF / PNG / JPEG）および EXIF 引き継ぎ付き書き出しを行います。
/// </summary>
public sealed class MagickImageExporter : IImageExporter
{
    /// <inheritdoc />
    public Task ExportAsync(
        ICompositeResult result,
        string outputPath,
        ExportOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("出力ファイルパスを指定してください。", nameof(outputPath));
        }

        if (result is not CompositeResult compositeResult)
        {
            throw new ArgumentException(
                $"サポートされていない合成結果型です: {result.GetType().FullName}",
                nameof(result));
        }

        return Task.Run(
            () => WriteOutputFile(compositeResult, outputPath, options, cancellationToken),
            cancellationToken);
    }

    private static void WriteOutputFile(
        CompositeResult compositeResult,
        string outputPath,
        ExportOptions options,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var rgb16 = compositeResult.ToRgb16Array();
        cancellationToken.ThrowIfCancellationRequested();

        var readSettings = new PixelReadSettings(
            (uint)compositeResult.Width,
            (uint)compositeResult.Height,
            StorageType.Quantum,
            PixelMapping.RGB);

        using var image = new MagickImage();
        image.ReadPixels(rgb16, readSettings);

        if (options.PreserveExif)
        {
            ApplyPreservedExif(image, compositeResult, options);
        }

        ConfigureOutputFormat(image, options);

        cancellationToken.ThrowIfCancellationRequested();
        image.Write(outputPath);
    }

    private static void ApplyPreservedExif(
        MagickImage outputImage,
        CompositeResult compositeResult,
        ExportOptions options)
    {
        var exifBytes = ResolveExifBytes(compositeResult, options);
        if (exifBytes is null || exifBytes.Length == 0)
        {
            return;
        }

        var exif = new ExifProfile(exifBytes);

        // すでに AutoOrient 済みのため Orientation を TopLeft(1) にリセットし二重回転を防ぐ
        outputImage.Orientation = OrientationType.TopLeft;
        exif.SetValue(ExifTag.Orientation, (ushort)1);
        exif.SetValue(ExifTag.PixelXDimension, new Number((uint)compositeResult.Width));
        exif.SetValue(ExifTag.PixelYDimension, new Number((uint)compositeResult.Height));

        outputImage.SetProfile(exif);
    }

    private static byte[]? ResolveExifBytes(CompositeResult compositeResult, ExportOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.ReferenceExifSourcePath) &&
            File.Exists(options.ReferenceExifSourcePath))
        {
            using var refImage = new MagickImage();
            refImage.Ping(options.ReferenceExifSourcePath);
            var externalBytes = refImage.GetExifProfile()?.ToByteArray();
            if (externalBytes is { Length: > 0 })
            {
                return externalBytes;
            }
        }

        return compositeResult.ReferenceExifBytes;
    }

    private static void ConfigureOutputFormat(MagickImage image, ExportOptions options)
    {
        switch (options.Format)
        {
            case ExportFormat.Jpeg:
                image.Format = MagickFormat.Jpeg;
                image.Depth = 8;
                image.Quality = (uint)Math.Clamp(options.JpegQuality, 1, 100);
                break;

            case ExportFormat.Png:
                image.Format = MagickFormat.Png;
                image.Depth = 8;
                break;

            case ExportFormat.Tiff8:
                image.Format = MagickFormat.Tiff;
                image.Depth = 8;
                image.Settings.Compression = CompressionMethod.LZW;
                break;

            case ExportFormat.Tiff16:
                image.Format = MagickFormat.Tiff;
                image.Depth = 16;
                image.Settings.Compression = CompressionMethod.LZW;
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(options.Format), options.Format, "未対応の出力形式です。");
        }
    }
}
