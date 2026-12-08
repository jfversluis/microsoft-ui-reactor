using System.Runtime.CompilerServices;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// The platform-neutral part of the progress color clear (spec 904 §4.15, spec 908 G-9): which bars are Reactor's, and
/// the one-time install of the platform's mapping wrapper (Android and Windows; elsewhere MAUI clears the color itself).
/// </summary>
internal static partial class ProgressColorClear
{
    // The Controls bars Reactor created: MAUI's own type, so implicit styles still apply to them.
    private static readonly ConditionalWeakTable<Microsoft.Maui.Controls.ProgressBar, object> Owned = new();
    private static readonly object Marker = new();
    private static readonly Lock s_installGate = new();
    private static volatile bool s_installed;

    /// <summary>Installs of the mapping wrapper; for tests.</summary>
    internal static int Installs;

    /// <summary>Runs inside the install, before it completes; for tests.</summary>
    internal static Action? DuringInstall;

    /// <summary>Forgets the install (headless tests only: no platform mapping exists there).</summary>
    internal static void ResetForTests()
    {
        lock (s_installGate)
        {
            s_installed = false;
            Installs = 0;
        }
    }

    /// <summary>Marks a Controls bar as Reactor's, installing the mapping wrapper on first use.</summary>
    public static void Own(Microsoft.Maui.Controls.ProgressBar bar)
    {
        Register();
        Owned.AddOrUpdate(bar, Marker);
    }

    /// <summary>Whether a bar is Reactor's: a direct bar, or a Controls bar Reactor created.</summary>
    internal static bool IsReactors(IProgress view) =>
        view is Direct.DirectProgressBar || view is Microsoft.Maui.Controls.ProgressBar controls && Owned.TryGetValue(controls, out _);

    /// <summary>
    /// Installs the wrapper once. As <see cref="Direct.ZIndexRoute"/>: the mapper is process-wide, and a second thread waits for
    /// the install rather than returning before it (PR #29 L5), so no Reactor bar is mapped without it.
    /// </summary>
    public static void Register()
    {
        if (s_installed) return;
        lock (s_installGate)
        {
            if (s_installed) return;
            InstallMapping();
            DuringInstall?.Invoke();
            Installs++;
            s_installed = true;
        }
    }

    static partial void InstallMapping();
}
