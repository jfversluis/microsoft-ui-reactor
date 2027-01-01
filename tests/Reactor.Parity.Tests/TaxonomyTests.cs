namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 §5.4 "Error taxonomy" (PK1–PK4) and "Ledger" (PK5, PK6).
public class TaxonomyTests
{
    static readonly AppState Healthy = new(true, false);

    [Theory] // mutant: unknown errors retried; owner or phase ignored
    [InlineData("Workload installation failed: Response status code does not indicate success: 500", Phase.Setup, "package-feed", ErrorClass.Infrastructure)]
    [InlineData("Workload installation failed: Response status code does not indicate success: 500", Phase.Observe, "package-feed", ErrorClass.Assertion)]
    [InlineData("Pixel Launcher isn't responding", Phase.Launch, "com.google.android.apps.nexuslauncher", ErrorClass.Infrastructure)]
    [InlineData("Pixel Launcher isn't responding", Phase.Launch, "com.microsoft.reactor.parityfixture", ErrorClass.Assertion)]
    [InlineData("Allow “hosted-compute-” to find devices on local networks?This will allow the app to discover, connect to, and collect data from devices on your networks.", Phase.Observe, "UserNotificationCenter", ErrorClass.Infrastructure)]
    [InlineData("An element could not be located on the page", Phase.Step, null, ErrorClass.Assertion)]
    public void ClassificationNeedsMessageOwnerAndPhase(string message, Phase phase, string? owner, ErrorClass expected) =>
        Assert.Equal(expected, Taxonomy.Classify(new ErrorEvent(message, phase, owner), Healthy).Class);

    [Fact] // PK2: the app first
    public void AnAppCrashIsAnAssertionWhateverTheDriverSays()
    {
        var c = Taxonomy.Classify(new ErrorEvent("Unable to start WebDriverAgent session", Phase.Session, null), new AppState(false, false));
        Assert.Equal((ErrorClass.Assertion, "app-crash"), (c.Class, c.Reason));
    }

    [Fact] // PK3: an app-requested dialog is behaviour
    public void AnAppDialogIsAnAssertion()
    {
        var c = Taxonomy.Classify(new ErrorEvent("Allow “hosted-compute-” to find devices on local networks?", Phase.Observe, "UserNotificationCenter"), new AppState(true, true));
        Assert.Equal("app-dialog", c.Reason);
    }

    [Fact] // PK4: never retry after an assertion; at most two retries
    public void RetryRules()
    {
        var infra = Taxonomy.Classify(new ErrorEvent("Mac2Driver host process has exited", Phase.Session, null), Healthy);
        Assert.Equal(ErrorClass.Infrastructure, infra.Class);
        Assert.True(Taxonomy.MayRetry(infra, 0, false));
        Assert.True(Taxonomy.MayRetry(infra, 1, false));
        Assert.False(Taxonomy.MayRetry(infra, 2, false));
        Assert.False(Taxonomy.MayRetry(infra, 0, assertionObservedInFlow: true));
        Assert.False(Taxonomy.MayRetry(new Classification(ErrorClass.Assertion, "unlisted"), 0, false));
    }

    static LedgerRecord R(string sig, DateTimeOffset at) => new("run", "job", 1, "calc", "ios", "flow", "step", "session", sig, "owner", "retry", "passed", at);

    [Fact] // mutant: records overwritten or appended out of order
    public void TheLedgerIsAppendOnly()
    {
        var t0 = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var h = Ledger.Append([], [R("a", t0)]);
        h = Ledger.Append(h, [R("b", t0.AddHours(1))]);
        Assert.Equal(["a", "b"], h.Select(r => r.Signature));
        Assert.Throws<InvalidOperationException>(() => Ledger.Append(h, [R("c", t0.AddMinutes(-1))]));
        var line = Ledger.ToJsonLine(h[1]);
        Assert.Equal(h[1], Ledger.FromJsonLine(line));
    }

    [Fact] // PK6
    public void RecurrenceIsThreeInThirtyDays()
    {
        var now = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
        var h = new[] { R("x", now.AddDays(-1)), R("x", now.AddDays(-10)), R("x", now.AddDays(-29)), R("y", now.AddDays(-1)), R("y", now.AddDays(-2)), R("y", now.AddDays(-31)) };
        Assert.Equal(["x"], Ledger.NeedingRootCause(h, now));
    }

    [Fact] // rev 3.1 (H3): only the runner agent's own prompt (its text names "hosted-compute-") seen at an observation is
           // infrastructure; a UserNotificationCenter dialog naming the app, the same prompt in another phase, a dead app,
           // and any other foreign window are assertions. Mutants: the owner alone matched; every foreign window retried.
    public void OnlyTheRunnerAgentPromptAtAnObservationIsInfrastructure()
    {
        const string agent = "ForeignWindowException: home: foreign window before the observation: dialog in UserNotificationCenter: “hosted-compute-agent” would like to find and connect to devices on your local network. ; ";
        const string app = "ForeignWindowException: home: foreign window before the observation: dialog in UserNotificationCenter: “WeatherTwentyOne” would like to find and connect to devices on your local network. ; ";
        AppState alive = new(true, false);
        Assert.Equal(ErrorClass.Infrastructure, Taxonomy.Classify(new ErrorEvent(agent, Phase.Observe, "UserNotificationCenter"), alive).Class);
        Assert.Equal(ErrorClass.Assertion, Taxonomy.Classify(new ErrorEvent(app, Phase.Observe, "UserNotificationCenter"), alive).Class);
        Assert.Equal(ErrorClass.Assertion, Taxonomy.Classify(new ErrorEvent(agent, Phase.Step, "UserNotificationCenter"), alive).Class);
        Assert.Equal(ErrorClass.Assertion, Taxonomy.Classify(new ErrorEvent(agent, Phase.Observe, "UserNotificationCenter"), new AppState(false, false)).Class);
        Assert.Equal(ErrorClass.Assertion, Taxonomy.Classify(new ErrorEvent("ForeignWindowException: home: foreign window before the observation: dialog in UserNotificationCenter: ; ", Phase.Observe, "UserNotificationCenter"), alive).Class);
        Assert.Equal(ErrorClass.Assertion, Taxonomy.Classify(new ErrorEvent("ForeignWindowException: x: foreign window after the observation: foreground pid 12 (notepad)", Phase.Observe, null), alive).Class);
        // the assertion flag persists: an attempt that observed one is never retried, whatever the signature
        var infra = Taxonomy.Classify(new ErrorEvent(agent, Phase.Observe, "UserNotificationCenter"), alive);
        Assert.True(Taxonomy.MayRetry(infra, 0, assertionObservedInFlow: false));
        Assert.False(Taxonomy.MayRetry(infra, 0, assertionObservedInFlow: true));
        Assert.False(Taxonomy.MayRetry(infra, Taxonomy.MaxRetries, assertionObservedInFlow: false));
    }
}
