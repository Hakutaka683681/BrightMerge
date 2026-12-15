using BrightMerge.Core.Imaging;

namespace BrightMerge.Core.Export;

/// <summary>
/// 合成結果を指定フォーマットで画像ファイルへ書き出すエクスポーターの契約です。
/// </summary>
public interface IImageExporter
{
    /// <summary>
    /// 合成結果を指定パスへ非同期に書き出します。
    /// </summary>
    Task ExportAsync(
        ICompositeResult result,
        string outputPath,
        ExportOptions options,
        CancellationToken cancellationToken = default);
}
