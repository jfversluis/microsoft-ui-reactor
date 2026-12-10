using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// Spec 908 WE2 (B3): MAUI truncates an entry's text to MaxLength when the platform reports it back; on Windows that
/// report arrives after Reactor's write, outside its scope. The truncation of Reactor's own write is an echo; any other
/// change is input.
/// </summary>
public sealed class CoercedEchoTests
{
    public sealed record AppProps(List<string> Changes, Action<Action<string>> Expose);

    public sealed class App : Component<AppProps>
    {
        public override Element Render()
        {
            var (text, setText) = UseState("ab");
            Props.Expose(v => setText(v));
            return Entry(text, value => Props.Changes.Add(value)) with { MaxLength = 3 };
        }
    }

    private static (TestHost Host, Func<string> Text, Action<string> Platform, Action<string> Declare, List<string> Changes) Mount(string registry)
    {
        var changes = new List<string>();
        Action<string>? declare = null;
        var host = new TestHost(registry == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry())
            .Render(Component<App, AppProps>(new(changes, d => declare = d)));
        host.Scheduler.Drain();
        // What MAUI's handler does when the platform reports a text (ITextInputExtensions.UpdateText): sets the view's Text.
        if (registry == "direct")
        {
            var view = host.View<DirectEntry>();
            return (host, () => view.Text, t => ((ITextInput)view).Text = t, declare!, changes);
        }
        var entry = host.View<Microsoft.Maui.Controls.Entry>();
        return (host, () => entry.Text, t => entry.Text = t, declare!, changes);
    }

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void MausLateTruncationOfADeclaredWrite_IsAnEcho_AndLaterInputIsReported(string registry)
    {
        var (host, text, platform, declare, changes) = Mount(registry);
        declare("abcdef");
        host.Scheduler.Drain();
        Assert.Equal("abcdef", text());

        // Windows' late report, truncated by MAUI: shown, not reported.
        platform("abc");
        host.Scheduler.Drain();
        Assert.Empty(changes);
        Assert.Equal("abc", text());

        // Positive control: the user's later edit is input.
        platform("xy");
        host.Scheduler.Drain();
        Assert.Equal(["xy"], changes);
    }

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void ATruncationShapedChangeWithoutAWriteToTruncate_IsInput(string registry)
    {
        var (host, _, platform, declare, changes) = Mount(registry);
        declare("abc");
        host.Scheduler.Drain();
        // "abc" fits MaxLength: nothing for MAUI to coerce, so a later "ab" is the user's.
        platform("ab");
        host.Scheduler.Drain();
        Assert.Equal(["ab"], changes);
    }

    [Fact]
    public void ADirectEntrysTruncatedReport_IsMappedBackToThePlatform_AsAControlsEntrysIs()
    {
        var (host, _, platform, declare, _) = Mount("direct");
        var view = host.View<DirectEntry>();
        var handler = new StubViewHandler();
        var mapped = new List<string>();
        handler.OnUpdateValue = mapped.Add;
        view.Handler = handler;
        declare("abcdef");
        host.Scheduler.Drain();
        mapped.Clear();

        // MAUI's truncated report: the platform still holds "abcdef", so the view's text is mapped back.
        platform("abc");
        Assert.Equal([nameof(ITextInput.Text)], mapped);

        // A report below the limit can't be a truncation: nothing is mapped.
        mapped.Clear();
        platform("ab");
        Assert.Empty(mapped);
    }
}
