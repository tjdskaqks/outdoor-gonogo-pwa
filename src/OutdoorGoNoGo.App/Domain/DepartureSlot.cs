namespace OutdoorGoNoGo.App.Domain;

public sealed record DepartureSlotOption(string Slug, string LabelKo, DateTimeOffset DepartureKst);

public static class DepartureSlot
{
    private static readonly TimeSpan KstOffset = TimeSpan.FromHours(9);

    public static readonly string[] ValidSlugs = ["now", "today15", "tomorrow06", "tomorrow09", "tomorrow14"];

    public static string NormalizeSlug(string? slug, DateTimeOffset nowUtc)
    {
        var kstNow = nowUtc.ToOffset(KstOffset);
        if (string.Equals(slug, "today15", StringComparison.OrdinalIgnoreCase))
        {
            return IsToday15Available(kstNow) ? "today15" : "now";
        }

        if (string.Equals(slug, "tomorrow06", StringComparison.OrdinalIgnoreCase))
        {
            return "tomorrow06";
        }

        if (string.Equals(slug, "tomorrow09", StringComparison.OrdinalIgnoreCase))
        {
            return "tomorrow09";
        }

        if (string.Equals(slug, "tomorrow14", StringComparison.OrdinalIgnoreCase))
        {
            return "tomorrow14";
        }

        return "now";
    }

    public static DateTimeOffset ResolveKst(string? slug, DateTimeOffset nowUtc)
    {
        var kstNow = nowUtc.ToOffset(KstOffset);
        var normalized = NormalizeSlug(slug, nowUtc);
        var today = new DateTimeOffset(kstNow.Year, kstNow.Month, kstNow.Day, 0, 0, 0, KstOffset);

        return normalized switch
        {
            "today15" => today.AddHours(15),
            "tomorrow06" => today.AddDays(1).AddHours(6),
            "tomorrow09" => today.AddDays(1).AddHours(9),
            "tomorrow14" => today.AddDays(1).AddHours(14),
            _ => kstNow
        };
    }

    public static IReadOnlyList<DepartureSlotOption> GetOptions(DateTimeOffset nowUtc)
    {
        var kstNow = nowUtc.ToOffset(KstOffset);
        var today = new DateTimeOffset(kstNow.Year, kstNow.Month, kstNow.Day, 0, 0, 0, KstOffset);
        var tomorrow = today.AddDays(1);

        List<DepartureSlotOption> options =
        [
            new("now", "지금", kstNow)
        ];

        if (IsToday15Available(kstNow))
        {
            options.Add(new("today15", "오늘 15시", today.AddHours(15)));
        }

        options.Add(new("tomorrow06", "내일 06시", tomorrow.AddHours(6)));
        options.Add(new("tomorrow09", "내일 09시", tomorrow.AddHours(9)));
        options.Add(new("tomorrow14", "내일 14시", tomorrow.AddHours(14)));

        return options;
    }

    private static bool IsToday15Available(DateTimeOffset kstNow) => kstNow.Hour < 15;
}
