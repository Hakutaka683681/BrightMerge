namespace BrightMerge.App.Views;

/// <summary>
/// 中央プレビュー領域の表示モードを表します。
/// </summary>
public enum PreviewDisplayMode
{
    /// <summary>選択中の1枚を単体確認するモード。</summary>
    SingleFrame,

    /// <summary>合成結果（進行中スナップショット含む）を表示するモード。</summary>
    CompositeResult,

    /// <summary>基準コマ（Before）と合成結果（After）をスライダーで比較するモード。</summary>
    BeforeAfterSplit
}
