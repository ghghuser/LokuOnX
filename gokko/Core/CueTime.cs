using System.Globalization;

namespace Gokko.Core;

/// <summary>時刻（時:分:秒）と経過時間（秒・分:秒・時:分:秒）の読み書き。全角の数字・コロンも受け付ける。</summary>
public static class CueTime
{
    private static bool Split(string? text, out int[] parts)
    {
        parts = Array.Empty<int>();
        var s = (text ?? "").Normalize(System.Text.NormalizationForm.FormKC).Trim();
        if (s.Length == 0) return false;
        var items = s.Split(':');
        if (items.Length > 3) return false;
        var list = new int[items.Length];
        for (var i = 0; i < items.Length; i++)
            if (items[i].Length > 6 || !int.TryParse(items[i], NumberStyles.None, CultureInfo.InvariantCulture, out list[i])) return false;
        parts = list;
        return true;
    }

    /// <summary>「19:00」「19:00:30」を 0時からの秒へ。</summary>
    public static bool TryParseClock(string? text, out int seconds)
    {
        seconds = 0;
        if (!Split(text, out var p) || p.Length < 2) return false;
        var h = p[0];
        var m = p[1];
        var s = p.Length > 2 ? p[2] : 0;
        if (h > 23 || m > 59 || s > 59) return false;
        seconds = h * 3600 + m * 60 + s;
        return true;
    }

    /// <summary>「90」（秒）「1:30」（分:秒）「1:02:03」（時:分:秒）を秒へ。</summary>
    public static bool TryParseSpan(string? text, out int seconds)
    {
        seconds = 0;
        if (!Split(text, out var p)) return false;
        for (var i = 1; i < p.Length; i++) if (p[i] > 59) return false;
        long total = 0;
        foreach (var v in p) total = total * 60 + v;
        if (total > CueRow.MaxElapsed) return false;
        seconds = (int)total;
        return true;
    }

    public static string Clock(int seconds) => $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";

    /// <summary>1時間未満は m:ss、以上は h:mm:ss。</summary>
    public static string Span(double seconds)
    {
        var t = (long)Math.Max(0, Math.Floor(seconds));
        return t >= 3600 ? $"{t / 3600}:{t / 60 % 60:00}:{t % 60:00}" : $"{t / 60}:{t % 60:00}";
    }

    /// <summary>時刻の条件が成立する日時。進行の開始（の少し前）以降で、最初にその時刻になる日時。</summary>
    public static DateTime NextClock(DateTime sessionStart, int clockSeconds)
    {
        var t = sessionStart.Date.AddSeconds(clockSeconds);
        return t < sessionStart.AddSeconds(-2) ? t.AddDays(1) : t;
    }
}
