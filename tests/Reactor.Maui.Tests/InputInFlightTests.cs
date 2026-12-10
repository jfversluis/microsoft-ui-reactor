using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 908 WE4: input the platform holds but hasn't reported is reported before a declared write.</summary>
public sealed class InputInFlightTests : IDisposable
{
    public sealed record AppProps(List<string> Changes, Action<Action<string>> Expose);

    public sealed class App : Component<AppProps>
    {
        public override Element Render()
        {
            var (text, setText) = UseState("");
            Props.Expose(v => setText(v));
            return Entry(text, value =>
            {
                Props.Changes.Add(value);
                setText(value.ToUpperInvariant());
            });
        }
    }

    public void Dispose()
    {
        InputInFlight.NativeOverride = null;
        InputInFlight.SelectionOverride = null;
    }

    public sealed record ListProps(List<string> Reports, Action<Action<string?>> Expose);

    public sealed class ListApp : Component<ListProps>
    {
        public override Element Render()
        {
            var (key, setKey) = UseState<string?>(null);
            Props.Expose(k => setKey(k));
            return CollectionView(["a", "b", "c"], k => k, k => Label(k)) with
            {
                SelectionMode = SelectionMode.Single,
                SelectedKey = key,
                OnSelectionChanged = keys =>
                {
                    Props.Reports.Add(string.Join("+", keys));
                    setKey(keys.Count > 0 ? keys[0] : null);
                },
            };
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WSel2_ANativeSelectionPendingAtADeclaredWrite_IsReportedOnce_AndTheListEndsWithTheAppsAnswer(bool pendingInput)
    {
        var reports = new List<string>();
        Action<string?>? declare = null;
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Component<ListApp, ListProps>(new(reports, d => declare = d)));
        host.Scheduler.Drain();
        var list = host.View<ReactorCollectionView>();
        // W23.8's order: the app declares "a"; before its render the native list already has "b" selected, unreported.
        string[]? native = pendingInput ? ["b"] : null;
        InputInFlight.SelectionOverride = _ =>
        {
            var value = native;
            native = null;
            return value;
        };
        declare!("a");
        host.Scheduler.Drain();
        if (pendingInput)
        {
            Assert.Equal(["b"], reports);
            Assert.Equal("b", (list.SelectedItem as ItemBox)?.Key);
        }
        else
        {
            // Positive control: nothing pending, the declaration is written and nothing reported.
            Assert.Empty(reports);
            Assert.Equal("a", (list.SelectedItem as ItemBox)?.Key);
        }
    }

    private static (TestHost Host, Func<string> Text, Action<string> Declare, List<string> Changes) Mount(string registry)
    {
        var changes = new List<string>();
        Action<string>? declare = null;
        var host = new TestHost(registry == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry())
            .Render(Component<App, AppProps>(new(changes, d => declare = d)));
        host.Scheduler.Drain();
        Func<string> text = registry == "direct" ? () => host.View<DirectEntry>().Text : () => host.View<Microsoft.Maui.Controls.Entry>().Text;
        return (host, text, declare!, changes);
    }

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void TypedTextPendingAtADeclaredWrite_IsReportedOnce_AndTheFieldEndsWithTheAppsAnswer(string registry)
    {
        var (host, text, declare, changes) = Mount(registry);
        // W22.4's order: the app declares "QQ"; before its render the native text box already holds "typed", unreported.
        string? pending = "typed";
        InputInFlight.NativeOverride = _ =>
        {
            var value = pending;
            pending = null;
            return value;
        };
        declare("QQ");
        host.Scheduler.Drain();
        Assert.Equal(["typed"], changes);
        Assert.Equal("TYPED", text());
    }

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void WithNothingPending_ADeclaredWriteReportsNothing(string registry)
    {
        var (host, text, declare, changes) = Mount(registry);
        InputInFlight.NativeOverride = _ => null;
        declare("QQ");
        host.Scheduler.Drain();
        Assert.Empty(changes);
        Assert.Equal("QQ", text());
    }

    /// <summary>
    /// Spec 908 WSel3: on Windows a native change inside Reactor's write (MAUI mapping it, a mode change clearing it) is
    /// forwarded by MAUI a turn later, outside the write. That report, carrying the selection the write produced, is the
    /// write's echo; a different selection afterwards is input.
    /// </summary>
    [Fact]
    public void WSel3_MausLateReportOfTheWritesNativeSelection_IsAnEcho_AndLaterInputIsReported()
    {
        var reports = new List<string>();
        Action<string?>? declare = null;
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Component<ListApp, ListProps>(new(reports, d => declare = d)));
        host.Scheduler.Drain();
        var list = host.View<ReactorCollectionView>();
        declare!("b");
        host.Scheduler.Drain();
        // What the Windows native hook records when the native list changed inside the write.
        list.NativeEcho = ["a"];

        // MAUI's late forward of that native selection: not reported.
        list.SelectedItem = list.Host.Items.Single(b => b.Key == "a");
        host.Scheduler.Drain();
        Assert.Empty(reports);
        Assert.Null(list.NativeEcho);

        // Positive control: a selection MAUI raises with no record is the user's.
        list.SelectedItem = list.Host.Items.Single(b => b.Key == "c");
        host.Scheduler.Drain();
        Assert.Equal(["c"], reports);
    }
}
