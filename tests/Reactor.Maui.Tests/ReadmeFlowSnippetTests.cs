using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiPage = Microsoft.Maui.Controls.Page;

namespace Microsoft.UI.Reactor.Maui.Tests;

// The README's right-to-left and accessibility snippets (spec 071 §4), compiled and rendered.
public sealed class ReadmeFlowSnippetTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheFlowSnippets_DeclareTheDirection(bool rtl)
    {
        var content = Label("x");
        var page = new TestHost(MauiHandlers.CreateRegistry())
            .Render(Page("Settings", content).FlowDirection(rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight)).View<MauiPage>();
        Assert.Equal(rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, page.FlowDirection);

        var (caption, name) = ("Name", "Ada");
        Action<string> setName = _ => { };
        var stack = new TestHost(DirectHandlers.CreateRegistry())
            .Render(VStack(Label(caption), Entry(name, setName)).FlowDirection(FlowDirection.RightToLeft)).View<DirectStackLayout>();
        Assert.Equal(FlowDirection.RightToLeft, ((IView)stack).FlowDirection);
    }

    [Fact]
    public void TheAccessibilitySnippets_DeclareInclusionAndNames()
    {
        var chart = "chart.png";
        var (done, title) = (true, "Write the spec");
        Action<bool> setDone = _ => { };
        var task = new { Title = title };
        var image = Image(chart).AccessibilityHidden();
        var row = HStack(CheckBox(done, setDone), Label(task.Title))
            .IsInAccessibleTree(true).AutomationName(task.Title);
        Assert.False(image.Modifiers!.IsInAccessibleTree);
        Assert.Equal((true, "Write the spec"), (row.Modifiers!.IsInAccessibleTree, row.Modifiers.SemanticDescription));
        new TestHost(MauiHandlers.CreateRegistry()).Render(VStack(image, row));
        new TestHost(DirectHandlers.CreateRegistry()).Render(VStack(image, row));
    }
}
