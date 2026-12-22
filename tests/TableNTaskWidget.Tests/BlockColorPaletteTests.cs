using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using Xunit;

namespace TableNTaskWidget.Tests;

public class BlockColorPaletteTests
{
    private static readonly DayOfWeek[] Week =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday
    ];

    [Fact]
    public void Swatches_HasTenDistinctColors()
    {
        Assert.Equal(10, BlockColorPalette.Swatches.Count);
        Assert.Equal(10, BlockColorPalette.Swatches.Select(s => s.FillHex).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void AreTouching_DetectsVerticalAndHorizontalAdjacency()
    {
        var a = new ScheduleEntry { Id = "a", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 1, EndSlotIndex = 2 };
        var verticalNeighbor = new ScheduleEntry { Id = "b", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 3, EndSlotIndex = 3 };
        var horizontalNeighbor = new ScheduleEntry { Id = "c", DayOfWeek = DayOfWeek.Tuesday, StartSlotIndex = 2, EndSlotIndex = 4 };
        var distant = new ScheduleEntry { Id = "d", DayOfWeek = DayOfWeek.Wednesday, StartSlotIndex = 1, EndSlotIndex = 2 };
        var verticalGap = new ScheduleEntry { Id = "e", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 4, EndSlotIndex = 5 };

        Assert.True(BlockColorPalette.AreTouching(a, verticalNeighbor, Week));
        Assert.True(BlockColorPalette.AreTouching(a, horizontalNeighbor, Week));
        Assert.False(BlockColorPalette.AreTouching(a, distant, Week));
        Assert.False(BlockColorPalette.AreTouching(a, verticalGap, Week));
    }

    [Fact]
    public void ResolveBoardColors_PreventsTouchingColorsOnDenseGrid()
    {
        var entries = new List<ScheduleEntry>();
        var id = 1;
        foreach (var day in Week)
        {
            for (var slot = 1; slot <= 6; slot++)
            {
                entries.Add(new ScheduleEntry
                {
                    Id = $"e{id++}",
                    DayOfWeek = day,
                    StartSlotIndex = slot,
                    EndSlotIndex = slot,
                    Title = "Same Title",
                    CategoryKey = "study"
                });
            }
        }

        var colors = BlockColorPalette.ResolveBoardColors(entries, Week);

        for (var i = 0; i < entries.Count; i++)
        {
            for (var j = i + 1; j < entries.Count; j++)
            {
                if (BlockColorPalette.AreTouching(entries[i], entries[j], Week))
                {
                    Assert.NotEqual(colors[entries[i].Id].FillHex, colors[entries[j].Id].FillHex);
                }
            }
        }
    }

    [Fact]
    public void ResolveBoardColors_OverridesTouchingManualColorCollision()
    {
        var sameHex = BlockColorPalette.Swatches[0].FillHex;
        var entries = new List<ScheduleEntry>
        {
            new() { Id = "a", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 1, EndSlotIndex = 2, Title = "A", ColorOverride = sameHex },
            new() { Id = "b", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 3, EndSlotIndex = 4, Title = "B", ColorOverride = sameHex }
        };

        var colors = BlockColorPalette.ResolveBoardColors(entries, Week);

        Assert.Equal(sameHex, colors["a"].FillHex);
        Assert.NotEqual(sameHex, colors["b"].FillHex);
    }
}
