using System.Globalization;

namespace CozyCouch.Core.Library;

/// <summary>How long ago something was, in the short form the title page shows ("5 min ago").</summary>
public static class RelativeTime
{
    /// <summary>
    /// "just now" under a minute (and for a time in the future), then minutes, hours and days, each rounded down. After
    /// 60 days the date itself, "2026-09-01", because "73 d ago" no longer helps.
    /// </summary>
    public static string Format(DateTimeOffset at, DateTimeOffset now)
    {
        var ago = now - at;
        if (ago < TimeSpan.FromMinutes(1)) return "just now";
        if (ago < TimeSpan.FromHours(1)) return string.Create(CultureInfo.InvariantCulture, $"{(int)ago.TotalMinutes} min ago");
        if (ago < TimeSpan.FromDays(1)) return string.Create(CultureInfo.InvariantCulture, $"{(int)ago.TotalHours} h ago");
        if ((int)ago.TotalDays <= 60) return string.Create(CultureInfo.InvariantCulture, $"{(int)ago.TotalDays} d ago");

        return at.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
