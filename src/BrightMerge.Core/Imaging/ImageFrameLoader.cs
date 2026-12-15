using System.Globalization;
using BrightMerge.Core.Models;
using ImageMagick;

namespace BrightMerge.Core.Imaging;

/// <summary>
/// 対応画像ファイルの探索、ヘッダー単位のメタデータ読み取り、および並び替えを行います。
/// </summary>
public static class ImageFrameLoader
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg",
        ".jpeg",
        ".png",
        ".tif",
        ".tiff"
    };

    private static readonly string[] ExifDateFormats =
    [
        "yyyy:MM:dd HH:mm:ss",
        "yyyy-MM-dd HH:mm:ss",
        "yyyy/MM/dd HH:mm:ss"
    ];

    /// <summary>
    /// 指定されたパスが Phase 1 でサポートされる画像拡張子かどうかを判定します。
    /// </summary>
    public static bool IsSupportedFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path);
        return SupportedExtensions.Contains(extension);
    }

    /// <summary>
    /// ファイルまたはフォルダのパス一覧から対応画像を検出し、メタデータを読み取って整列した一覧を返します。
    /// </summary>
    /// <param name="paths">入力ファイルまたはディレクトリのパス群。</param>
    /// <param name="sortOrder">出力一覧の並び替え順序。</param>
    /// <param name="autoOrientDimensions">EXIF Orientation による回転後の寸法として幅・高さを補正するかどうか。</param>
    /// <returns>整列済みの <see cref="ImageFrame"/> 一覧。</returns>
    public static IReadOnlyList<ImageFrame> LoadFromPaths(
        IEnumerable<string> paths,
        FrameSortOrder sortOrder = FrameSortOrder.FileNameAscending,
        bool autoOrientDimensions = true)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var discoveredPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawPath in paths)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                continue;
            }

            if (Directory.Exists(rawPath))
            {
                foreach (var file in Directory.EnumerateFiles(rawPath, "*", SearchOption.TopDirectoryOnly))
                {
                    if (IsSupportedFile(file))
                    {
                        discoveredPaths.Add(Path.GetFullPath(file));
                    }
                }
            }
            else if (File.Exists(rawPath) && IsSupportedFile(rawPath))
            {
                discoveredPaths.Add(Path.GetFullPath(rawPath));
            }
        }

        var frames = new List<ImageFrame>(discoveredPaths.Count);
        foreach (var filePath in discoveredPaths)
        {
            frames.Add(CreateFrameFromHeader(filePath, autoOrientDimensions));
        }

        return sortOrder switch
        {
            FrameSortOrder.CapturedAtAscending => frames
                .OrderBy(static f => f.CapturedAt ?? DateTime.MaxValue)
                .ThenBy(static f => f.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            _ => frames
                .OrderBy(static f => f.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList()
        };
    }

    private static ImageFrame CreateFrameFromHeader(string filePath, bool autoOrientDimensions)
    {
        var frame = new ImageFrame(filePath);

        using var image = new MagickImage();
        image.Ping(filePath);

        var width = (int)image.Width;
        var height = (int)image.Height;
        var orientation = ResolveOrientation(image);

        if (autoOrientDimensions && SwapsDimensions(orientation))
        {
            (width, height) = (height, width);
        }

        frame.Width = width;
        frame.Height = height;
        frame.CapturedAt = ExtractCapturedDate(image, filePath);

        return frame;
    }

    private static OrientationType ResolveOrientation(MagickImage image)
    {
        if (image.Orientation != OrientationType.Undefined)
        {
            return image.Orientation;
        }

        var exifValue = image.GetExifProfile()?.GetValue(ExifTag.Orientation)?.Value;
        return exifValue is >= 1 and <= 8
            ? (OrientationType)exifValue.Value
            : OrientationType.Undefined;
    }

    private static bool SwapsDimensions(OrientationType orientation) =>
        orientation is OrientationType.LeftTop
            or OrientationType.RightTop
            or OrientationType.RightBottom
            or OrientationType.LeftBottom;

    private static DateTime ExtractCapturedDate(MagickImage image, string filePath)
    {
        var exif = image.GetExifProfile();
        if (exif is not null)
        {
            var raw = exif.GetValue(ExifTag.DateTimeOriginal)?.Value
                      ?? exif.GetValue(ExifTag.DateTimeDigitized)?.Value
                      ?? exif.GetValue(ExifTag.DateTime)?.Value;

            if (!string.IsNullOrWhiteSpace(raw) &&
                DateTime.TryParseExact(
                    raw.Trim(),
                    ExifDateFormats,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var parsed))
            {
                return parsed;
            }
        }

        return File.GetLastWriteTime(filePath);
    }
}
