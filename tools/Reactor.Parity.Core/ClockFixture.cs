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

    /// <summary>A Windows zone without daylight saving per whole-hour offset, for <c>tzutil /s</c>: Windows' .NET ignores
    /// <c>TZ</c>, and moving the clock instead doesn't hold on a hosted runner (5-1, run 53179472509: <c>Set-Date</c>
    /// read back 10:26, and the app, launched after it, still rendered the real hour — the VM's time sync puts it back).</summary>
    public static string WindowsZone(int offsetHours) => offsetHours switch
    {
        -12 => "Dateline Standard Time",
        -11 => "UTC-11",
        -10 => "Hawaiian Standard Time",
        -9 => "UTC-09",
        -8 => "UTC-08",
        -7 => "US Mountain Standard Time",
        -6 => "Central America Standard Time",
        -5 => "SA Pacific Standard Time",
        -4 => "SA Western Standard Time",
        -3 => "SA Eastern Standard Time",
        -2 => "UTC-02",
        -1 => "Cape Verde Standard Time",
        0 => "UTC",
        1 => "W. Central Africa Standard Time",
        2 => "South Africa Standard Time",
        3 => "Arab Standard Time",
        4 => "Arabian Standard Time",
        5 => "West Asia Standard Time",
        6 => "Bangladesh Standard Time",
        7 => "SE Asia Standard Time",
        8 => "Singapore Standard Time",
        9 => "Tokyo Standard Time",
        10 => "West Pacific Standard Time",
        11 => "Central Pacific Standard Time",
        12 => "UTC+12",
        13 => "UTC+13",
        14 => "Line Islands Standard Time",
        _ => throw new ArgumentOutOfRangeException(nameof(offsetHours)),
    };
}
