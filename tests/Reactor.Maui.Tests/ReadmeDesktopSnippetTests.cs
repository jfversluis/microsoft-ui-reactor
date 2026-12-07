using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>The README's desktop-interaction snippet (spec 906 §7), as written there.</summary>
public sealed class ReadmeDesktopSnippetTests : IDisposable
{
    public ReadmeDesktopSnippetTests()
    {
        InteractionPort.Override = port;
        MenuBars.ResetForTests();
        TabOrder.ResetForTests();
    }

    public void Dispose()
    {
        InteractionPort.Override = null;
        MenuBars.ResetForTests();
        TabOrder.ResetForTests();
    }

    private readonly RecordingInteractionPort port = new() { Links = true };

    private sealed record Note(string Title);

    private static LabelElement Card(Note note) => Label(note.Title);

    [Fact]
    public void TheSnippet_InstallsTheMenuBar_TheContextFlyout_TheTooltip_AndTheOrder()
    {
        var log = new List<string>();
        var note = new Note("Groceries");
        Note? selection = note;
        string title = "t", body = "b";
        Action newNote = () => log.Add("new"), exportPdf = () => { }, exportText = () => { }, delete = () => log.Add("delete"), help = () => { };
        void duplicate(Note n) => log.Add($"duplicate {n.Title}");
        void deleteNote(Note n) => log.Add($"delete {n.Title}");
        Action<string> setTitle = v => title = v, setBody = v => body = v;
        var content = VStack(
            Card(note)
                .WithContextFlyout(MenuItems(MenuItem("Duplicate", () => duplicate(note)), MenuItem("Delete", () => deleteNote(note))))
                .ToolTip(note.Title),
            Entry(title, setTitle).TabIndex(1),
            Entry(body, setBody).TabIndex(2),
            Button("Help", help).IsTabStop(false));
        var page = Page("Notes", content)
            .MenuBar(
                Menu("File",
                    MenuItem("New", newNote) with { KeyboardAccelerators = [Accelerator("N", KeyboardAcceleratorModifiers.Cmd)] },
                    MenuSeparator(),
                    MenuSubItem("Export", MenuItem("PDF", exportPdf), MenuItem("Text", exportText))),
                Menu("Edit", MenuItem("Delete", delete) with { IsEnabled = selection is not null }));
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(page);
        host.Scheduler.Drain();
        var native = host.View<ContentPage>();
        Assert.Equal(["File", "Edit"], native.MenuBarItems.Select(m => m.Text));
        MenuBars.Dispatch(((ReactorMenuBarItem)native.MenuBarItems[0][0]).Token);
        Assert.Equal(["new"], log);
        var label = (Label)((Layout)native.Content).Children[0];
        Assert.Equal("Groceries", ToolTipProperties.GetText(label));
        // The context menu, as presented: its items and the record each runs.
        var (_, menu) = Assert.Single(port.Menus);
        var model = menu.Present()!;
        Assert.Equal(["Duplicate", "Delete"], model.Groups[0].Select(e => e.Title));
        model.Groups[0][1].Invoke!();
        Assert.Equal(["new", "delete Groceries"], log);
        // The order: the two entries; Help excluded by name.
        var order = TabOrder.OrderOf(native)!;
        Assert.Equal(["t", "b"], order.Candidates.Select(e => ((RecordingInteractionPort.FakeEndpoint)e.Endpoint).Name));
        Assert.Contains(order.All, e => ((RecordingInteractionPort.FakeEndpoint)e.Endpoint).Name == "Help" && !e.Included);
    }
}
