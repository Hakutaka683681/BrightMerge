using BrightMerge.Core.Models;

namespace BrightMerge.Core.Imaging;

/// <summary>
/// インターバル隙間補正の実行結果を保持します。
/// </summary>
/// <param name="Result">補正後の合成結果。</param>
/// <param name="FilledPixelCount">実際に輝度補間が行われたピクセル数。</param>
public sealed record GapFillOutput(CompositeResult Result, int FilledPixelCount);

/// <summary>
/// 星の軌跡の途切れ（隙間）を検出し、方向性を保ったまま補間するエンジンの契約です。
/// </summary>
public interface IGapFiller
{
    /// <summary>
    /// 合成結果に対して同期的に隙間補正を適用し、新しい <see cref="GapFillOutput"/> を返します。
    /// </summary>
    GapFillOutput Apply(
        CompositeResult source,
        GapFillOptions options,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 合成結果に対して非同期的に隙間補正を適用し、新しい <see cref="GapFillOutput"/> を返します。
    /// </summary>
    Task<GapFillOutput> ApplyAsync(
        CompositeResult source,
        GapFillOptions options,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 24 方向・直交リッジ判定・端点外側連続性・ギャップ谷深さ判定および 16×16 ブロック最大値枝刈りを用いて、
/// 星の日周運動の軌跡に生じたインターバル隙間のみを高速・自然に補間するエンジンです。
/// </summary>
public sealed class StarTrailGapFiller : IGapFiller
{
    private const int AngleCount = 24;
    private const int BlockSize = 16;
    private const float EndpointSimilarityMinRatio = 0.55f;
    private const float MaxCenterHeightRatio = 0.45f;
    private static readonly int[] RidgeProbeRadii = [4, 6, 8];
    private static readonly int[] TangentContinueSteps = [2, 4, 6];

    /// <inheritdoc />
    public GapFillOutput Apply(
        CompositeResult source,
        GapFillOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        var normalized = options.Clone();
        var width = source.Width;
        var height = source.Height;
        var srcMem = source.RgbBuffer;

        if (!normalized.Enabled)
        {
            return new GapFillOutput(
                new CompositeResult(
                    width,
                    height,
                    source.MergedFrameCount,
                    source.SkippedFiles,
                    source.ReferenceFramePath,
                    srcMem.ToArray(),
                    source.ReferenceExifBytes),
                0);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var dst = srcMem.ToArray();

        var threshold = normalized.Threshold;
        var ridgeMargin = threshold * 0.5f;
        var maxGap = normalized.MaxGapSize;
        var strength = normalized.Strength;

        // 1. 輝度マップ（W×H）と 16×16 ブロック最大値グリッドを構築
        var pixelCount = checked(width * height);
        var lum = new float[pixelCount];
        Parallel.For(0, height, y =>
        {
            var src = srcMem.Span;
            var rowLum = y * width;
            var rowRgb = rowLum * 3;
            for (var x = 0; x < width; x++)
            {
                var si = rowRgb + x * 3;
                lum[rowLum + x] = 0.299f * src[si] + 0.587f * src[si + 1] + 0.114f * src[si + 2];
            }
        });

        cancellationToken.ThrowIfCancellationRequested();

        var blocksX = (width + BlockSize - 1) / BlockSize;
        var blocksY = (height + BlockSize - 1) / BlockSize;
        var blockMax = new float[checked(blocksX * blocksY)];

        Parallel.For(0, blocksY, by =>
        {
            var y0 = by * BlockSize;
            var y1 = Math.Min(height, y0 + BlockSize);
            for (var bx = 0; bx < blocksX; bx++)
            {
                var x0 = bx * BlockSize;
                var x1 = Math.Min(width, x0 + BlockSize);
                var maxVal = 0.0f;

                for (var y = y0; y < y1; y++)
                {
                    var row = y * width;
                    for (var x = x0; x < x1; x++)
                    {
                        var v = lum[row + x];
                        if (v > maxVal)
                        {
                            maxVal = v;
                        }
                    }
                }

                blockMax[by * blocksX + bx] = maxVal;
            }
        });

        // 2. 24方向の走査オフセット（端点外側の連続性確認用に +6 まで）および直交リッジ判定オフセットを事前計算
        var scanOffsets = BuildScanOffsets(maxGap + 6);
        var ridgeOffsets = BuildRidgeOffsets();
        var blockRadius = (maxGap + BlockSize - 1) / BlockSize;
        var totalFilled = 0;

        // 3. タイル行単位で並列探索し、短い有効ブリッジのみ補間
        Parallel.For(0, blocksY, by =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var src = srcMem.Span;
            var localFilled = 0;
            var y0 = by * BlockSize;
            var y1 = Math.Min(height, y0 + BlockSize);
            var byMin = Math.Max(0, by - blockRadius);
            var byMax = Math.Min(blocksY - 1, by + blockRadius);

            for (var bx = 0; bx < blocksX; bx++)
            {
                var bxMin = Math.Max(0, bx - blockRadius);
                var bxMax = Math.Min(blocksX - 1, bx + blockRadius);

                var neighborMax = 0.0f;
                for (var nby = byMin; nby <= byMax; nby++)
                {
                    var bRow = nby * blocksX;
                    for (var nbx = bxMin; nbx <= bxMax; nbx++)
                    {
                        var bm = blockMax[bRow + nbx];
                        if (bm > neighborMax)
                        {
                            neighborMax = bm;
                        }
                    }
                }

                var x0 = bx * BlockSize;
                var x1 = Math.Min(width, x0 + BlockSize);

                for (var y = y0; y < y1; y++)
                {
                    var rowLum = y * width;
                    for (var x = x0; x < x1; x++)
                    {
                        var centerIdx = rowLum + x;
                        var centerLum = lum[centerIdx];

                        // 近傍ブロック最大輝度との差がしきい値未満なら隙間候補にならないため即座にスキップ
                        if (neighborMax - centerLum < threshold)
                        {
                            continue;
                        }

                        if (TryFindBestBridge(
                            lum,
                            width,
                            height,
                            x,
                            y,
                            centerLum,
                            threshold,
                            ridgeMargin,
                            maxGap,
                            scanOffsets,
                            ridgeOffsets,
                            out var bestPosIdx,
                            out var bestNegIdx,
                            out var bestDPos,
                            out var bestDNeg))
                        {
                            var t = (float)bestDNeg / (bestDNeg + bestDPos);
                            var invT = 1.0f - t;

                            var cRgb = centerIdx * 3;
                            var pRgb = bestPosIdx * 3;
                            var nRgb = bestNegIdx * 3;

                            var fillR = invT * src[nRgb] + t * src[pRgb];
                            var fillG = invT * src[nRgb + 1] + t * src[pRgb + 1];
                            var fillB = invT * src[nRgb + 2] + t * src[pRgb + 2];

                            var outR = src[cRgb] + (fillR - src[cRgb]) * strength;
                            var outG = src[cRgb + 1] + (fillG - src[cRgb + 1]) * strength;
                            var outB = src[cRgb + 2] + (fillB - src[cRgb + 2]) * strength;

                            dst[cRgb] = MathF.Max(src[cRgb], outR);
                            dst[cRgb + 1] = MathF.Max(src[cRgb + 1], outG);
                            dst[cRgb + 2] = MathF.Max(src[cRgb + 2], outB);

                            localFilled++;
                        }
                    }
                }
            }

            if (localFilled > 0)
            {
                Interlocked.Add(ref totalFilled, localFilled);
            }
        });

        var filledResult = new CompositeResult(
            width,
            height,
            source.MergedFrameCount,
            source.SkippedFiles,
            source.ReferenceFramePath,
            dst,
            source.ReferenceExifBytes);

        return new GapFillOutput(filledResult, totalFilled);
    }

    /// <inheritdoc />
    public Task<GapFillOutput> ApplyAsync(
        CompositeResult source,
        GapFillOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        return Task.Run(() => Apply(source, options, cancellationToken), cancellationToken);
    }

    private static bool TryFindBestBridge(
        float[] lum,
        int width,
        int height,
        int x,
        int y,
        float centerLum,
        float threshold,
        float ridgeMargin,
        int maxGap,
        (int Dx, int Dy)[,] scanOffsets,
        (int Px, int Py)[,] ridgeOffsets,
        out int bestPosIdx,
        out int bestNegIdx,
        out int bestDPos,
        out int bestDNeg)
    {
        bestPosIdx = 0;
        bestNegIdx = 0;
        bestDPos = 0;
        bestDNeg = 0;
        var bestDist = maxGap + 1;
        var minEndpointLum = centerLum + threshold;

        for (var k = 0; k < AngleCount; k++)
        {
            var maxDPos = Math.Min(maxGap - 1, bestDist - 1);
            if (maxDPos < 1)
            {
                break;
            }

            var foundPos = false;
            var posIdx = 0;
            var posD = 0;
            var posLum = 0.0f;

            for (var d = 1; d <= maxDPos; d++)
            {
                var (dx, dy) = scanOffsets[k, d];
                var qx = x + dx;
                var qy = y + dy;
                if ((uint)qx >= (uint)width || (uint)qy >= (uint)height)
                {
                    break;
                }

                var qIdx = qy * width + qx;
                var qLum = lum[qIdx];
                if (qLum < minEndpointLum)
                {
                    continue;
                }

                if (!TryGetPerpendicularBackground(lum, width, height, qx, qy, k, ridgeOffsets, out var qBg) ||
                    qLum - qBg < ridgeMargin)
                {
                    // 広い明部（雲や昼空・並行する別軌跡の横断）を飛び越えないようこの角度は打ち切る
                    break;
                }

                if (!PassesTangentContinuation(lum, width, height, x, y, k, d, +1, minEndpointLum - ridgeMargin, scanOffsets))
                {
                    // 交差する細い線を斜めに横切っただけの場合は端点として採用しない
                    break;
                }

                foundPos = true;
                posIdx = qIdx;
                posD = d;
                posLum = qLum;
                break;
            }

            if (!foundPos)
            {
                continue;
            }

            var maxDNeg = Math.Min(maxGap - posD, bestDist - posD - 1);
            for (var d = 1; d <= maxDNeg; d++)
            {
                var (dx, dy) = scanOffsets[k, d];
                var qx = x - dx;
                var qy = y - dy;
                if ((uint)qx >= (uint)width || (uint)qy >= (uint)height)
                {
                    break;
                }

                var qIdx = qy * width + qx;
                var qLum = lum[qIdx];
                if (qLum < minEndpointLum)
                {
                    continue;
                }

                if (!TryGetPerpendicularBackground(lum, width, height, qx, qy, k, ridgeOffsets, out var qBg) ||
                    qLum - qBg < ridgeMargin)
                {
                    break;
                }

                if (!PassesTangentContinuation(lum, width, height, x, y, k, d, -1, minEndpointLum - ridgeMargin, scanOffsets))
                {
                    break;
                }

                var minSide = MathF.Min(posLum, qLum);
                var maxSide = MathF.Max(posLum, qLum);
                if (maxSide <= 0.0f || minSide / maxSide < EndpointSimilarityMinRatio)
                {
                    break;
                }

                // 中心画素自体がすでに周囲背景より十分明るい（途切れていない軌跡の輝度揺らぎ等）場合は補間しない
                if (!TryGetPerpendicularBackground(lum, width, height, x, y, k, ridgeOffsets, out var centerPerpBg))
                {
                    break;
                }

                var endpointHeight = minSide - centerPerpBg;
                var centerHeight = centerLum - centerPerpBg;
                if (endpointHeight < threshold || centerHeight > endpointHeight * MaxCenterHeightRatio)
                {
                    break;
                }

                bestDist = posD + d;
                bestPosIdx = posIdx;
                bestNegIdx = qIdx;
                bestDPos = posD;
                bestDNeg = d;
                break;
            }
        }

        return bestDist <= maxGap;
    }

    private static bool TryGetPerpendicularBackground(
        float[] lum,
        int width,
        int height,
        int qx,
        int qy,
        int angleIndex,
        (int Px, int Py)[,] ridgeOffsets,
        out float higherSideBackground)
    {
        var perpPosMin = float.MaxValue;
        var hasPosSample = false;
        var perpNegMin = float.MaxValue;
        var hasNegSample = false;

        for (var rIdx = 0; rIdx < RidgeProbeRadii.Length; rIdx++)
        {
            var (px, py) = ridgeOffsets[angleIndex, rIdx];

            var ax = qx + px;
            var ay = qy + py;
            if ((uint)ax < (uint)width && (uint)ay < (uint)height)
            {
                var v = lum[ay * width + ax];
                if (v < perpPosMin)
                {
                    perpPosMin = v;
                }
                hasPosSample = true;
            }

            var bx = qx - px;
            var by = qy - py;
            if ((uint)bx < (uint)width && (uint)by < (uint)height)
            {
                var v = lum[by * width + bx];
                if (v < perpNegMin)
                {
                    perpNegMin = v;
                }
                hasNegSample = true;
            }
        }

        if (!hasPosSample && !hasNegSample)
        {
            higherSideBackground = 0.0f;
            return false;
        }

        var sideA = hasPosSample ? perpPosMin : perpNegMin;
        var sideB = hasNegSample ? perpNegMin : perpPosMin;
        higherSideBackground = MathF.Max(sideA, sideB);
        return true;
    }

    private static bool PassesTangentContinuation(
        float[] lum,
        int width,
        int height,
        int originX,
        int originY,
        int angleIndex,
        int hitDistance,
        int sign,
        float minContinueLum,
        (int Dx, int Dy)[,] scanOffsets)
    {
        var checkedOutward = 0;

        for (var sIdx = 0; sIdx < TangentContinueSteps.Length; sIdx++)
        {
            var step = TangentContinueSteps[sIdx];
            var (dx, dy) = scanOffsets[angleIndex, hitDistance + step];
            var tx = originX + sign * dx;
            var ty = originY + sign * dy;
            if ((uint)tx >= (uint)width || (uint)ty >= (uint)height)
            {
                continue;
            }

            checkedOutward++;
            if (lum[ty * width + tx] < minContinueLum)
            {
                return false;
            }
        }

        return checkedOutward >= 2;
    }

    private static (int Dx, int Dy)[,] BuildScanOffsets(int maxDistance)
    {
        var table = new (int Dx, int Dy)[AngleCount, maxDistance + 1];
        for (var k = 0; k < AngleCount; k++)
        {
            var theta = k * Math.PI / AngleCount;
            var cosA = Math.Cos(theta);
            var sinA = Math.Sin(theta);

            for (var d = 1; d <= maxDistance; d++)
            {
                table[k, d] = ((int)Math.Round(cosA * d), (int)Math.Round(sinA * d));
            }
        }

        return table;
    }

    private static (int Px, int Py)[,] BuildRidgeOffsets()
    {
        var table = new (int Px, int Py)[AngleCount, RidgeProbeRadii.Length];
        for (var k = 0; k < AngleCount; k++)
        {
            var theta = k * Math.PI / AngleCount;
            var perpX = -Math.Sin(theta);
            var perpY = Math.Cos(theta);

            for (var rIdx = 0; rIdx < RidgeProbeRadii.Length; rIdx++)
            {
                var r = RidgeProbeRadii[rIdx];
                table[k, rIdx] = ((int)Math.Round(perpX * r), (int)Math.Round(perpY * r));
            }
        }

        return table;
    }
}
