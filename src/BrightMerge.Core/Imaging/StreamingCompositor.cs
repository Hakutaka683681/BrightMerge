using BrightMerge.Core.Models;
using ImageMagick;

namespace BrightMerge.Core.Imaging;

/// <summary>
/// 画像を1枚ずつ読み込み、省メモリかつ高階調（32bit float バッファ）で逐次合成するエンジンです。
/// </summary>
public sealed class StreamingCompositor : IImageCompositor
{
    private const int StripHeight = 256;
    private const float InvMax16 = 1.0f / 65535.0f;

    /// <inheritdoc />
    public Task<ICompositeResult> ComposeAsync(
        IReadOnlyList<ImageFrame> frames,
        CompositeOptions options,
        IProgress<CompositeProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(options);

        var enabledFrames = frames.Where(static f => f.IsEnabled).ToList();
        if (enabledFrames.Count == 0)
        {
            throw new ArgumentException("合成対象として有効な画像フレームがありません。", nameof(frames));
        }

        return Task.Run<ICompositeResult>(
            () => ExecuteComposition(enabledFrames, options, progress, cancellationToken),
            cancellationToken);
    }

    private static CompositeResult ExecuteComposition(
        IReadOnlyList<ImageFrame> enabledFrames,
        CompositeOptions options,
        IProgress<CompositeProgress>? progress,
        CancellationToken cancellationToken)
    {
        float[]? accumulator = null;
        byte[]? referenceExifBytes = null;
        string? referenceFramePath = null;
        var refWidth = 0;
        var refHeight = 0;
        var mergedCount = 0;
        var processedCount = 0;
        var skippedFiles = new List<string>();

        foreach (var frame in enabledFrames)
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var image = new MagickImage(frame.FilePath);

            // AutoOrient 前に基準フレームの元 EXIF プロファイルを保持しておく
            if (accumulator is null)
            {
                referenceFramePath = frame.FilePath;
                referenceExifBytes = image.GetExifProfile()?.ToByteArray();
            }

            if (options.AutoOrient)
            {
                image.AutoOrient();
            }

            var width = checked((int)image.Width);
            var height = checked((int)image.Height);

            if (accumulator is null)
            {
                refWidth = width;
                refHeight = height;
                accumulator = new float[checked(refWidth * refHeight * 3)];
            }
            else if (width != refWidth || height != refHeight)
            {
                if (options.SkipMismatchedResolution)
                {
                    skippedFiles.Add(frame.FileName);
                    processedCount++;
                    progress?.Report(new CompositeProgress(processedCount, enabledFrames.Count, frame.FileName));
                    continue;
                }

                throw new InvalidOperationException(
                    $"解像度が基準画像（{refWidth}x{refHeight}）と一致しません: {frame.FileName}（{width}x{height}）。");
            }

            BlendImageByStrips(
                image,
                accumulator,
                refWidth,
                refHeight,
                mergedCount,
                options.Mode,
                cancellationToken);

            mergedCount++;
            processedCount++;
            progress?.Report(new CompositeProgress(processedCount, enabledFrames.Count, frame.FileName));
        }

        if (accumulator is null || mergedCount == 0)
        {
            throw new InvalidOperationException("合成可能な有効フレームを処理できませんでした。");
        }

        return new CompositeResult(
            refWidth,
            refHeight,
            mergedCount,
            skippedFiles,
            referenceFramePath,
            accumulator,
            referenceExifBytes);
    }

    private static void BlendImageByStrips(
        MagickImage image,
        float[] accumulator,
        int width,
        int height,
        int currentMergedCount,
        CompositeMode mode,
        CancellationToken cancellationToken)
    {
        using var pixels = image.GetPixelsUnsafe();
        var invNewCount = 1.0f / (currentMergedCount + 1);

        for (var yStart = 0; yStart < height; yStart += StripHeight)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var rows = Math.Min(StripHeight, height - yStart);
            var strip = pixels.ToShortArray(0, yStart, (uint)width, (uint)rows, PixelMapping.RGB);
            if (strip is null)
            {
                throw new InvalidOperationException("画像のピクセルデータ読み取りに失敗しました。");
            }

            var stripBaseOffset = yStart * width * 3;
            var rowElements = width * 3;

            if (currentMergedCount == 0)
            {
                CopyFirstFrameStrip(strip, accumulator, stripBaseOffset, rows, rowElements);
            }
            else
            {
                BlendSubsequentStrip(strip, accumulator, stripBaseOffset, rows, rowElements, mode, invNewCount);
            }
        }
    }

    private static void CopyFirstFrameStrip(
        ushort[] strip,
        float[] accumulator,
        int stripBaseOffset,
        int rows,
        int rowElements)
    {
        Parallel.For(0, rows, localY =>
        {
            var srcRow = localY * rowElements;
            var dstRow = stripBaseOffset + srcRow;
            for (var i = 0; i < rowElements; i++)
            {
                accumulator[dstRow + i] = strip[srcRow + i] * InvMax16;
            }
        });
    }

    private static void BlendSubsequentStrip(
        ushort[] strip,
        float[] accumulator,
        int stripBaseOffset,
        int rows,
        int rowElements,
        CompositeMode mode,
        float invNewCount)
    {
        Parallel.For(0, rows, localY =>
        {
            var srcRow = localY * rowElements;
            var dstRow = stripBaseOffset + srcRow;

            switch (mode)
            {
                case CompositeMode.Lighten:
                    for (var i = 0; i < rowElements; i++)
                    {
                        var val = strip[srcRow + i] * InvMax16;
                        if (val > accumulator[dstRow + i])
                        {
                            accumulator[dstRow + i] = val;
                        }
                    }
                    break;

                case CompositeMode.Darken:
                    for (var i = 0; i < rowElements; i++)
                    {
                        var val = strip[srcRow + i] * InvMax16;
                        if (val < accumulator[dstRow + i])
                        {
                            accumulator[dstRow + i] = val;
                        }
                    }
                    break;

                case CompositeMode.Average:
                    for (var i = 0; i < rowElements; i++)
                    {
                        var val = strip[srcRow + i] * InvMax16;
                        var cur = accumulator[dstRow + i];
                        accumulator[dstRow + i] = cur + (val - cur) * invNewCount;
                    }
                    break;

                case CompositeMode.Screen:
                    for (var i = 0; i < rowElements; i++)
                    {
                        var val = strip[srcRow + i] * InvMax16;
                        var cur = accumulator[dstRow + i];
                        accumulator[dstRow + i] = 1.0f - (1.0f - cur) * (1.0f - val);
                    }
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(mode), mode, "未対応の合成モードです。");
            }
        });
    }
}
