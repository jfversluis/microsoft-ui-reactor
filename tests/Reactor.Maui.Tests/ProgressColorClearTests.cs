using Microsoft.UI.Reactor.Maui.Handlers;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>PR #29 L5: the progress color clear's wrapper is installed once, and nobody returns before it is.</summary>
[Collection("ProgressColorClear")]
public class ProgressColorClearTests
{
    [Fact]
    public async Task ASecondRegister_WaitsForTheFirstsInstall_AndTheWrapperIsInstalledOnce()
    {
        var token = TestContext.Current.CancellationToken;
        ProgressColorClear.ResetForTests();
        using var inside = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        ProgressColorClear.DuringInstall = () =>
        {
            inside.Set();
            release.Wait(TimeSpan.FromSeconds(10), token);
        };
        try
        {
            var first = Task.Run(ProgressColorClear.Register, token);
            Assert.True(inside.Wait(TimeSpan.FromSeconds(10), token));
            var second = Task.Run(ProgressColorClear.Register, token);
            // The second caller is still waiting while the first installs (it would have returned at once).
            var raced = await Task.WhenAny(second, Task.Delay(300, token));
            Assert.NotSame(second, raced);
            release.Set();
            await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10), token);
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
