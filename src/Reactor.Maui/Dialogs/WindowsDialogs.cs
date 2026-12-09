#if WINDOWS
using System.Runtime.InteropServices;
using MauiAlertDialog = Microsoft.Maui.Controls.Platform.AlertDialog;
using MauiPromptDialog = Microsoft.Maui.Controls.Platform.PromptDialog;
using WContentDialog = Microsoft.UI.Xaml.Controls.ContentDialog;
using WContentDialogResult = Microsoft.UI.Xaml.Controls.ContentDialogResult;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// Reactor's Windows alerts and prompts (spec 908 WD2): MAUI's public <c>AlertDialog</c> and <c>PromptDialog</c>,
/// configured as MAUI's <c>AlertManager.Windows</c> configures them, presented by the queue itself. MAUI's own path
/// awaits <c>ShowAsync</c> in an <c>async void</c> handler, where WinUI's busy exception (another dialog open, or
/// reserved by a <c>ShowAsync</c> earlier in the same turn) ends the process (B66, W16.2).
/// </summary>
internal static class WindowsDialogs
{
    // RPC_E_ASYNC_OPERATION_NOT_STARTED-style failure WinUI raises for a second ContentDialog (W15.3, W16.2).
    private const int BusyHResult = unchecked((int)0x80000019);

    public static bool IsBusy(Exception error) => error is COMException { HResult: BusyHResult };

    /// <summary>Whether any <c>ContentDialog</c> is open in the window's XAML root (WD1); a flyout doesn't count.</summary>
    public static bool AnyShown(Window window)
    {
        if (window.Handler?.PlatformView is not Microsoft.UI.Xaml.Window { Content.XamlRoot: { } root }) return false;
        foreach (var popup in Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(root))
            if (popup.Child is WContentDialog) return true;
        return false;
    }

    public static Task<object?> Present(Page presenter, DialogContent content)
    {
        if (presenter.Window?.Handler?.PlatformView is not Microsoft.UI.Xaml.Window { Content: { XamlRoot: { } root } windowContent })
            throw new InvalidOperationException("The page's window has no XAML root to present the dialog in.");
        WContentDialog dialog;
        Func<WContentDialogResult, object?> answer;
        switch (content)
        {
            case AlertContent alert:
                var alertDialog = new MauiAlertDialog
                {
                    Content = alert.Message ?? string.Empty,
                    Title = alert.Title ?? string.Empty,
                    VerticalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Auto,
                };
                if (alert.Cancel is not null) alertDialog.SecondaryButtonText = alert.Cancel;
                if (alert.Accept is not null) alertDialog.PrimaryButtonText = alert.Accept;
                dialog = alertDialog;
                answer = static result => result == WContentDialogResult.Primary;
                break;
            case PromptContent prompt:
                var promptDialog = new MauiPromptDialog
                {
                    Title = prompt.Title ?? string.Empty,
                    Message = prompt.Message ?? string.Empty,
                    Input = prompt.InitialValue ?? string.Empty,
                    Placeholder = prompt.Placeholder ?? string.Empty,
                    MaxLength = prompt.MaxLength >= 0 ? prompt.MaxLength : 0,
                    InputScope = Microsoft.Maui.Platform.KeyboardExtensions.ToInputScope(prompt.Keyboard ?? Keyboard.Default),
                    DefaultButton = Microsoft.UI.Xaml.Controls.ContentDialogButton.Primary,
                };
                if (prompt.Cancel is not null) promptDialog.SecondaryButtonText = prompt.Cancel;
                if (prompt.Accept is not null) promptDialog.PrimaryButtonText = prompt.Accept;
                dialog = promptDialog;
                answer = result => result == WContentDialogResult.Primary ? promptDialog.Input : null;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(content));
        }
        if (windowContent is WFrameworkElement element) dialog.RequestedTheme = element.RequestedTheme;
        // MAUI's alert takes the page's effective direction when the request doesn't name one (DisplayAlertAsync's).
        if (presenter is IVisualElementController controller)
            dialog.FlowDirection = (controller.EffectiveFlowDirection & EffectiveFlowDirection.RightToLeft) != 0
                ? Microsoft.UI.Xaml.FlowDirection.RightToLeft
                : Microsoft.UI.Xaml.FlowDirection.LeftToRight;
        dialog.XamlRoot = root;
        // Throws synchronously when the slot is taken (W16.2): the queue keeps the request (IsBusy), this dialog object
        // is dropped unshown.
        var shown = dialog.ShowAsync().AsTask();
        return shown.ContinueWith(t => answer(t.GetAwaiter().GetResult()), CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
#endif
