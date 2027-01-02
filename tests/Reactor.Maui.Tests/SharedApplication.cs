using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// The suite's one Application (<see cref="ShellTests.App"/>), made Application.Current and given Reactor's constructor
/// shields before any test runs. The product writes the shields into Application.Resources on the UI thread, at the
/// first construction of each node type; here the parallel classes would do it from several threads at once while
/// others enumerate the same dictionary (a window's Parent = App reads its merged keys): DialogTests failed with
/// "Collection was modified" in ResourceDictionary.MergedResourcesKeys (the flake ledger, round 4). Published here,
/// the parallel phase only reads them; the GlobalLookState classes, which reset and replace them, don't run in parallel.
/// </summary>
internal static class SharedApplication
{
    internal static void Publish()
    {
        var app = ShellTests.App;
        Application.Current = app;
        StyleShields.EnsureConstructorShield(typeof(ReactorBridge));
        StyleShields.EnsureConstructorShield(typeof(DirectViewHost));
    }
}
