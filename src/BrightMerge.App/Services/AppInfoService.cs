using System.IO;
using System.Reflection;

namespace BrightMerge.App.Services;

/// <summary>
/// アプリケーション名・バージョン・ポータブル設定ファイルパス等の基本情報を提供します。
/// </summary>
public static class AppInfoService
{
    /// <summary>アプリケーション製品名。</summary>
    public const string ProductName = "BrightMerge";

    /// <summary>アセンブリに埋め込まれたバージョン文字列。</summary>
    public static string Version { get; } = ResolveVersion();

    /// <summary>実行ファイルが配置されているベースディレクトリ（SingleFile 配布対応）。</summary>
    public static string BaseDirectory => AppContext.BaseDirectory;

    /// <summary>.exe と同階層に保存するポータブル設定ファイルのパス。</summary>
    public static string SettingsFilePath => Path.Combine(BaseDirectory, "settings.json");

    private static string ResolveVersion()
    {
        var assembly = typeof(AppInfoService).Assembly;
        var infoAttr = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        if (!string.IsNullOrWhiteSpace(infoAttr?.InformationalVersion))
        {
            var raw = infoAttr.InformationalVersion.Trim();
            var plusIndex = raw.IndexOf('+');
            return plusIndex > 0 ? raw[..plusIndex] : raw;
        }

        var assemblyVersion = assembly.GetName().Version;
        return assemblyVersion is not null
            ? $"{assemblyVersion.Major}.{assemblyVersion.Minor}.{assemblyVersion.Build}"
            : "0.1.0";
    }
}
