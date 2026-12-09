using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using static Reactor.Maui.DeviceTests.FixtureContext;
#if WINDOWS
using WC = Microsoft.UI.Xaml.Controls;
using MauiAlertDialog = Microsoft.Maui.Controls.Platform.AlertDialog;
#endif

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// Spec 908 WD1, WD3–WD6 on Windows: WinUI shows one <c>ContentDialog</c> per XAML root, so a foreign dialog holds
/// Reactor's queue (where Apple and Android show Reactor's above it), and a foreign <c>ShowAsync</c> in the same turn as
/// Reactor's presentation is a caught busy exception, never a crash (B66).
/// </summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> WindowsDialogFixtures() =>
    [
        new("Dialogs_AForeignDialog_HoldsReactorsQueue_Windows", ClosingDialogs(WinForeignHolds)),
        new("Dialogs_ParityWithMausAlert_Windows", ClosingDialogs(WinDialogParity)),
    ];

#if !WINDOWS
    private static Task WinForeignHolds(FixtureContext c) => WinOnly();
    private static Task WinDialogParity(FixtureContext c) => WinOnly();
#else
    /// <summary>MAUI's dialog platform, counting successful presentations and the busy exceptions it throws.</summary>
    private sealed class CountingDialogPlatform(IDialogPlatform inner) : IDialogPlatform
    {
        public int Presented;
        public int Busy;

        public Task<object?> Present(Page presenter, DialogContent content)
        {
            Task<object?> answer;
            try
            {
                answer = inner.Present(presenter, content);
            }
            catch (Exception ex) when (inner.IsBusy(ex))
            {
                Busy++;
                throw;
            }
            Presented++;
            _ = answer.ContinueWith(t =>
            {
                if (t.Exception?.InnerException is { } error && inner.IsBusy(error)) Interlocked.Increment(ref Busy);
            }, TaskScheduler.Default);
            return answer;
        }

        public bool IsBusy(Exception error) => inner.IsBusy(error);
        public bool IsDialogShown(Window window) => inner.IsDialogShown(window);
        public bool WaitForNavigation(Window window, Action resume) => inner.WaitForNavigation(window, resume);
        public bool ScheduleFrame(Window window, Action check) => inner.ScheduleFrame(window, check);
        public void AfterAnswer(Window window, Action next) => inner.AfterAnswer(window, next);
    }

    private static Microsoft.UI.Xaml.XamlRoot WinXamlRoot(Window window) =>
        (window.Handler?.PlatformView as Microsoft.UI.Xaml.Window)?.Content?.XamlRoot ?? throw new CheckFailedException("the window has no XAML root");

    // WD5: a foreign dialog holds Reactor's request across at least five of the queue's checks, then Reactor's is shown
    // once; the same turn's ordering (W16.2) is one caught busy exception. Positive control: alone, at the first check.
    private static async Task WinForeignHolds(FixtureContext c)
    {
        var dialogs = await ShowDialogs(c);
        var queue = DialogQueue.For(c.Window);
        var platform = new CountingDialogPlatform(MauiDialogPlatform.Instance);
        queue.Platform = platform;
        var checks = 0;
        Action? atCheck = null;
        void OnChecked(Window window)
        {
            if (!ReferenceEquals(window, c.Window)) return;
            checks++;
            atCheck?.Invoke();
        }
        DialogQueue.Checked += OnChecked;
        try
        {
            var alone = dialogs.Alert("Alone", null, "Yes", "No");
            await c.WaitFor(() => NativeDialogs.IsReady(c.Window, "Alone"), "the alert alone", NativeDialogs.Timeout);
            Equal(1, checks, "alone, the alert is presented at the first check (positive control)");
            Equal(1, platform.Presented, "alone, one presentation");
            await NativeDialogs.Answer(c.Window, "Yes");
            Equal(true, await alone.WaitAsync(TimeSpan.FromSeconds(5)), "the answer alone");

            async Task Held(string variant, bool sameTurn, bool prompt, string foreignTitle, string title)
            {
                (checks, platform.Presented, platform.Busy) = (0, 0, 0);
                var foreign = new WC.ContentDialog { Title = foreignTitle, Content = "Not Reactor's", CloseButtonText = "Dismiss", XamlRoot = WinXamlRoot(c.Window) };
                Task<WC.ContentDialogResult> foreignShown;
                if (!sameTurn)
                {
                    foreignShown = foreign.ShowAsync().AsTask();
                    await c.WaitFor(() => NativeDialogs.IsReady(c.Window, foreignTitle), $"{variant}: the foreign dialog", NativeDialogs.Timeout);
                }
                else
                {
                    foreignShown = foreign.ShowAsync().AsTask();
                }
                Task answer = prompt ? dialogs.Prompt(title, null, "OK", "Cancel") : dialogs.Alert(title, null, "Yes", "No");
                var violations = new List<string>();
                atCheck = () =>
                {
                    var open = NativeDialogs.Count(c.Window);
                    if (checks > 1 && open != 1) violations.Add($"check {checks}: {open} dialogs open ({NativeDialogs.Describe(c.Window)})");
                    if (answer.IsCompleted) violations.Add($"check {checks}: the request was settled while held");
                };
                await c.WaitFor(() => checks >= 5, $"{variant}: five checks while the foreign dialog is open", 10000);
                atCheck = null;
                Console.WriteLine($"#   {variant}: {checks} checks held, busy {platform.Busy}, presented {platform.Presented}; {NativeDialogs.Describe(c.Window)}");
                Equal(0, violations.Count, $"{variant}: at each check one dialog open and the request unanswered: {string.Join("; ", violations)}");
                Equal(0, platform.Presented, $"{variant}: Reactor's dialog not presented while held");
                Equal(sameTurn ? 1 : 0, platform.Busy, $"{variant}: busy exceptions (the same turn's reservation only)");
                Check(NativeDialogs.IsReady(c.Window, foreignTitle) && NativeDialogs.Count(c.Window) == 1, $"{variant}: the foreign dialog alone on screen: {NativeDialogs.Describe(c.Window)}");

                foreign.Hide();
                await foreignShown.WaitAsync(TimeSpan.FromSeconds(5));
                await c.WaitFor(() => NativeDialogs.IsReady(c.Window, title) && NativeDialogs.Count(c.Window) == 1, $"{variant}: Reactor's dialog once the foreign one has gone", NativeDialogs.Timeout);
                Check(!answer.IsCompleted, $"{variant}: closing the foreign dialog didn't answer Reactor's");
                if (prompt)
                {
                    await NativeDialogs.Answer(c.Window, "OK", text: "typed");
                    Equal("typed", await ((Task<string?>)answer).WaitAsync(TimeSpan.FromSeconds(5)), $"{variant}: the prompt's answer");
                }
                else
                {
                    await NativeDialogs.Answer(c.Window, "Yes");
                    Equal(true, await ((Task<bool>)answer).WaitAsync(TimeSpan.FromSeconds(5)), $"{variant}: the answer");
                }
                Equal(1, platform.Presented, $"{variant}: Reactor's dialog presented once");
                Equal(sameTurn ? 1 : 0, platform.Busy, $"{variant}: no busy exception after the first");
            }

            await Held("same turn, alert", sameTurn: true, prompt: false, "Foreign", "Reactor's");
            await Held("earlier turn, alert", sameTurn: false, prompt: false, "Foreign", "Reactor's");
            await Held("same turn, prompt", sameTurn: true, prompt: true, "Foreign", "Reactor's prompt");
            // WD4: identity by object; a foreign dialog titled as Reactor's is never taken for it.
            await Held("earlier turn, titled the same", sameTurn: false, prompt: false, "Same", "Same");

            // The foreign dialog hidden in the same turn as Reactor's request: shown as soon as the slot is free (W16.6).
            (checks, platform.Presented, platform.Busy) = (0, 0, 0);
            var hidden = new WC.ContentDialog { Title = "Hidden", Content = "Not Reactor's", CloseButtonText = "Dismiss", XamlRoot = WinXamlRoot(c.Window) };
            var hiddenShown = hidden.ShowAsync().AsTask();
            await c.WaitFor(() => NativeDialogs.IsReady(c.Window, "Hidden"), "the dialog to hide", NativeDialogs.Timeout);
            hidden.Hide();
            var after = dialogs.Alert("After", null, "Yes", "No");
            await c.WaitFor(() => NativeDialogs.IsReady(c.Window, "After") && NativeDialogs.Count(c.Window) == 1, "Reactor's dialog after the hide", NativeDialogs.Timeout);
            Console.WriteLine($"#   hidden in the same turn: shown after {checks} checks, busy {platform.Busy}");
            Equal(0, platform.Busy, "hidden in the same turn: no busy exception");
            await NativeDialogs.Answer(c.Window, "No");
            Equal(false, await after.WaitAsync(TimeSpan.FromSeconds(5)), "the answer after the hide");
            Equal(1, platform.Presented, "presented once after the hide");
            await hiddenShown.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            DialogQueue.Checked -= OnChecked;
            queue.Platform = MauiDialogPlatform.Instance;
        }
    }

    private static string ReadDialog(Window window)
    {
        var dialog = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(WinXamlRoot(window))
            .Select(p => p.Child).OfType<WC.ContentDialog>().LastOrDefault() ?? throw new CheckFailedException("no ContentDialog open");
        return $"title '{dialog.Title}', content '{dialog.Content}', primary '{dialog.PrimaryButtonText}', secondary '{dialog.SecondaryButtonText}', " +
            $"close '{dialog.CloseButtonText}', theme {dialog.RequestedTheme}, flow {dialog.FlowDirection}, " +
            $"scroll {(dialog as MauiAlertDialog)?.VerticalScrollBarVisibility.ToString() ?? "n/a"}, type {dialog.GetType().Name}";
    }

    // WD6: Reactor's Windows alert is configured as MAUI's own.
    private static async Task WinDialogParity(FixtureContext c)
    {
        var dialogs = await ShowDialogs(c);
        var page = c.Window.Page ?? throw new CheckFailedException("no page");
        var plainAnswer = page.DisplayAlertAsync("Parity", "The same alert.", "Yes", "No");
        await c.WaitFor(() => NativeDialogs.IsReady(c.Window, "Parity"), "plain MAUI's alert", NativeDialogs.Timeout);
        var plain = ReadDialog(c.Window);
        await NativeDialogs.Answer(c.Window, "Yes");
        Equal(true, await plainAnswer.WaitAsync(TimeSpan.FromSeconds(5)), "plain MAUI's answer");

        var answer = dialogs.Alert("Parity", "The same alert.", "Yes", "No");
        await c.WaitFor(() => NativeDialogs.IsReady(c.Window, "Parity"), "Reactor's alert", NativeDialogs.Timeout);
        var reactor = ReadDialog(c.Window);
        await NativeDialogs.Answer(c.Window, "No");
        Equal(false, await answer.WaitAsync(TimeSpan.FromSeconds(5)), "Reactor's answer");
        Console.WriteLine($"#   plain: {plain}");
        Console.WriteLine($"#   Reactor: {reactor}");
        Equal(plain, reactor, "Reactor's alert reads as MAUI's");

        var other = dialogs.Alert("Parity, but not", "The same alert.", "Yes", "No");
        await c.WaitFor(() => NativeDialogs.IsReady(c.Window, "Parity, but not"), "the different alert", NativeDialogs.Timeout);
        var different = ReadDialog(c.Window);
        await NativeDialogs.Answer(c.Window, "Yes");
        await other.WaitAsync(TimeSpan.FromSeconds(5));
        Check(different != plain, "the comparison sees a different title (positive control)");
    }
#endif
}
