namespace BrightMerge.Core.Models;

/// <summary>
/// 合成処理の進捗状況を通知するためのデータ構造です。
/// </summary>
/// <param name="ProcessedCount">処理済みフレーム数。</param>
/// <param name="TotalCount">処理対象の総フレーム数。</param>
/// <param name="CurrentFileName">現在処理中のファイル名。</param>
public readonly record struct CompositeProgress(int ProcessedCount, int TotalCount, string CurrentFileName)
{
    /// <summary>進捗率（0.0〜100.0%）。</summary>
    public double Percentage => TotalCount > 0
        ? Math.Clamp((double)ProcessedCount / TotalCount * 100.0, 0.0, 100.0)
        : 0.0;
}
