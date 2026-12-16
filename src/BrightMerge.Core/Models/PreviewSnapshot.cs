namespace BrightMerge.Core.Models;

/// <summary>
/// 合成途中のリアルタイムプレビュー表示用スナップショット（BGRA32 形式）を保持します。
/// </summary>
/// <param name="Width">スナップショット画像の幅（ピクセル）。</param>
/// <param name="Height">スナップショット画像の高さ（ピクセル）。</param>
/// <param name="Bgra32Pixels">BGRA32 ピクセル配列。</param>
/// <param name="MergedFrameCount">このスナップショット時点の合成済みフレーム数。</param>
public sealed record PreviewSnapshot(
    int Width,
    int Height,
    byte[] Bgra32Pixels,
    int MergedFrameCount);
