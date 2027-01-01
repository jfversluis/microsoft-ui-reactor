using System.Text.RegularExpressions;

namespace Microsoft.UI.Reactor.Parity;

public enum Phase { Setup, Session, Install, Launch, Step, Observe, Teardown }

/// <summary>An allowlisted, diagnosed infrastructure signature (spec 909 PK1): what it matches, which process or window
/// owns it and the phases it may occur in.</summary>
public sealed record InfraSignature(string Name, Regex Match, string Owner, IReadOnlySet<Phase> Phases);

/// <summary>An error as the harness saw it. <see cref="Owner"/> is the process or window the error or dialog belongs to,
/// when known (a dialog's owning process, the failing server).</summary>
public sealed record ErrorEvent(string Message, Phase Phase, string? Owner);

/// <summary>The app under test's state when the error was classified (PK2, PK3).</summary>
public sealed record AppState(bool Alive, bool DialogOwnedByApp);

public enum ErrorClass { Infrastructure, Assertion }

public sealed record Classification(ErrorClass Class, string Reason, InfraSignature? Signature = null);

public static class Taxonomy
{
    static InfraSignature Sig(string name, string pattern, string owner, params Phase[] phases) =>
        new(name, new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), owner, phases.ToHashSet());

    /// <summary>The characterization's diagnosed signatures (PK1).</summary>
    public static readonly IReadOnlyList<InfraSignature> Seeded =
    [
        Sig("appium-not-listening", @"(connection refused|ECONNREFUSED).*(4723|4724|appium)|No connection could be made.*(4723|4724)", "appium", Phase.Setup),
        Sig("wda-build-timeout", @"(xcodebuild|WebDriverAgent).*(timed out|timeout)|Unable to start WebDriverAgent session", "webdriveragent", Phase.Session),
        // The first hosted iOS session builds WDA (572 s once); past Appium's default 600 s keep-alive the client's
        // socket drops (run 49173843430). The workflows raise the keep-alive; the signature stays for local servers.
        Sig("appium-keepalive-during-wda-build", @"sending an HTTP request to the remote WebDriver server for URL .*/session\b.*error occurred while sending the request", "appium", Phase.Session),
        Sig("mac2-server-startup", @"Mac2Driver host process has exited|serverStartupTimeout", "webdriveragentmac", Phase.Session),
        Sig("workload-feed-5xx", @"Workload installation failed.*\b5\d\d\b", "package-feed", Phase.Setup),
        Sig("launcher-anr", @"Pixel Launcher isn.t responding|Application Not Responding: com\.google\.android\.apps\.nexuslauncher", "com.google.android.apps.nexuslauncher", Phase.Setup, Phase.Launch),
        // V-6, reproduced twice (runs 49168283934, 49173843430): macOS's Local Network prompt for the runner agent, shown
        // by UserNotificationCenter about a minute into every hosted macOS job, requester named in its text.
        Sig("runner-agent-tcc-dialog", @"hosted-compute-.{0,40}local network", "UserNotificationCenter", Phase.Setup, Phase.Session, Phase.Install, Phase.Launch, Phase.Step, Phase.Observe, Phase.Teardown),
        // The same V-6 prompt as the foreign-window detector sees it at an observation (PK3; rev 3.0): the watcher answers
        // it within seconds, so the flow is retried — never its assertions.
        Sig("runner-agent-dialog-at-observation", @"foreign window .*dialog in UserNotificationCenter: [^;]*hosted-compute-[^;]*local network", "UserNotificationCenter", Phase.Observe),
        Sig("emulator-shutdown-hang", @"emu kill|Saving snapshot", "emulator", Phase.Teardown),
    ];

    /// <summary>PK1–PK3: the app first (a crash or exit is an assertion); a dialog the app owns is behaviour; then the
    /// allowlist, matched by message, owner and phase; anything else is an assertion.</summary>
    public static Classification Classify(ErrorEvent e, AppState app, IReadOnlyList<InfraSignature>? allowlist = null)
    {
        if (!app.Alive) return new(ErrorClass.Assertion, "app-crash");
        if (app.DialogOwnedByApp) return new(ErrorClass.Assertion, "app-dialog");
        foreach (var s in allowlist ?? Seeded)
        {
            if (!s.Phases.Contains(e.Phase)) continue;
            if (e.Owner is not null && !string.Equals(e.Owner, s.Owner, StringComparison.OrdinalIgnoreCase)) continue;
            if (s.Match.IsMatch(e.Message)) return new(ErrorClass.Infrastructure, s.Name, s);
        }
        return new(ErrorClass.Assertion, "unlisted");
    }

    public const int MaxRetries = 2;

    /// <summary>PK4: retry only infrastructure, at most twice, and never once an assertion has been observed in the flow.</summary>
    public static bool MayRetry(Classification c, int retriesSoFar, bool assertionObservedInFlow) =>
        c.Class == ErrorClass.Infrastructure && retriesSoFar < MaxRetries && !assertionObservedInFlow;
}
