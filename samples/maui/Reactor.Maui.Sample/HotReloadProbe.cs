using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Reactor.Maui.Sample;

/// <summary>
/// Spec 908 WH1: the component the hot-reload job edits (tests/Reactor.Maui.HotReload/run.ps1 replaces the "v1" below
/// under <c>dotnet watch</c>). Its state counts to 3 by itself, so a re-render after the edit that still reads 3 kept it;
/// every render is logged to REACTOR_HOTRELOAD_PROBE.
/// </summary>
public sealed class HotReloadProbe : Component
{
    public override Element Render()
    {
        var (count, setCount) = UseState(0);
        UseEffect(() =>
        {
            if (count < 3) setCount(count + 1);
        }, count);
        var text = $"probe v1 count {count}";
        Log(text);
        return Page("probe", Label(text).AutomationId("probe"));
    }

    private static void Log(string text)
    {
        if (Environment.GetEnvironmentVariable("REACTOR_HOTRELOAD_PROBE") is { Length: > 0 } path)
            File.AppendAllText(path, $"render {text}{Environment.NewLine}");
    }
}
