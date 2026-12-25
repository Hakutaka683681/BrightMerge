using BrightMerge.Core.Imaging;
using BrightMerge.Core.Models;
using ImageMagick;

namespace BrightMerge.Core.Tests;

public sealed class CometModeTests : IDisposable
{
    private readonly string _tempDir;
    private readonly StreamingCompositor _compositor = new();

    public CometModeTests()
    {
        _tempDir = Path.Combine(
            Path.GetTempPath(),
            "BrightMergeCometTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void ComputeFrameWeight_HandlesAllDirectionsAndEdgeCounts()
    {
        var disabled = new CometOptions { Enabled = false, FadeStrength = 1.0f, FadeCurve = 2.0f };
        Assert.Equal(1.0f, disabled.ComputeFrameWeight(0, 10));
        Assert.Equal(1.0f, disabled.ComputeFrameWeight(5, 10));

        var invalid = new CometOptions
        {
            Enabled = true,
            Direction = (CometFadeDirection)999,
            FadeStrength = float.NaN,
            FadeCurve = -5.0f
        };
        invalid.Normalize();
        Assert.Equal(CometFadeDirection.TailToHead, invalid.Direction);
        Assert.Equal(CometOptions.DefaultStrength, invalid.FadeStrength, precision: 4);
        Assert.Equal(CometOptions.MinCurve, invalid.FadeCurve, precision: 4);

        var counts = new[] { 1, 2, 3, 4, 5, 10 };
        var directions = new[] { CometFadeDirection.TailToHead, CometFadeDirection.HeadToTail, CometFadeDirection.BothEnds };

        foreach (var direction in directions)
        {
            var opts = new CometOptions
            {
                Enabled = true,
                Direction = direction,
                FadeStrength = 0.85f,
                FadeCurve = 1.50f
            };

            foreach (var n in counts)
            {
                var weights = Enumerable.Range(0, n)
                    .Select(i => opts.ComputeFrameWeight(i, n))
                    .ToArray();

                Assert.All(weights, w => Assert.InRange(w, 0.149f, 1.001f));
                Assert.Equal(1.0f, weights.Max(), precision: 4);

                if (n == 1)
                {
                    Assert.Equal(1.0f, weights[0], precision: 4);
                    continue;
                }

                switch (direction)
                {
                    case CometFadeDirection.TailToHead:
                        Assert.Equal(0.15f, weights[0], precision: 4);
                        Assert.Equal(1.0f, weights[^1], precision: 4);
                        for (var i = 1; i < n; i++)
                        {
                            Assert.True(weights[i] > weights[i - 1]);
                        }
                        break;

                    case CometFadeDirection.HeadToTail:
                        Assert.Equal(1.0f, weights[0], precision: 4);
                        Assert.Equal(0.15f, weights[^1], precision: 4);
                        for (var i = 1; i < n; i++)
                        {
                            Assert.True(weights[i] < weights[i - 1]);
                        }
                        break;

                    case CometFadeDirection.BothEnds:
                        for (var i = 0; i < n / 2; i++)
                        {
                            Assert.Equal(weights[i], weights[n - 1 - i], precision: 4);
                        }

                        if (n <= 2)
                        {
                            Assert.All(weights, w => Assert.Equal(1.0f, w, precision: 4));
                        }
                        else
                        {
                            Assert.Equal(0.15f, weights[0], precision: 4);
                            Assert.Equal(0.15f, weights[^1], precision: 4);
                            Assert.Equal(1.0f, weights[n / 2], precision: 4);
                        }
                        break;
                }
            }
        }
    }

    [Fact]
    public async Task ComposeAsync_CometTailToHead_FadesTailAndPreservesStaticForeground()
    {
        var frames = new List<ImageFrame>();
        var starXs = new[] { 1, 3, 5, 7 };
        for (var i = 0; i < starXs.Length; i++)
        {
            frames.Add(new ImageFrame(CreateMovingStarFrame(
                $"t2h_{i}.png",
                width: 8,
                height: 4,
                starX: starXs[i],
                bg: (10, 10, 10),
                star: (240, 240, 240),
                fg: (120, 100, 80))));
        }

        using var result = (CompositeResult)await _compositor.ComposeAsync(
            frames,
            new CompositeOptions
            {
                Mode = CompositeMode.Lighten,
                Comet = new CometOptions
                {
                    Enabled = true,
                    Direction = CometFadeDirection.TailToHead,
                    FadeStrength = 0.85f,
                    FadeCurve = 1.50f
                }
            });

        var bgra = result.ToBgra32Bytes();
        var r1 = GetPixelR(bgra, 8, 1, 0);
        var r3 = GetPixelR(bgra, 8, 3, 0);
        var r5 = GetPixelR(bgra, 8, 5, 0);
        var r7 = GetPixelR(bgra, 8, 7, 0);

        Assert.True(r1 < r3 && r3 < r5 && r5 < r7, $"Expected strictly increasing trail: {r1}, {r3}, {r5}, {r7}");
        Assert.InRange(r7, 239, 241);

        // Static foreground on row 3 remains un-darkened
        AssertPixelRgb(bgra, 8, 0, 3, 120, 100, 80, tolerance: 1);
    }

    [Fact]
    public async Task ComposeAsync_CometHeadToTail_FadesTowardEndAndPreservesForeground()
    {
        var frames = new List<ImageFrame>();
        var starXs = new[] { 1, 3, 5, 7 };
        for (var i = 0; i < starXs.Length; i++)
        {
            frames.Add(new ImageFrame(CreateMovingStarFrame(
                $"h2t_{i}.png",
                width: 8,
                height: 4,
                starX: starXs[i],
                bg: (10, 10, 10),
                star: (240, 240, 240),
                fg: (120, 100, 80))));
        }

        using var result = (CompositeResult)await _compositor.ComposeAsync(
            frames,
            new CompositeOptions
            {
                Mode = CompositeMode.Lighten,
                Comet = new CometOptions
                {
                    Enabled = true,
                    Direction = CometFadeDirection.HeadToTail,
                    FadeStrength = 0.85f,
                    FadeCurve = 1.50f
                }
            });

        var bgra = result.ToBgra32Bytes();
        var r1 = GetPixelR(bgra, 8, 1, 0);
        var r3 = GetPixelR(bgra, 8, 3, 0);
        var r5 = GetPixelR(bgra, 8, 5, 0);
        var r7 = GetPixelR(bgra, 8, 7, 0);

        Assert.True(r1 > r3 && r3 > r5 && r5 > r7, $"Expected strictly decreasing trail: {r1}, {r3}, {r5}, {r7}");
        Assert.InRange(r1, 239, 241);

        // Static foreground on row 3 remains un-darkened
        AssertPixelRgb(bgra, 8, 4, 3, 120, 100, 80, tolerance: 1);
    }

    [Fact]
    public async Task ComposeAsync_CometBothEnds_PeaksInMiddleAndFadesBothEnds()
    {
        var frames = new List<ImageFrame>();
        var starXs = new[] { 1, 3, 5, 7, 9 };
        for (var i = 0; i < starXs.Length; i++)
        {
            frames.Add(new ImageFrame(CreateMovingStarFrame(
                $"both_{i}.png",
                width: 10,
                height: 4,
                starX: starXs[i],
                bg: (10, 10, 10),
                star: (240, 240, 240),
                fg: (120, 100, 80))));
        }

        using var result = (CompositeResult)await _compositor.ComposeAsync(
            frames,
            new CompositeOptions
            {
                Mode = CompositeMode.Lighten,
                Comet = new CometOptions
                {
                    Enabled = true,
                    Direction = CometFadeDirection.BothEnds,
                    FadeStrength = 0.85f,
                    FadeCurve = 1.50f
                }
            });

        var bgra = result.ToBgra32Bytes();
        var r1 = GetPixelR(bgra, 10, 1, 0);
        var r3 = GetPixelR(bgra, 10, 3, 0);
        var r5 = GetPixelR(bgra, 10, 5, 0);
        var r7 = GetPixelR(bgra, 10, 7, 0);
        var r9 = GetPixelR(bgra, 10, 9, 0);

        Assert.InRange(r5, 239, 241);
        Assert.InRange(Math.Abs(r1 - r9), 0, 1);
        Assert.InRange(Math.Abs(r3 - r7), 0, 1);
        Assert.True(r1 < r3 && r3 < r5, $"Expected peaked trail: {r1}, {r3}, {r5}, {r7}, {r9}");

        // Static foreground on row 3 remains un-darkened
        AssertPixelRgb(bgra, 10, 5, 3, 120, 100, 80, tolerance: 1);
    }

    [Fact]
    public async Task ComposeAsync_CometWithLightenThreshold_PreservesBaseBackgroundAndFadesTrail()
    {
        var frames = new List<ImageFrame>();
        var starXs = new[] { 1, 3, 5, 7 };
        for (var i = 0; i < starXs.Length; i++)
        {
            var bg = i == 0 ? ((byte)20, (byte)20, (byte)20) : ((byte)45, (byte)45, (byte)45);
            frames.Add(new ImageFrame(CreateMovingStarFrame(
                $"thr_{i}.png",
                width: 8,
                height: 4,
                starX: starXs[i],
                bg: bg,
                star: (240, 220, 200),
                fg: null)));
        }

        using var result = (CompositeResult)await _compositor.ComposeAsync(
            frames,
            new CompositeOptions
            {
                Mode = CompositeMode.Lighten,
                LightenThreshold = 0.30f,
                Comet = new CometOptions
                {
                    Enabled = true,
                    Direction = CometFadeDirection.TailToHead,
                    FadeStrength = 0.85f,
                    FadeCurve = 1.50f
                }
            });

        var bgra = result.ToBgra32Bytes();

        // Non-star base background remains at unscaled (20, 20, 20)
        AssertPixelRgb(bgra, 8, 0, 0, 20, 20, 20, tolerance: 1);
        AssertPixelRgb(bgra, 8, 4, 2, 20, 20, 20, tolerance: 1);

        // Star trail increases smoothly from x=1 to x=7
        var r1 = GetPixelR(bgra, 8, 1, 0);
        var r3 = GetPixelR(bgra, 8, 3, 0);
        var r5 = GetPixelR(bgra, 8, 5, 0);
        var r7 = GetPixelR(bgra, 8, 7, 0);

        Assert.True(r1 < r3 && r3 < r5 && r5 < r7, $"Expected strictly increasing trail with threshold: {r1}, {r3}, {r5}, {r7}");
        AssertPixelRgb(bgra, 8, 7, 0, 240, 220, 200, tolerance: 1);
    }

    private string CreateMovingStarFrame(
        string fileName,
        int width,
        int height,
        int starX,
        (byte R, byte G, byte B) bg,
        (byte R, byte G, byte B) star,
        (byte R, byte G, byte B)? fg)
    {
        var path = Path.Combine(_tempDir, fileName);
        var data = new byte[width * height * 3];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var idx = (y * width + x) * 3;
                var color = (fg.HasValue && y == height - 1)
                    ? fg.Value
                    : (y == 0 && x == starX ? star : bg);

                data[idx] = color.R;
                data[idx + 1] = color.G;
                data[idx + 2] = color.B;
            }
        }

        var settings = new PixelReadSettings((uint)width, (uint)height, StorageType.Char, PixelMapping.RGB);
        using var image = new MagickImage();
        image.ReadPixels(data, settings);
        image.Format = MagickFormat.Png;
        image.Depth = 8;
        image.Write(path);
        return path;
    }

    private static byte GetPixelR(byte[] bgra, int width, int x, int y)
    {
        var idx = (y * width + x) * 4;
        return bgra[idx + 2];
    }

    private static void AssertPixelRgb(byte[] bgra, int width, int x, int y, byte r, byte g, byte b, int tolerance)
    {
        var idx = (y * width + x) * 4;
        Assert.InRange(bgra[idx], Math.Max(0, b - tolerance), Math.Min(255, b + tolerance));
        Assert.InRange(bgra[idx + 1], Math.Max(0, g - tolerance), Math.Min(255, g + tolerance));
        Assert.InRange(bgra[idx + 2], Math.Max(0, r - tolerance), Math.Min(255, r + tolerance));
        Assert.Equal(255, bgra[idx + 3]);
    }
}
