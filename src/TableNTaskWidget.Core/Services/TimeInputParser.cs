namespace TableNTaskWidget.Core.Services;

public static class TimeInputParser
{
    public static bool TryParseFlexibleTime(string? raw, out TimeOnly? result, out string formatted)
    {
        result = null;
        formatted = string.Empty;

        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        var s = raw.Trim().Replace('.', ':');

        // Explicit HH:mm or H:m format
        if (s.Contains(':'))
        {
            var parts = s.Split(':');
            if (parts.Length != 2) return false;
            if (!int.TryParse(parts[0], out var hh) || !int.TryParse(parts[1], out var mm)) return false;
            if (hh is < 0 or > 23 || mm is < 0 or > 59) return false;

            result = new TimeOnly(hh, mm);
            formatted = $"{hh:D2}:{mm:D2}";
            return true;
        }

        // Digits only (e.g., 1430, 0930, 930, 9, 14)
        if (!s.All(char.IsDigit))
        {
            return false;
        }

        if (s.Length == 4)
        {
            var hh = int.Parse(s[..2]);
            var mm = int.Parse(s[2..4]);
            if (hh is < 0 or > 23 || mm is < 0 or > 59) return false;
            result = new TimeOnly(hh, mm);
            formatted = $"{hh:D2}:{mm:D2}";
            return true;
        }

        if (s.Length == 3)
        {
            var hh = int.Parse(s[..1]);
            var mm = int.Parse(s[1..3]);
            if (hh is < 0 or > 9 || mm is < 0 or > 59) return false;
            result = new TimeOnly(hh, mm);
            formatted = $"{hh:D2}:{mm:D2}";
            return true;
        }

        if (s.Length is 1 or 2)
        {
            var hh = int.Parse(s);
            if (hh is < 0 or > 23) return false;
            result = new TimeOnly(hh, 0);
            formatted = $"{hh:D2}:00";
            return true;
        }

        return false;
    }
}
