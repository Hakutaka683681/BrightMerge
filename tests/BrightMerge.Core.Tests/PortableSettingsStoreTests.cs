using BrightMerge.Core.Configuration;
using BrightMerge.Core.Models;

namespace BrightMerge.Core.Tests;

public sealed class PortableSettingsStoreTests : IDisposable
{
    private readonly string _tempDir;

    public PortableSettingsStoreTests()
    {
        _tempDir = Path.Combine(
            Path.GetTempPath(),
            "BrightMergeSettingsTests_" + Guid.NewGuid().ToString("N"));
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
    public void SaveAndLoad_RoundTripsAllSettings()
    {
        var path = Path.Combine(_tempDir, "settings.json");
        var original = new AppSettings
        {
            SelectedPreset = ScenePresetType.Fireworks,
            SelectedMode = CompositeMode.Average,
            LightenThreshold = 0.15,
            SortOrder = FrameSortOrder.CapturedAtAscending,
            AutoOrient = false,
            SkipMismatchedResolution = false,
            ExportFormat = ExportFormat.Tiff16,
            JpegQuality = 88,
            PreserveExif = false,
            LastInputDirectory = @"C:\Stars\Input",
            LastExportDirectory = @"C:\Stars\Output",
            WindowWidth = 1440,
            WindowHeight = 900,
            IsMaximized = true,
            EnableCometMode = true,
            CometDirection = CometFadeDirection.BothEnds,
            CometFadeStrength = 0.70,
            CometFadeCurve = 2.25,
            EnableGapFilling = true,
            GapFillMaxSize = 24,
            GapFillThreshold = 0.12,
            GapFillStrength = 0.75
        };

        var saved = PortableSettingsStore.TrySave(path, original);
        Assert.True(saved);
        Assert.True(File.Exists(path));

        var loaded = PortableSettingsStore.Load(path);
        Assert.Equal(ScenePresetType.Fireworks, loaded.SelectedPreset);
        Assert.Equal(CompositeMode.Average, loaded.SelectedMode);
        Assert.Equal(0.15, loaded.LightenThreshold, precision: 4);
        Assert.Equal(FrameSortOrder.CapturedAtAscending, loaded.SortOrder);
        Assert.False(loaded.AutoOrient);
        Assert.False(loaded.SkipMismatchedResolution);
        Assert.Equal(ExportFormat.Tiff16, loaded.ExportFormat);
        Assert.Equal(88, loaded.JpegQuality);
        Assert.False(loaded.PreserveExif);
        Assert.Equal(@"C:\Stars\Input", loaded.LastInputDirectory);
        Assert.Equal(@"C:\Stars\Output", loaded.LastExportDirectory);
        Assert.Equal(1440, loaded.WindowWidth);
        Assert.Equal(900, loaded.WindowHeight);
        Assert.True(loaded.IsMaximized);
        Assert.True(loaded.EnableCometMode);
        Assert.Equal(CometFadeDirection.BothEnds, loaded.CometDirection);
        Assert.Equal(0.70, loaded.CometFadeStrength, precision: 4);
        Assert.Equal(2.25, loaded.CometFadeCurve, precision: 4);
        Assert.True(loaded.EnableGapFilling);
        Assert.Equal(24, loaded.GapFillMaxSize);
        Assert.Equal(0.12, loaded.GapFillThreshold, precision: 4);
        Assert.Equal(0.75, loaded.GapFillStrength, precision: 4);
    }

    [Fact]
    public void Load_MissingOrCorruptedFile_ReturnsNormalizedDefaults()
    {
        var missingPath = Path.Combine(_tempDir, "missing.json");
        var missing = PortableSettingsStore.Load(missingPath);
        Assert.Equal(CompositeMode.Lighten, missing.SelectedMode);
        Assert.Equal(95, missing.JpegQuality);
        Assert.Equal(1360, missing.WindowWidth);

        var corruptPath = Path.Combine(_tempDir, "corrupt.json");
        File.WriteAllText(corruptPath, "{ not valid json !!!");
        var corrupt = PortableSettingsStore.Load(corruptPath);
        Assert.Equal(CompositeMode.Lighten, corrupt.SelectedMode);
        Assert.Equal(ExportFormat.Jpeg, corrupt.ExportFormat);
    }

    [Fact]
    public void Normalize_ClampsInvalidValues()
    {
        var settings = new AppSettings
        {
            SelectedPreset = (ScenePresetType)999,
            SelectedMode = (CompositeMode)999,
            LightenThreshold = 2.5,
            SortOrder = (FrameSortOrder)999,
            ExportFormat = (ExportFormat)999,
            JpegQuality = 500,
            WindowWidth = 200,
            WindowHeight = double.NaN,
            CometDirection = (CometFadeDirection)999,
            CometFadeStrength = 9.0,
            CometFadeCurve = double.NaN,
            GapFillMaxSize = 999,
            GapFillThreshold = 5.0,
            GapFillStrength = -1.0
        };

        settings.Normalize();

        Assert.Equal(ScenePresetType.StarTrail, settings.SelectedPreset);
        Assert.Equal(CompositeMode.Lighten, settings.SelectedMode);
        Assert.Equal(CompositeOptions.MaxLightenThreshold, settings.LightenThreshold, precision: 4);
        Assert.Equal(FrameSortOrder.FileNameAscending, settings.SortOrder);
        Assert.Equal(ExportFormat.Jpeg, settings.ExportFormat);
        Assert.Equal(100, settings.JpegQuality);
        Assert.Equal(1360, settings.WindowWidth);
        Assert.Equal(840, settings.WindowHeight);
        Assert.Equal(CometFadeDirection.TailToHead, settings.CometDirection);
        Assert.Equal(CometOptions.MaxStrength, settings.CometFadeStrength, precision: 4);
        Assert.Equal(CometOptions.DefaultCurve, settings.CometFadeCurve, precision: 4);
        Assert.Equal(GapFillOptions.MaxGapSizeLimit, settings.GapFillMaxSize);
        Assert.Equal(GapFillOptions.MaxThreshold, settings.GapFillThreshold, precision: 4);
        Assert.Equal(GapFillOptions.MinStrength, settings.GapFillStrength, precision: 4);
    }
}
