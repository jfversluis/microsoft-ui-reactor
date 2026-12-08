using Microsoft.UI.Reactor.Maui.Handlers;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>PR #29 L5: the progress color clear's wrapper is installed once, and nobody returns before it is.</summary>
[Collection("ProgressColorClear")]
public class ProgressColorClearTests
{
    [Fact]
    public void ASecondRegister_WaitsForTheFirstsInstall_AndTheWrapperIsInstalledOnce()
    {
        ProgressColorClear.ResetForTests();
        using var inside = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        ProgressColorClear.DuringInstall = () =>
        {
            inside.Set();
            release.Wait(TimeSpan.FromSeconds(10));
        };
        try
        {
            var first = Task.Run(ProgressColorClear.Register);
            Assert.True(inside.Wait(TimeSpan.FromSeconds(10)));
            var second = Task.Run(ProgressColorClear.Register);
            // The second caller is still waiting while the first installs (it would have returned at once).
            Assert.False(second.Wait(TimeSpan.FromMilliseconds(300)));
            release.Set();
            Assert.True(Task.WaitAll([first, second], TimeSpan.FromSeconds(10)));
            Assert.Equal(1, ProgressColorClear.Installs);

            ProgressColorClear.Register(); // positive control: later calls return at once, without another install
            Assert.Equal(1, ProgressColorClear.Installs);
        }
        finally
        {
            ProgressColorClear.DuringInstall = null;
            release.Set();
            ProgressColorClear.ResetForTests();
        }
    }
}
