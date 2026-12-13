using Microsoft.UI.Reactor.Parity;

// The parity harness (spec 909 PH1). 5-1 builds it mode by mode; a mode not built yet says so and exits 2.
if (args.Length == 0)
{
    Console.Error.WriteLine("usage: Reactor.Parity <run|calibrate|controls|premises|premises-analyze|report|patch-check|doctor> [--name value]...");
    return 2;
}
var mode = args[0];
var rest = new Args(args.Skip(1));
switch (mode)
{
    case "premises":
        return Premises.Run(rest);
    case "premises-analyze":
        return PremisesAnalyze.Run(rest);
    case "run":
        return RunMode.Run(rest);
    case "calibrate":
        return CalibrateMode.Run(rest);
    case "patch-check":
        return PatchCheckMode.Run(rest);
    case "controls" or "report" or "doctor":
        Console.Error.WriteLine($"'{mode}' is not built yet (spec 909 5-1).");
        return 2;
    default:
        Console.Error.WriteLine($"Unknown mode '{mode}'.");
        return 2;
}
