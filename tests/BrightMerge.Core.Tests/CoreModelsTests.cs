using System.Reflection;
using BrightMerge.Core.Models;

namespace BrightMerge.Core.Tests;

public sealed class CoreModelsTests
{
    [Fact]
    public void CompositeOptions_HasExpectedDefaults()
    {
        var options = new CompositeOptions();

        Assert.Equal(CompositeMode.Lighten, options.Mode);
        Assert.Equal(ScenePresetType.StarTrail, options.Preset);
        Assert.True(options.AutoOrient);
        Assert.True(options.SkipMismatchedResolution);
    }

    [Fact]
    public void CompositeProgress_CalculatesPercentageCorrectly()
    {
        var half = new CompositeProgress(5, 10, "IMG_0005.JPG");
        var empty = new CompositeProgress(0, 0, string.Empty);

        Assert.Equal(50.0, half.Percentage, precision: 4);
        Assert.Equal(0.0, empty.Percentage, precision: 4);
    }

    [Fact]
    public void ImageFrame_InitializesPropertiesAndDefaults()
    {
        var frame = new ImageFrame(@"C:\Photos\Stars\DSC_0001.JPG");

        Assert.Equal(@"C:\Photos\Stars\DSC_0001.JPG", frame.FilePath);
        Assert.Equal("DSC_0001.JPG", frame.FileName);
        Assert.True(frame.IsEnabled);
    }

    [Fact]
    public void CoreAssembly_HasExpectedVersion()
    {
        var infoAttr = typeof(CompositeOptions).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>();

        Assert.NotNull(infoAttr);
        Assert.Equal("0.3.0", infoAttr.InformationalVersion);
    }

    [Fact]
    public void ScenePresetCatalog_ReturnsExpectedDefaults()
    {
        var star = ScenePresetCatalog.GetDefault(ScenePresetType.StarTrail);
        var longExp = ScenePresetCatalog.GetDefault(ScenePresetType.LongExposure);

        Assert.Equal(4, ScenePresetCatalog.All.Count);
        Assert.Equal(CompositeMode.Lighten, star.DefaultMode);
        Assert.Equal(CompositeMode.Average, longExp.DefaultMode);
    }
}
