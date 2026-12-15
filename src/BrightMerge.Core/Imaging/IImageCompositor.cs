using BrightMerge.Core.Models;

namespace BrightMerge.Core.Imaging;

/// <summary>
/// 合成処理の結果データを抽象化する契約です（高階調バッファおよびメタデータを保持）。
/// </summary>
public interface ICompositeResult : IDisposable
{
    /// <summary>合成結果の幅（ピクセル）。</summary>
    int Width { get; }

    /// <summary>合成結果の高さ（ピクセル）。</summary>
    int Height { get; }

    /// <summary>実際に合成へ使用されたフレーム数。</summary>
    int MergedFrameCount { get; }

    /// <summary>解像度不一致などによりスキップされたファイル名一覧。</summary>
    IReadOnlyList<string> SkippedFiles { get; }

    /// <summary>EXIF 引き継ぎ元となる基準フレームのファイルパス。</summary>
    string? ReferenceFramePath { get; }
}

/// <summary>
/// 連番画像を逐次ストリーミング合成するエンジンの契約を定義します。
/// </summary>
public interface IImageCompositor
{
    /// <summary>
    /// 有効なフレーム群を指定オプションで非同期に合成します。
    /// </summary>
    /// <param name="frames">入力フレーム一覧。</param>
    /// <param name="options">合成設定。</param>
    /// <param name="progress">進捗通知レシーバー。</param>
    /// <param name="cancellationToken">キャンセルトークン。</param>
    /// <returns>合成結果。</returns>
    Task<ICompositeResult> ComposeAsync(
        IReadOnlyList<ImageFrame> frames,
        CompositeOptions options,
        IProgress<CompositeProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
