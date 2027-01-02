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

public sealed class ClockException(string message) : Exception(message);

/// <summary>A device whose time zone the fixture sets (Android's <c>persist.sys.timezone</c>, Windows' <c>tzutil</c>): the
/// zone id for an offset, the current zone, and a set.</summary>
public interface IZoneDevice
{
    string ZoneFor(int offsetHours);
    string Current();
    void Set(string zone);
}

/// <summary>V-12's fixture per launch (rev 3.6, 3.7): before every launch **and relaunch** the zone is recomputed so the app's
/// local **date and hour** land in the run's bucket — the hour is the target, the date the one the first launch saw
/// (UTC 19:59 → −9 and 20:01 → +14 reach the same hour on different dates, so the offset is picked among every one that
/// reaches the target hour, for the bucket's date). When no offset in −12…+14 reaches the bucket, the launch fails (the
/// run outlived its bucket). On a device the zone is set at every change and read back; the first zone found is restored
/// at the end. Where the zone travels with the launch (<c>TZ</c> on iOS and Mac Catalyst) there is no device.</summary>
public sealed class ClockSession(int targetHour, Func<DateTime> utcNow, IZoneDevice? device)
{
    string? _restore;
    string? _current;
    int? _offset;
    public (DateOnly Date, int Hour)? Bucket { get; private set; }
    public List<string> Notes { get; } = [];

    /// <summary>The offsets in −12…+14 that put <paramref name="utc"/> on the target hour (one or two).</summary>
    public static IEnumerable<int> Candidates(DateTime utc, int targetHour)
    {
        var o = ClockFixture.OffsetHours(utc, targetHour);
        return new[] { o - 24, o, o + 24 }.Where(x => x is >= -12 and <= 14);
    }

    /// <summary>The zone for this launch (the <c>TZ</c> value where it travels with the launch), set on the device if any.</summary>
    public string Before()
    {
        var now = utcNow();
        var choices = Candidates(now, targetHour).Select(o => (Offset: o, Local: now.AddHours(o))).ToList();
        var pick = Bucket is { } b ? choices.Where(c => DateOnly.FromDateTime(c.Local) == b.Date).Select(c => ((int, DateTime)?)c).FirstOrDefault()
            : choices.Where(c => c.Offset == ClockFixture.OffsetHours(now, targetHour)).Select(c => ((int, DateTime)?)c).First();
        if (pick is not { } p)
            throw new ClockException($"clock: at {now:yyyy-MM-dd HH:mm} UTC no offset in −12…+14 puts the local clock on {Bucket!.Value.Date:yyyy-MM-dd} {targetHour:00}h (the run outlived its date and hour bucket)");
        Bucket ??= (DateOnly.FromDateTime(p.Item2), targetHour);
        var zone = device?.ZoneFor(p.Item1) ?? ClockFixture.IanaZone(p.Item1);
        if (zone != _current)
        {
            if (device is not null)
            {
                _restore ??= device.Current();
                device.Set(zone);
                var read = device.Current();
                if (read != zone) throw new ClockException($"clock: set the zone to {zone}, the device reads '{read}'");
            }
            Notes.Add($"clock: local {Bucket.Value.Date:yyyy-MM-dd} {targetHour:00}h via {zone} (offset {p.Item1:+0;-0;0} h) at {now:HH:mm} UTC");
            _current = zone;
        }
        _offset = p.Item1;
        return zone;
    }

    /// <summary>Rev 3.8: is the app's local clock (now, at the offset this launch took) still in the bucket? Called once
    /// the session is ready (a session or WDA start can take minutes) and at every capture; outside it, a
    /// <see cref="ClockException"/> — a <c>clock</c> failure, which an infrastructure retry may repeat (PK4).</summary>
    public void Check()
    {
        if (Bucket is not { } b || _offset is not { } o) return;
        var now = utcNow();
        var local = now.AddHours(o);
        if (DateOnly.FromDateTime(local) != b.Date || local.Hour != b.Hour)
            throw new ClockException($"clock: at {now:yyyy-MM-dd HH:mm} UTC the launch's offset {o:+0;-0;0} h puts the app at {local:yyyy-MM-dd HH:mm}, outside the bucket {b.Date:yyyy-MM-dd} {b.Hour:00}h");
    }

    /// <summary>The first zone found, set back and read back (rev 3.9); one that doesn't take throws.</summary>
    public void Restore()
    {
        if (device is null || _restore is not { Length: > 0 } z || z == _current) return;
        device.Set(z);
        var read = device.Current();
        if (read != z) throw new ClockException($"clock: restored the zone to {z}, the device reads '{read}'");
        _current = z;
    }
}

/// <summary>Rev 3.9: a capture bracketed by the clock — checked before it starts (settle) and after it ends (source and
/// screenshot); it is kept only when both checks pass, so a capture that crossed the bucket's edge is a clock failure.</summary>
public static class ClockBracket
{
    public static T Capture<T>(Action? check, Func<T> capture)
    {
        check?.Invoke();
        var result = capture();
        check?.Invoke();
        return result;
    }
}
