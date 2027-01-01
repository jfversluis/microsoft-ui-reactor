namespace Microsoft.UI.Reactor.Parity;

/// <summary>V-12 (1): a per-launch time-zone offset that puts the app's local clock at a target hour, fixing the hour and
/// the date within one run (spec 909 V-12, T13, U3) — not the minutes. The zone is an IANA fixed offset
/// (<c>Etc/GMT-10</c> is UTC+10: the sign is inverted by convention).</summary>
public static class ClockFixture
{
    /// <summary>The whole-hour offset from UTC that makes <paramref name="utcNow"/>'s local hour <paramref name="targetHour"/>,
    /// within the range the Etc/GMT zones cover (−12…+14).</summary>
    public static int OffsetHours(DateTime utcNow, int targetHour)
    {
        var offset = ((targetHour - utcNow.Hour) % 24 + 24) % 24; // 0…23
        return offset > 14 ? offset - 24 : offset;
    }

    public static string IanaZone(int offsetHours) =>
        offsetHours == 0 ? "Etc/UTC" : $"Etc/GMT{(offsetHours > 0 ? "-" : "+")}{Math.Abs(offsetHours)}";
}
