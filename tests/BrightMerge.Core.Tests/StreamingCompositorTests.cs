using BrightMerge.Core.Export;
using BrightMerge.Core.Imaging;
using BrightMerge.Core.Models;
using ImageMagick;

namespace BrightMerge.Core.Tests;

public sealed class StreamingCompositorTests : IDisposable
{
    private readonly string _tempDir;
    private readonly StreamingCompositor _compositor = new();
    private readonly MagickImageExporter _exporter = new();

    public StreamingCompositorTests()
    {
        _tempDir = Path.Combine(
            Path.GetTempPath(),
            "BrightMergeTests_" + Guid.NewGuid().ToString("N"));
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
    public async Task ComposeAsync_Lighten_PicksMaxPerChannelAcrossFrames()
    {
        var f1 = CreateSolidPng("f1.png", 4, 4, 200, 10, 50);
        var f2 = CreateSolidPng("f2.png", 4, 4, 30, 220, 40);
        var f3 = CreateSolidPng("f3.png", 4, 4, 100, 50, 240);

        using var result = (CompositeResult)await _compositor.ComposeAsync(
            [new ImageFrame(f1), new ImageFrame(f2), new ImageFrame(f3)],
            new CompositeOptions { Mode = CompositeMode.Lighten });

        Assert.Equal(3, result.MergedFrameCount);
        var bgra = result.ToBgra32Bytes();
        AssertPixelBgra(bgra, expectedR: 200, expectedG: 220, expectedB: 240, tolerance: 1);
    }

    [Fact]
    public async Task ComposeAsync_LightenWithThreshold_KeepsBaseBackgroundCleanAndStacksHighlights()
    {
        var basePath = CreateSolidPng("lt_base.png", 4, 2, 20, 20, 20);
        var overlayPath = Path.Combine(_tempDir, "lt_overlay.png");
        var data = new byte[4 * 2 * 3];
        for (var i = 0; i < data.Length; i += 3)
        {
            // Left half / top row: slightly brighter smoke/background (45,45,45 -> lum ~0.176 < 0.30)
            // Pixel (3, 1): bright firework highlight (230,210,190 -> lum ~0.838 >= 0.30)
            data[i] = 45;
            data[i + 1] = 45;
            data[i + 2] = 45;
        }

        var highlightIndex = (1 * 4 + 3) * 3;
        data[highlightIndex] = 230;
        data[highlightIndex + 1] = 210;
        data[highlightIndex + 2] = 190;

        var readSettings = new PixelReadSettings(4, 2, StorageType.Char, PixelMapping.RGB);
        using (var overlay = new MagickImage())
        {
            overlay.ReadPixels(data, readSettings);
            overlay.Format = MagickFormat.Png;
            overlay.Depth = 8;
            overlay.Write(overlayPath);
        }

        using var result = (CompositeResult)await _compositor.ComposeAsync(
            [new ImageFrame(basePath), new ImageFrame(overlayPath)],
            new CompositeOptions
            {
                Mode = CompositeMode.Lighten,
                LightenThreshold = 0.30f
            });

        var bgra = result.ToBgra32Bytes();
        // Background pixel (0, 0) remains at base (20, 20, 20)
        Assert.InRange(bgra[0], 19, 21);
        Assert.InRange(bgra[1], 19, 21);
        Assert.InRange(bgra[2], 19, 21);

        // Highlight pixel (3, 1) picks up (230, 210, 190)
        var hi = (1 * 4 + 3) * 4;
        Assert.InRange(bgra[hi], 189, 191);
        Assert.InRange(bgra[hi + 1], 209, 211);
        Assert.InRange(bgra[hi + 2], 229, 231);
    }

    [Fact]
    public async Task ComposeAsync_Darken_PicksMinPerChannelAcrossFrames()
    {
        var f1 = CreateSolidPng("d1.png", 4, 4, 200, 120, 50);
        var f2 = CreateSolidPng("d2.png", 4, 4, 30, 220, 40);
        var f3 = CreateSolidPng("d3.png", 4, 4, 100, 50, 240);

        using var result = (CompositeResult)await _compositor.ComposeAsync(
            [new ImageFrame(f1), new ImageFrame(f2), new ImageFrame(f3)],
            new CompositeOptions { Mode = CompositeMode.Darken });

        var bgra = result.ToBgra32Bytes();
        AssertPixelBgra(bgra, expectedR: 30, expectedG: 50, expectedB: 40, tolerance: 1);
    }

    [Fact]
    public async Task ComposeAsync_Average_ComputesAccurateMeanAcrossFrames()
    {
        var f1 = CreateSolidPng("a1.png", 4, 4, 20, 40, 60);
        var f2 = CreateSolidPng("a2.png", 4, 4, 60, 80, 100);
        var f3 = CreateSolidPng("a3.png", 4, 4, 100, 120, 140);
        var f4 = CreateSolidPng("a4.png", 4, 4, 140, 160, 180);

        using var result = (CompositeResult)await _compositor.ComposeAsync(
            [new ImageFrame(f1), new ImageFrame(f2), new ImageFrame(f3), new ImageFrame(f4)],
            new CompositeOptions { Mode = CompositeMode.Average });

        var bgra = result.ToBgra32Bytes();
        AssertPixelBgra(bgra, expectedR: 80, expectedG: 100, expectedB: 120, tolerance: 1);
    }

    [Fact]
    public async Task ComposeAsync_Screen_AppliesScreenBlendFormula()
    {
        var f1 = CreateSolid16Tiff("s1.tiff", 4, 4, 32768, 0, 65535);
        var f2 = CreateSolid16Tiff("s2.tiff", 4, 4, 32768, 32768, 0);

        using var result = (CompositeResult)await _compositor.ComposeAsync(
            [new ImageFrame(f1), new ImageFrame(f2)],
            new CompositeOptions { Mode = CompositeMode.Screen });

        var rgb = result.RgbBuffer.ToArray();
        // 1 - (1 - 0.5) * (1 - 0.5) = 0.75
        Assert.InRange(rgb[0], 0.749f, 0.751f);
        Assert.InRange(rgb[1], 0.499f, 0.501f);
        Assert.InRange(rgb[2], 0.999f, 1.000f);
    }

    [Fact]
    public async Task ComposeAsync_SkipsDisabledFrames()
    {
        var f1 = CreateSolidPng("e1.png", 4, 4, 40, 50, 60);
        var f2 = CreateSolidPng("e2.png", 4, 4, 255, 255, 255);
        var disabled = new ImageFrame(f2) { IsEnabled = false };

        using var result = (CompositeResult)await _compositor.ComposeAsync(
            [new ImageFrame(f1), disabled],
            new CompositeOptions { Mode = CompositeMode.Lighten });

        Assert.Equal(1, result.MergedFrameCount);
        var bgra = result.ToBgra32Bytes();
        AssertPixelBgra(bgra, expectedR: 40, expectedG: 50, expectedB: 60, tolerance: 1);
    }

    [Fact]
    public async Task ComposeAsync_ResolutionMismatch_SkipsWhenConfigured_ThrowsWhenStrict()
    {
        var f1 = CreateSolidPng("r1.png", 4, 4, 50, 50, 50);
        var mismatch = CreateSolidPng("r2_mismatch.png", 8, 6, 200, 200, 200);

        using var skippedResult = (CompositeResult)await _compositor.ComposeAsync(
            [new ImageFrame(f1), new ImageFrame(mismatch)],
            new CompositeOptions { Mode = CompositeMode.Lighten, SkipMismatchedResolution = true });

        Assert.Equal(1, skippedResult.MergedFrameCount);
        Assert.Equal(["r2_mismatch.png"], skippedResult.SkippedFiles);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _compositor.ComposeAsync(
            [new ImageFrame(f1), new ImageFrame(mismatch)],
            new CompositeOptions { Mode = CompositeMode.Lighten, SkipMismatchedResolution = false }));
    }

    [Fact]
    public async Task ComposeAsync_AutoOrient_NormalizesRotatedExifImage()
    {
        var rotatedJpeg = CreateJpegWithExif(
            "rotated.jpg",
            width: 4,
            height: 2,
            r: 120,
            g: 150,
            b: 180,
            orientation: 6,
            make: "TestCam",
            model: "StarPro",
            dateTimeOriginal: "2026:12:15 22:10:00");

        using var result = (CompositeResult)await _compositor.ComposeAsync(
            [new ImageFrame(rotatedJpeg)],
            new CompositeOptions { AutoOrient = true });

        Assert.Equal(2, result.Width);
        Assert.Equal(4, result.Height);
    }

    [Fact]
    public async Task ComposeAsync_ReportsProgressAndSupportsCancellation()
    {
        var frames = new List<ImageFrame>();
        for (var i = 0; i < 6; i++)
        {
            frames.Add(new ImageFrame(CreateSolidPng($"p{i}.png", 8, 8, 10, 20, 30)));
        }

        var reports = new List<CompositeProgress>();
        var progress = new SyncProgress(reports);

        using var okResult = await _compositor.ComposeAsync(
            frames,
            new CompositeOptions(),
            progress);

        Assert.Equal(6, reports.Count);
        Assert.Equal(6, reports[^1].ProcessedCount);
        Assert.Equal(100.0, reports[^1].Percentage, precision: 4);

        using var cts = new CancellationTokenSource();
        var cancelAfterFirst = new ActionProgress(p =>
        {
            if (p.ProcessedCount >= 1)
            {
                cts.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _compositor.ComposeAsync(frames, new CompositeOptions(), cancelAfterFirst, cts.Token));
    }

    [Fact]
    public async Task ExportAsync_Tiff16_Preserves16BitPrecisionAndOrientation()
    {
        var tiff1 = CreateSolid16TiffWithExif(
            "t1.tiff",
            width: 4,
            height: 2,
            r: 30000,
            g: 20000,
            b: 10000,
            orientation: 6,
            make: "NikonTest",
            model: "ZStar",
            dateTimeOriginal: "2026:12:15 23:00:00");
        var tiff2 = CreateSolid16Tiff(
            "t2.tiff",
            width: 2,
            height: 4,
            r: 30100,
            g: 20000,
            b: 10000);

        using var result = await _compositor.ComposeAsync(
            [new ImageFrame(tiff1), new ImageFrame(tiff2)],
            new CompositeOptions { Mode = CompositeMode.Lighten, AutoOrient = true });

        Assert.Equal(2, result.Width);
        Assert.Equal(4, result.Height);

        var tiffOut = Path.Combine(_tempDir, "out_16bit.tiff");
        await _exporter.ExportAsync(result, tiffOut, new ExportOptions
        {
            Format = ExportFormat.Tiff16,
            PreserveExif = true
        });

        using var exportedTiff = new MagickImage(tiffOut);
        Assert.Equal(16u, exportedTiff.Depth);
        Assert.Equal(2u, exportedTiff.Width);
        Assert.Equal(4u, exportedTiff.Height);
        Assert.Equal(OrientationType.TopLeft, exportedTiff.Orientation);

        using var px = exportedTiff.GetPixelsUnsafe();
        var rgb = px.ToShortArray(0, 0, 1, 1, PixelMapping.RGB)!;
        Assert.InRange(rgb[0], (ushort)30099, (ushort)30101);
    }

    [Fact]
    public async Task ExportAsync_JpegAndPng_PreservesExifAndResetsOrientation()
    {
        var jpg1 = CreateJpegWithExif(
            "j1.jpg",
            width: 4,
            height: 2,
            r: 100,
            g: 120,
            b: 140,
            orientation: 6,
            make: "NikonTest",
            model: "ZStar",
            dateTimeOriginal: "2026:12:15 23:00:00");
        var jpg2 = CreateJpegWithExif(
            "j2.jpg",
            width: 2,
            height: 4,
            r: 180,
            g: 90,
            b: 60,
            orientation: 1,
            make: "NikonTest",
            model: "ZStar",
            dateTimeOriginal: "2026:12:15 23:01:00");

        using var result = await _compositor.ComposeAsync(
            [new ImageFrame(jpg1), new ImageFrame(jpg2)],
            new CompositeOptions { Mode = CompositeMode.Lighten, AutoOrient = true });

        Assert.Equal(2, result.Width);
        Assert.Equal(4, result.Height);

        var jpgOut = Path.Combine(_tempDir, "out.jpg");
        await _exporter.ExportAsync(result, jpgOut, new ExportOptions
        {
            Format = ExportFormat.Jpeg,
            JpegQuality = 95,
            PreserveExif = true
        });

        using (var exportedJpg = new MagickImage(jpgOut))
        {
            var exif = exportedJpg.GetExifProfile();
            Assert.NotNull(exif);
            Assert.Equal("NikonTest", exif!.GetValue(ExifTag.Make)?.Value);
            Assert.Equal("ZStar", exif.GetValue(ExifTag.Model)?.Value);
            Assert.Equal("2026:12:15 23:00:00", exif.GetValue(ExifTag.DateTimeOriginal)?.Value);
            Assert.Equal((ushort)1, exif.GetValue(ExifTag.Orientation)?.Value);
        }

        var pngOut = Path.Combine(_tempDir, "out.png");
        await _exporter.ExportAsync(result, pngOut, new ExportOptions
        {
            Format = ExportFormat.Png,
            PreserveExif = true
        });

        using (var exportedPng = new MagickImage(pngOut))
        {
            var exif = exportedPng.GetExifProfile();
            Assert.NotNull(exif);
            Assert.Equal("NikonTest", exif!.GetValue(ExifTag.Make)?.Value);
            Assert.Equal((ushort)1, exif.GetValue(ExifTag.Orientation)?.Value);
        }

        var tiffFromJpgOut = Path.Combine(_tempDir, "out_from_jpg_16bit.tiff");
        await _exporter.ExportAsync(result, tiffFromJpgOut, new ExportOptions
        {
            Format = ExportFormat.Tiff16,
            PreserveExif = true
        });

        using (var exportedTiff = new MagickImage(tiffFromJpgOut))
        {
            Assert.Equal(16u, exportedTiff.Depth);
            Assert.Equal(2u, exportedTiff.Width);
            Assert.Equal(4u, exportedTiff.Height);
            Assert.Equal(OrientationType.TopLeft, exportedTiff.Orientation);
        }
    }

    [Fact]
    public async Task ComposeAsync_InvokesLivePreviewCallbackWithDownscaledBgra()
    {
        var f1 = CreateSolidPng("lp1.png", 160, 80, 100, 10, 20);
        var f2 = CreateSolidPng("lp2.png", 160, 80, 20, 200, 40);

        var snapshots = new List<PreviewSnapshot>();
        var options = new CompositeOptions
        {
            Mode = CompositeMode.Lighten,
            MaxLivePreviewDimension = 80,
            PreviewMinInterval = TimeSpan.Zero,
            PreviewCallback = s => snapshots.Add(s)
        };

        using var result = await _compositor.ComposeAsync(
            [new ImageFrame(f1), new ImageFrame(f2)],
            options);

        Assert.Equal(2, snapshots.Count);
        var last = snapshots[^1];
        Assert.Equal(80, last.Width);
        Assert.Equal(40, last.Height);
        Assert.Equal(2, last.MergedFrameCount);
        Assert.Equal(80 * 40 * 4, last.Bgra32Pixels.Length);
    }

    [Fact]
    public async Task ImagePreviewLoader_LoadsAutoOrientedAndDownscaledBgra()
    {
        var rotated = CreateJpegWithExif(
            "preview_rot.jpg",
            width: 120,
            height: 60,
            r: 80,
            g: 120,
            b: 160,
            orientation: 6,
            make: "Cam",
            model: "M1",
            dateTimeOriginal: "2026:12:16 01:00:00");

        var full = await ImagePreviewLoader.LoadBgraAsync(rotated, autoOrient: true, maxDimension: 0);
        Assert.Equal(60, full.Width);
        Assert.Equal(120, full.Height);
        Assert.Equal(60 * 120 * 4, full.Pixels.Length);

        var thumb = await ImagePreviewLoader.LoadBgraAsync(rotated, autoOrient: true, maxDimension: 60);
        Assert.True(thumb.Width <= 60);
        Assert.True(thumb.Height <= 60);
        Assert.Equal(30, thumb.Width);
        Assert.Equal(60, thumb.Height);
    }

    [Fact]
    public void ImageFrameLoader_DiscoversSupportedFormatsAndSortsByExifDate()
    {
        var ignoredTxt = Path.Combine(_tempDir, "notes.txt");
        File.WriteAllText(ignoredTxt, "ignore me");

        var bFile = CreateJpegWithExif(
            "IMG_0002.jpg",
            width: 6,
            height: 4,
            r: 50,
            g: 50,
            b: 50,
            orientation: 6,
            make: "Cam",
            model: "M1",
            dateTimeOriginal: "2026:12:15 21:00:00");

        var aFile = CreateJpegWithExif(
            "IMG_0001.jpg",
            width: 6,
            height: 4,
            r: 50,
            g: 50,
            b: 50,
            orientation: 1,
            make: "Cam",
            model: "M1",
            dateTimeOriginal: "2026:12:15 21:05:00");

        var byName = ImageFrameLoader.LoadFromPaths([_tempDir], FrameSortOrder.FileNameAscending);
        Assert.Equal(2, byName.Count);
        Assert.Equal("IMG_0001.jpg", byName[0].FileName);
        Assert.Equal("IMG_0002.jpg", byName[1].FileName);

        // IMG_0002 has Orientation=6 -> Width/Height swapped to 4x6
        Assert.Equal(4, byName[1].Width);
        Assert.Equal(6, byName[1].Height);

        var byDate = ImageFrameLoader.LoadFromPaths([_tempDir], FrameSortOrder.CapturedAtAscending);
        Assert.Equal("IMG_0002.jpg", byDate[0].FileName);
        Assert.Equal("IMG_0001.jpg", byDate[1].FileName);
        Assert.Equal(new DateTime(2026, 12, 15, 21, 0, 0), byDate[0].CapturedAt);
    }

    private string CreateSolidPng(string fileName, int width, int height, byte r, byte g, byte b)
    {
        var path = Path.Combine(_tempDir, fileName);
        using var image = new MagickImage(MagickColor.FromRgb(r, g, b), (uint)width, (uint)height);
        image.Format = MagickFormat.Png;
        image.Depth = 8;
        image.Write(path);
        return path;
    }

    private string CreateSolid16Tiff(string fileName, int width, int height, ushort r, ushort g, ushort b)
    {
        var path = Path.Combine(_tempDir, fileName);
        var data = new ushort[width * height * 3];
        for (var i = 0; i < data.Length; i += 3)
        {
            data[i] = r;
            data[i + 1] = g;
            data[i + 2] = b;
        }

        var settings = new PixelReadSettings((uint)width, (uint)height, StorageType.Quantum, PixelMapping.RGB);
        using var image = new MagickImage();
        image.ReadPixels(data, settings);
        image.Format = MagickFormat.Tiff;
        image.Depth = 16;
        image.Write(path);
        return path;
    }

    private string CreateSolid16TiffWithExif(
        string fileName,
        int width,
        int height,
        ushort r,
        ushort g,
        ushort b,
        ushort orientation,
        string make,
        string model,
        string dateTimeOriginal)
    {
        var path = Path.Combine(_tempDir, fileName);
        var data = new ushort[width * height * 3];
        for (var i = 0; i < data.Length; i += 3)
        {
            data[i] = r;
            data[i + 1] = g;
            data[i + 2] = b;
        }

        var settings = new PixelReadSettings((uint)width, (uint)height, StorageType.Quantum, PixelMapping.RGB);
        using var image = new MagickImage();
        image.ReadPixels(data, settings);

        image.Orientation = (OrientationType)orientation;
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, orientation);
        exif.SetValue(ExifTag.Make, make);
        exif.SetValue(ExifTag.Model, model);
        exif.SetValue(ExifTag.DateTimeOriginal, dateTimeOriginal);
        image.SetProfile(exif);

        image.Format = MagickFormat.Tiff;
        image.Depth = 16;
        image.Write(path);
        return path;
    }

    private string CreateJpegWithExif(
        string fileName,
        int width,
        int height,
        byte r,
        byte g,
        byte b,
        ushort orientation,
        string make,
        string model,
        string dateTimeOriginal)
    {
        var path = Path.Combine(_tempDir, fileName);
        using var image = new MagickImage(MagickColor.FromRgb(r, g, b), (uint)width, (uint)height);

        image.Orientation = (OrientationType)orientation;
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, orientation);
        exif.SetValue(ExifTag.Make, make);
        exif.SetValue(ExifTag.Model, model);
        exif.SetValue(ExifTag.DateTimeOriginal, dateTimeOriginal);
        image.SetProfile(exif);

        image.Format = MagickFormat.Jpeg;
        image.Quality = 100;
        image.Write(path);
        return path;
    }

    private static void AssertPixelBgra(byte[] bgra, byte expectedR, byte expectedG, byte expectedB, int tolerance)
    {
        Assert.InRange(bgra[0], Math.Max(0, expectedB - tolerance), Math.Min(255, expectedB + tolerance));
        Assert.InRange(bgra[1], Math.Max(0, expectedG - tolerance), Math.Min(255, expectedG + tolerance));
        Assert.InRange(bgra[2], Math.Max(0, expectedR - tolerance), Math.Min(255, expectedR + tolerance));
        Assert.Equal(255, bgra[3]);
    }

    private sealed class SyncProgress(List<CompositeProgress> target) : IProgress<CompositeProgress>
    {
        public void Report(CompositeProgress value) => target.Add(value);
    }

    private sealed class ActionProgress(Action<CompositeProgress> callback) : IProgress<CompositeProgress>
    {
        public void Report(CompositeProgress value) => callback(value);
    }
}
