using TableNTaskWidget.Core.Models;

namespace TableNTaskWidget.Core.Services;

public sealed record BlockSwatch(string Name, string FillHex, string TextHex);

public static class BlockColorPalette
{
    public const string DefaultTextOnDark = "#FAF5EB";
    public const string DefaultTextOnLight = "#2B2118";

    public static IReadOnlyList<BlockSwatch> Swatches { get; } =
    [
        new BlockSwatch("Terracotta", "#9C4A38", DefaultTextOnDark),
        new BlockSwatch("Slate Teal", "#2E5E6E", DefaultTextOnDark),
        new BlockSwatch("Moss Sage", "#4C6B3B", DefaultTextOnDark),
        new BlockSwatch("Burnt Ochre", "#A6622A", DefaultTextOnDark),
        new BlockSwatch("Muted Plum", "#6E4360", DefaultTextOnDark),
        new BlockSwatch("Warm Cobalt", "#3D5580", DefaultTextOnDark),
        new BlockSwatch("Olive Bronze", "#6E6833", DefaultTextOnDark),
        new BlockSwatch("Dusty Rose", "#8F4B57", DefaultTextOnDark),
        new BlockSwatch("Pine Spruce", "#2F6357", DefaultTextOnDark),
        new BlockSwatch("Espresso Umber", "#634B3A", DefaultTextOnDark)
    ];

    public static bool AreTouching(
        ScheduleEntry a,
        ScheduleEntry b,
        IReadOnlyList<DayOfWeek> orderedActiveDays)
    {
        if (ReferenceEquals(a, b) || (!string.IsNullOrEmpty(a.Id) && a.Id == b.Id))
        {
            return false;
        }

        // Same day: vertically adjacent or overlapping
        if (a.DayOfWeek == b.DayOfWeek)
        {
            return a.EndSlotIndex + 1 >= b.StartSlotIndex &&
                   b.EndSlotIndex + 1 >= a.StartSlotIndex;
        }

        // Adjacent active day columns with overlapping slot rows
        var idxA = IndexOfDay(orderedActiveDays, a.DayOfWeek);
        var idxB = IndexOfDay(orderedActiveDays, b.DayOfWeek);
        if (idxA >= 0 && idxB >= 0 && Math.Abs(idxA - idxB) == 1)
        {
            return a.StartSlotIndex <= b.EndSlotIndex &&
                   b.StartSlotIndex <= a.EndSlotIndex;
        }

        return false;
    }

    public static BlockSwatch PickNonTouchingSwatch(string seedKey, IEnumerable<string> neighborFillHexes)
    {
        var used = new HashSet<string>(
            neighborFillHexes.Where(h => !string.IsNullOrWhiteSpace(h)),
            StringComparer.OrdinalIgnoreCase);

        var startIndex = (int)(ComputeFnv1aHash(seedKey) % (uint)Swatches.Count);

        for (var offset = 0; offset < Swatches.Count; offset++)
        {
            var candidate = Swatches[(startIndex + offset) % Swatches.Count];
            if (!used.Contains(candidate.FillHex))
            {
                return candidate;
            }
        }

        // Fallback if a single cell somehow touches > 10 neighbors
        return Swatches[startIndex];
    }

    public static string PickNonTouchingColor(string seedKey, IEnumerable<string> neighborFillHexes) =>
        PickNonTouchingSwatch(seedKey, neighborFillHexes).FillHex;

    public static Dictionary<string, BlockSwatch> ResolveBoardColors(
        IReadOnlyList<ScheduleEntry> entries,
        IReadOnlyList<DayOfWeek> activeDays)
    {
        var orderedDays = activeDays.Count > 0
            ? activeDays.Distinct().OrderBy(SlotSelectionMerger.DaySortOrder).ToList()
            : [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

        var orderedEntries = entries
            .OrderBy(e => SlotSelectionMerger.DaySortOrder(e.DayOfWeek))
            .ThenBy(e => e.StartSlotIndex)
            .ThenBy(e => e.Id, StringComparer.Ordinal)
            .ToList();

        var assigned = new Dictionary<string, BlockSwatch>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in orderedEntries)
        {
            var neighborHexes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var other in orderedEntries)
            {
                if (!AreTouching(entry, other, orderedDays)) continue;
                if (!string.IsNullOrWhiteSpace(other.Id) && assigned.TryGetValue(other.Id, out var nSwatch))
                {
                    neighborHexes.Add(nSwatch.FillHex);
                }
            }

            BlockSwatch chosen;
            if (!string.IsNullOrWhiteSpace(entry.ColorOverride) &&
                !neighborHexes.Contains(entry.ColorOverride.Trim()))
            {
                var overrideHex = entry.ColorOverride.Trim();
                chosen = FindByHex(overrideHex)
                         ?? new BlockSwatch("Custom", overrideHex, GetTextColorForHex(overrideHex));
            }
            else
            {
                var seed = $"{entry.Title.Trim().ToLowerInvariant()}|{entry.CategoryKey.Trim().ToLowerInvariant()}";
                chosen = PickNonTouchingSwatch(seed, neighborHexes);
            }

            if (!string.IsNullOrWhiteSpace(entry.Id))
            {
                assigned[entry.Id] = chosen;
            }
        }

        return assigned;
    }

    public static BlockSwatch? FindByHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        return Swatches.FirstOrDefault(s => string.Equals(s.FillHex, hex.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public static string GetTextColorForHex(string fillHex)
    {
        if (!TryParseRgb(fillHex, out var r, out var g, out var b))
        {
            return DefaultTextOnDark;
        }

        // WCAG relative luminance estimate
        var luminance = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
        return luminance > 0.58 ? DefaultTextOnLight : DefaultTextOnDark;
    }

    private static bool TryParseRgb(string hex, out byte r, out byte g, out byte b)
    {
        r = g = b = 0;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var clean = hex.Trim().TrimStart('#');
        if (clean.Length != 6) return false;
        return byte.TryParse(clean[0..2], System.Globalization.NumberStyles.HexNumber, null, out r) &&
               byte.TryParse(clean[2..4], System.Globalization.NumberStyles.HexNumber, null, out g) &&
               byte.TryParse(clean[4..6], System.Globalization.NumberStyles.HexNumber, null, out b);
    }

    private static int IndexOfDay(IReadOnlyList<DayOfWeek> orderedDays, DayOfWeek day)
    {
        for (var i = 0; i < orderedDays.Count; i++)
        {
            if (orderedDays[i] == day) return i;
        }
        return -1;
    }

    private static uint ComputeFnv1aHash(string input)
    {
        uint hash = 2166136261;
        foreach (var ch in input)
        {
            hash ^= ch;
            hash *= 16777619;
        }
        return hash;
    }
}
