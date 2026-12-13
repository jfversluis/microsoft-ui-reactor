namespace Reactor.Maui.DeviceTests;

/// <summary>
/// iOS: the app's first software keyboard comes up once, before any timed fixture. On the CI simulator that first
/// bring-up took 6–9 s, partly on the main thread (setting a focused field's text alone took up to 5.7 s), and it landed
/// in whichever fixture first focused a text input: Dialogs_Prompt_ReportsTheTextTyped's first prompt, which ran into its
/// 30 s limit under load (the flake ledger). Later keyboards come up in well under a second.
/// </summary>
internal static class KeyboardWarmup
{
    /// <summary>The limit for the keyboard to show; a simulator with a hardware keyboard connected shows none.</summary>
    private const int ShowLimitMs = 30_000;

    public static async Task<string> RunAsync()
    {
#if IOS
        var window = UIKit.UIApplication.SharedApplication.ConnectedScenes.OfType<UIKit.UIWindowScene>()
            .SelectMany(s => s.Windows).FirstOrDefault(w => w.IsKeyWindow);
        if (window is null) return "skipped: no key window";
        var shown = new TaskCompletionSource();
        var hidden = new TaskCompletionSource();
        using var showObserver = UIKit.UIKeyboard.Notifications.ObserveDidShow((_, _) => shown.TrySetResult());
        using var hideObserver = UIKit.UIKeyboard.Notifications.ObserveDidHide((_, _) => hidden.TrySetResult());
        var field = new UIKit.UITextField(new CoreGraphics.CGRect(0, -100, 10, 10));
        window.AddSubview(field);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            if (!field.BecomeFirstResponder()) return "skipped: the field didn't take focus";
            if (await Task.WhenAny(shown.Task, Task.Delay(ShowLimitMs)) != shown.Task)
                return $"no keyboard shown in {ShowLimitMs} ms (a hardware keyboard?)";
            var shownAt = clock.ElapsedMilliseconds;
            // The text system's first write, as a prompt's answer makes it.
            field.Text = "warm";
            var written = clock.ElapsedMilliseconds - shownAt;
            var resignedAt = clock.ElapsedMilliseconds;
            field.ResignFirstResponder();
            var gone = await Task.WhenAny(hidden.Task, Task.Delay(10_000)) == hidden.Task;
            return $"shown after {shownAt} ms, text written in {written} ms, {(gone ? $"hidden after {clock.ElapsedMilliseconds - resignedAt} ms" : "not hidden in 10 s")}";
        }
        finally
        {
            field.ResignFirstResponder();
            field.RemoveFromSuperview();
        }
#else
        await Task.CompletedTask;
        return "not applicable";
#endif
    }
}
