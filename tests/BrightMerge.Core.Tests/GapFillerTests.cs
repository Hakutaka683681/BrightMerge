using BrightMerge.Core.Imaging;
using BrightMerge.Core.Models;
using ImageMagick;

namespace BrightMerge.Core.Tests;

public sealed class GapFillerTests : IDisposable
{
    private readonly string _tempDir;
    private readonly StarTrailGapFiller _gapFiller = new();

    public GapFillerTests()
    {
        _tempDir = Path.Combine(
            Path.GetTempPath(),
            "BrightMergeGapTests_" + Guid.NewGuid().ToString("N"));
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
    public void Apply_FillsHorizontalAndDiagonalStarTrailGaps()
    {
        const int width = 64;
        const int height = 64;
        var buf = CreateDarkBuffer(width, height, 0.02f);

        // 水平軌跡: y = 16, x = [8..22] と [29..44]（隙間 6 px: x = 23..28）
        for (var x = 8; x <= 22; x++)
        {
            SetPixel(buf, width, x, 16, 0.90f, 0.85f, 0.80f);
        }
        for (var x = 29; x <= 44; x++)
        {
            SetPixel(buf, width, x, 16, 0.86f, 0.82f, 0.78f);
        }

        // 斜め軌跡（45度）: (10,34)..(20,44) と (29,53)..(39,63)（隙間 8 px）
        for (var i = 0; i <= 10; i++)
        {
            SetPixel(buf, width, 10 + i, 34 + i, 0.88f, 0.88f, 0.92f);
            SetPixel(buf, width, 29 + i, 53 + i, 0.84f, 0.84f, 0.90f);
        }

        using var src = CreateResult(width, height, buf);
        var output = _gapFiller.Apply(src, new GapFillOptions
        {
            Enabled = true,
            MaxGapSize = 16,
            Threshold = 0.08f,
            Strength = 1.0f
        });
        using var filled = output.Result;

        Assert.True(output.FilledPixelCount > 0);

        var outSpan = filled.RgbBuffer.Span;
        // 水平ギャップ中央 (x=25, y=16) が補間されていること
        Assert.True(GetLum(outSpan, width, 25, 16) > 0.75f);
        // 斜めギャップ中央 (x=24, y=48) が補間されていること
        Assert.True(GetLum(outSpan, width, 24, 48) > 0.75f);
        // 軌跡から十分離れた暗い夜空は変化しないこと
        Assert.True(GetLum(outSpan, width, 5, 5) < 0.05f);
    }

    [Fact]
    public void Apply_DoesNotBridgeParallelAdjacentStarTrails()
    {
        const int width = 48;
        const int height = 48;
        var buf = CreateDarkBuffer(width, height, 0.02f);

        // 並行する2本の水平軌跡（y=18 と y=25、間の暗い空は 6 px）
        for (var x = 8; x <= 40; x++)
        {
            SetPixel(buf, width, x, 18, 0.90f, 0.90f, 0.90f);
            SetPixel(buf, width, x, 25, 0.90f, 0.90f, 0.90f);
        }

        using var src = CreateResult(width, height, buf);
        var output = _gapFiller.Apply(src, new GapFillOptions
        {
            Enabled = true,
            MaxGapSize = 16,
            Threshold = 0.08f,
            Strength = 1.0f
        });
        using var filled = output.Result;

        var outSpan = filled.RgbBuffer.Span;
        // 並行軌跡間の暗い空 (x=24, y=21) が誤って繋がれないこと
        Assert.True(GetLum(outSpan, width, 24, 21) < 0.05f);
    }

    [Fact]
    public void Apply_DoesNotFillDarkBranchSilhouetteAgainstBrightSky()
    {
        const int width = 48;
        const int height = 48;
        // 明るい薄明空背景（0.75）
        var buf = CreateDarkBuffer(width, height, 0.75f);

        // 幅 4px の暗い前景シルエット（枝など）
        for (var y = 0; y < height; y++)
        {
            for (var x = 22; x <= 25; x++)
            {
                SetPixel(buf, width, x, y, 0.03f, 0.03f, 0.03f);
            }
        }

        using var src = CreateResult(width, height, buf);
        var output = _gapFiller.Apply(src, new GapFillOptions
        {
            Enabled = true,
            MaxGapSize = 16,
            Threshold = 0.08f,
            Strength = 1.0f
        });
        using var filled = output.Result;

        var outSpan = filled.RgbBuffer.Span;
        Assert.True(GetLum(outSpan, width, 23, 24) < 0.08f);
    }

    [Fact]
    public void Apply_HonorsMaxGapSizeAndStrength()
    {
        const int width = 64;
        const int height = 32;
        var buf = CreateDarkBuffer(width, height, 0.02f);

        // 12 px の隙間（x = 11..20 と x = 33..42, 隙間 x = 21..32）
        for (var x = 11; x <= 20; x++)
        {
            SetPixel(buf, width, x, 16, 0.90f, 0.90f, 0.90f);
        }
        for (var x = 33; x <= 42; x++)
        {
            SetPixel(buf, width, x, 16, 0.90f, 0.90f, 0.90f);
        }

        using var src = CreateResult(width, height, buf);

        // MaxGapSize=8 では隙間（13 px）は埋まらない
        using var narrow = _gapFiller.Apply(src, new GapFillOptions
        {
            Enabled = true,
            MaxGapSize = 8,
            Threshold = 0.08f,
            Strength = 1.0f
        }).Result;
        Assert.True(GetLum(narrow.RgbBuffer.Span, width, 26, 16) < 0.05f);

        // MaxGapSize=18, Strength=0.5 では半分だけ明るくなる
        using var half = _gapFiller.Apply(src, new GapFillOptions
        {
            Enabled = true,
            MaxGapSize = 18,
            Threshold = 0.08f,
            Strength = 0.5f
        }).Result;
        var halfLum = GetLum(half.RgbBuffer.Span, width, 26, 16);
        Assert.InRange(halfLum, 0.40f, 0.52f);
    }

    [Fact]
    public async Task StreamingCompositor_WithGapFillEnabled_BridgesSkippedFrameGap()
    {
        const int width = 48;
        const int height = 24;

        // 5フレームで星が横に 5px ずつ移動（フレーム #3 を無効化して 5px 隙間を作る）
        var frames = new List<ImageFrame>();
        for (var i = 0; i < 5; i++)
        {
            var x0 = 8 + i * 5;
            var path = CreateStarSegmentPng($"star_{i}.png", width, height, x0, x0 + 4, y: 12);
            frames.Add(new ImageFrame(path) { IsEnabled = i != 2 });
        }

        var compositor = new StreamingCompositor();

        using var withoutGapFill = (CompositeResult)await compositor.ComposeAsync(
            frames,
            new CompositeOptions
            {
                Mode = CompositeMode.Lighten,
                GapFill = new GapFillOptions { Enabled = false }
            });

        using var withGapFill = (CompositeResult)await compositor.ComposeAsync(
            frames,
            new CompositeOptions
            {
                Mode = CompositeMode.Lighten,
                GapFill = new GapFillOptions { Enabled = true, MaxGapSize = 12, Threshold = 0.08f, Strength = 1.0f }
            });

        // 除外したコマ位置 (x = 20, y = 12) は隙間補正なしでは暗く、ありでは明るく補間される
        var lumWithout = GetLum(withoutGapFill.RgbBuffer.Span, width, 20, 12);
        var lumWith = GetLum(withGapFill.RgbBuffer.Span, width, 20, 12);

        Assert.True(lumWithout < 0.05f);
        Assert.True(lumWith > 0.70f);
    }

    [Fact]
    public void Apply_DoesNotModifyUnbrokenTrailWithScintillation()
    {
        const int width = 64;
        const int height = 40;
        var buf = CreateDarkBuffer(width, height, 0.02f);

        // 途切れていない1本の水平軌跡（輝度 0.85、中央 x=28..32 に軽微な揺らぎ 0.65）
        for (var x = 6; x <= 58; x++)
        {
            var val = x is >= 28 and <= 32 ? 0.65f : 0.85f;
            SetPixel(buf, width, x, 20, val, val, val);
        }

        using var src = CreateResult(width, height, buf);
        using var filled = _gapFiller.Apply(src, new GapFillOptions
        {
            Enabled = true,
            MaxGapSize = 16,
            Threshold = 0.10f,
            Strength = 1.0f
        }).Result;

        var lumAfter = GetLum(filled.RgbBuffer.Span, width, 30, 20);
        Assert.InRange(lumAfter, 0.64f, 0.66f);
    }

    private string CreateStarSegmentPng(string fileName, int width, int height, int xStart, int xEnd, int y)
    {
        var path = Path.Combine(_tempDir, fileName);
        using var image = new MagickImage(MagickColor.FromRgb(4, 5, 8), (uint)width, (uint)height);
        using var pixels = image.GetPixelsUnsafe();
        for (var x = xStart; x <= xEnd; x++)
        {
            pixels.SetPixel(x, y, [60000, 60000, 62000]);
        }
        image.Format = MagickFormat.Png;
        image.Depth = 8;
        image.Write(path);
        return path;
    }

    private static float[] CreateDarkBuffer(int width, int height, float value)
    {
        var buf = new float[width * height * 3];
        Array.Fill(buf, value);
        return buf;
    }

    private static void SetPixel(float[] buf, int width, int x, int y, float r, float g, float b)
    {
        var idx = (y * width + x) * 3;
        buf[idx] = r;
        buf[idx + 1] = g;
        buf[idx + 2] = b;
    }

    private static float GetLum(ReadOnlySpan<float> buf, int width, int x, int y)
    {
        var idx = (y * width + x) * 3;
        return 0.299f * buf[idx] + 0.587f * buf[idx + 1] + 0.114f * buf[idx + 2];
    }

    private static CompositeResult CreateResult(int width, int height, float[] buf) =>
        new(width, height, 2, [], null, buf, null);
}
