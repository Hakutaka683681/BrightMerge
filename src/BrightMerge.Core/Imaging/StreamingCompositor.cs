using System.Diagnostics;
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
        var previewWatch = Stopwatch.StartNew();

        var lightenThreshold = float.IsNaN(options.LightenThreshold) || float.IsInfinity(options.LightenThreshold)
            ? 0.0f
            : Math.Clamp(options.LightenThreshold, 0.0f, CompositeOptions.MaxLightenThreshold);

        var cometOptions = options.Mode == CompositeMode.Lighten && options.Comet.Enabled
            ? options.Comet.Clone()
            : null;

        for (var frameIndex = 0; frameIndex < enabledFrames.Count; frameIndex++)
        {
            var frame = enabledFrames[frameIndex];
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

            var frameWeight = cometOptions is not null
                ? cometOptions.ComputeFrameWeight(frameIndex, enabledFrames.Count)
                : 1.0f;

            BlendImageByStrips(
                image,
                accumulator,
                refWidth,
                refHeight,
                mergedCount,
                options.Mode,
                lightenThreshold,
                frameWeight,
                cancellationToken);

            mergedCount++;
            processedCount++;
            progress?.Report(new CompositeProgress(processedCount, enabledFrames.Count, frame.FileName));

            if (options.PreviewCallback is not null &&
                (mergedCount == 1 || previewWatch.Elapsed >= options.PreviewMinInterval))
            {
                previewWatch.Restart();
                var snapshot = BuildPreviewSnapshot(
                    accumulator,
                    refWidth,
                    refHeight,
                    mergedCount,
                    options.MaxLivePreviewDimension);
                options.PreviewCallback(snapshot);
            }
        }

        if (accumulator is null || mergedCount == 0)
        {
            throw new InvalidOperationException("合成可能な有効フレームを処理できませんでした。");
        }

        var rawResult = new CompositeResult(
            refWidth,
            refHeight,
            mergedCount,
            skippedFiles,
            referenceFramePath,
            accumulator,
            referenceExifBytes);

        if (options.Mode == CompositeMode.Lighten && options.GapFill.Enabled)
        {
            var filled = new StarTrailGapFiller().Apply(rawResult, options.GapFill, cancellationToken);
            rawResult.Dispose();
            return filled.Result;
        }

        return rawResult;
    }

    private static void BlendImageByStrips(
        MagickImage image,
        float[] accumulator,
        int width,
        int height,
        int currentMergedCount,
        CompositeMode mode,
        float lightenThreshold,
        float frameWeight,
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
                CopyFirstFrameStrip(
                    strip,
                    accumulator,
                    stripBaseOffset,
                    rows,
                    rowElements,
                    mode,
                    lightenThreshold,
                    frameWeight);
            }
            else
            {
                BlendSubsequentStrip(
                    strip,
                    accumulator,
                    stripBaseOffset,
                    rows,
                    rowElements,
                    mode,
                    invNewCount,
                    lightenThreshold,
                    frameWeight);
            }
        }
    }

    private static void CopyFirstFrameStrip(
        ushort[] strip,
        float[] accumulator,
        int stripBaseOffset,
        int rows,
        int rowElements,
        CompositeMode mode,
        float lightenThreshold,
        float frameWeight)
    {
        if (mode != CompositeMode.Lighten || frameWeight >= 1.0f)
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
            return;
        }

        if (lightenThreshold <= 0.0f)
        {
            var scaledInvMax16 = InvMax16 * frameWeight;
            Parallel.For(0, rows, localY =>
            {
                var srcRow = localY * rowElements;
                var dstRow = stripBaseOffset + srcRow;
                for (var i = 0; i < rowElements; i++)
                {
                    accumulator[dstRow + i] = strip[srcRow + i] * scaledInvMax16;
                }
            });
            return;
        }

        // 明部しきい値が有効な場合、基準フレームの暗い背景・前景は後続フレームで無視されるため等倍で保持し、
        // しきい値以上の明部画素（星など）にのみフェード重みを掛ける。
        Parallel.For(0, rows, localY =>
        {
            var srcRow = localY * rowElements;
            var dstRow = stripBaseOffset + srcRow;
            for (var i = 0; i < rowElements; i += 3)
            {
                var r = strip[srcRow + i] * InvMax16;
                var g = strip[srcRow + i + 1] * InvMax16;
                var b = strip[srcRow + i + 2] * InvMax16;
                var lum = 0.299f * r + 0.587f * g + 0.114f * b;

                var di = dstRow + i;
                if (lum < lightenThreshold)
                {
                    accumulator[di] = r;
                    accumulator[di + 1] = g;
                    accumulator[di + 2] = b;
                }
                else
                {
                    accumulator[di] = r * frameWeight;
                    accumulator[di + 1] = g * frameWeight;
                    accumulator[di + 2] = b * frameWeight;
                }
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
        float invNewCount,
        float lightenThreshold,
        float frameWeight)
    {
        Parallel.For(0, rows, localY =>
        {
            var srcRow = localY * rowElements;
            var dstRow = stripBaseOffset + srcRow;

            switch (mode)
            {
                case CompositeMode.Lighten:
                    if (lightenThreshold <= 0.0f)
                    {
                        var scale = frameWeight >= 1.0f ? InvMax16 : InvMax16 * frameWeight;
                        for (var i = 0; i < rowElements; i++)
                        {
                            var val = strip[srcRow + i] * scale;
                            if (val > accumulator[dstRow + i])
                            {
                                accumulator[dstRow + i] = val;
                            }
                        }
                    }
                    else
                    {
                        for (var i = 0; i < rowElements; i += 3)
                        {
                            var r = strip[srcRow + i] * InvMax16;
                            var g = strip[srcRow + i + 1] * InvMax16;
                            var b = strip[srcRow + i + 2] * InvMax16;
                            var lum = 0.299f * r + 0.587f * g + 0.114f * b;

                            if (lum < lightenThreshold)
                            {
                                continue;
                            }

                            var wr = r * frameWeight;
                            var wg = g * frameWeight;
                            var wb = b * frameWeight;

                            var di = dstRow + i;
                            if (wr > accumulator[di])
                            {
                                accumulator[di] = wr;
                            }

                            if (wg > accumulator[di + 1])
                            {
                                accumulator[di + 1] = wg;
                            }

                            if (wb > accumulator[di + 2])
                            {
                                accumulator[di + 2] = wb;
                            }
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

    private static PreviewSnapshot BuildPreviewSnapshot(
        float[] accumulator,
        int sourceWidth,
        int sourceHeight,
        int mergedFrameCount,
        int maxDimension)
    {
        var clampedMax = Math.Max(64, maxDimension);
        var longEdge = Math.Max(sourceWidth, sourceHeight);
        var scale = longEdge > clampedMax ? (double)clampedMax / longEdge : 1.0;

        var dstWidth = Math.Max(1, (int)Math.Round(sourceWidth * scale));
        var dstHeight = Math.Max(1, (int)Math.Round(sourceHeight * scale));
        var dst = new byte[checked(dstWidth * dstHeight * 4)];

        Parallel.For(0, dstHeight, dy =>
        {
            var sy = Math.Min(sourceHeight - 1, (int)((long)dy * sourceHeight / dstHeight));
            var srcRow = sy * sourceWidth * 3;
            var dstRow = dy * dstWidth * 4;

            for (var dx = 0; dx < dstWidth; dx++)
            {
                var sx = Math.Min(sourceWidth - 1, (int)((long)dx * sourceWidth / dstWidth));
                var si = srcRow + sx * 3;
                var di = dstRow + dx * 4;

                dst[di] = FloatToByte(accumulator[si + 2]);
                dst[di + 1] = FloatToByte(accumulator[si + 1]);
                dst[di + 2] = FloatToByte(accumulator[si]);
                dst[di + 3] = 255;
            }
        });

        return new PreviewSnapshot(dstWidth, dstHeight, dst, mergedFrameCount);
    }

    private static byte FloatToByte(float value)
    {
        var clamped = Math.Clamp(value, 0.0f, 1.0f);
        return (byte)(clamped * 255.0f + 0.5f);
    }
}
