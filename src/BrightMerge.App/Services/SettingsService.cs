using BrightMerge.Core.Configuration;

namespace BrightMerge.App.Services;

/// <summary>
/// 実行ファイルと同階層の `settings.json` を読み書きするサービスです。
/// </summary>
public sealed class SettingsService
{
    private readonly string _settingsFilePath;

    public SettingsService()
        : this(AppInfoService.SettingsFilePath)
    {
    }

    public SettingsService(string settingsFilePath)
    {
        _settingsFilePath = settingsFilePath;
    }

    public AppSettings Load() => PortableSettingsStore.Load(_settingsFilePath);

    public bool Save(AppSettings settings) => PortableSettingsStore.TrySave(_settingsFilePath, settings);
}
