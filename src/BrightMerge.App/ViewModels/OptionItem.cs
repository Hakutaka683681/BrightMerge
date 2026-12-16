namespace BrightMerge.App.ViewModels;

/// <summary>
/// コンボボックス選択肢の表示名と値のペアを表します。
/// </summary>
public sealed record OptionItem<T>(T Value, string DisplayName);
