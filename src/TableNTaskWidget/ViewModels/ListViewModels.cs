using System.Windows;
using System.Windows.Media;
using TableNTaskWidget.Core.Models;

namespace TableNTaskWidget.ViewModels;

public sealed class TaskRowViewModel
{
    public required TaskItem Task { get; init; }
    public required string Title { get; init; }
    public required string TaskType { get; init; }
    public required SolidColorBrush TaskTypeBrush { get; init; }
    public required SolidColorBrush TaskTypeTextBrush { get; init; }
    public required bool HasCategory { get; init; }
    public required string CategoryName { get; init; }
    public required SolidColorBrush CategoryBrush { get; init; }
    public required SolidColorBrush CategoryTextBrush { get; init; }
    public required bool HasLinkedEntry { get; init; }
    public required string LinkedEntryLabel { get; init; }
    public required bool IsHighPriority { get; init; }
    public required bool IsCompleted { get; init; }
    public required bool IsOverdue { get; init; }
    public required bool IsDueTodayOrSoon { get; init; }
    public required string DeadlineText { get; init; }
    public TextDecorationCollection? TitleDecorations { get; init; }
    public required string StatusBrushKey { get; init; }
    public string PriorityText => IsHighPriority ? "High" : string.Empty;
}

public sealed class ComboOption
{
    public string Key { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public override string ToString() => Label;
}
