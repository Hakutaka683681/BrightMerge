using System.Text.Json;
using System.Text.Json.Serialization;

namespace BrightMerge.Core.Configuration;

/// <summary>
/// <see cref="AppSettings"/> を JSON ファイルへポータブルに読み書きするユーティリティです。
/// </summary>
public static class PortableSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// 指定されたパスから設定を読み込みます。未存在や破損時は既定値を返します。
    /// </summary>
    public static AppSettings Load(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            var defaults = new AppSettings();
            defaults.Normalize();
            return defaults;
        }

        try
        {
            var json = File.ReadAllText(filePath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions) ?? new AppSettings();
            loaded.Normalize();
            return loaded;
        }
        catch
        {
            var fallback = new AppSettings();
            fallback.Normalize();
            return fallback;
        }
    }

    /// <summary>
    /// 指定されたパスへ設定を保存します。書込権限エラー等が発生しても例外を送出せず false を返します。
    /// </summary>
    public static bool TrySave(string filePath, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (string.IsNullOrWhiteSpace(filePath))
        {
            return false;
        }

        try
        {
            settings.Normalize();

            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(settings, SerializerOptions);
            File.WriteAllText(filePath, json);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
