using Microsoft.UI.Reactor.Maui.Animation;
using RAnim = Microsoft.UI.Reactor.Animation;

namespace Microsoft.UI.Reactor.Maui.Tests.Animation;

/// <summary>Spec 905 §3.7, headless: curves and springs (§3.4.9) against independent references.</summary>
[Collection(nameof(AnimationState))]
public sealed class AnimationCurveTests
{
    // ── Bézier ──────────────────────────────────────────────────────────────

    /// <summary>The reference: x(s) = t solved by bisection to 1e-15 (no Newton), then y(s).</summary>
    private static double ReferenceBezier(double x1, double y1, double x2, double y2, double t)
    {
        static double C(double s, double p1, double p2) => 3 * (1 - s) * (1 - s) * s * p1 + 3 * (1 - s) * s * s * p2 + s * s * s;
        double lo = 0, hi = 1;
        for (var i = 0; i < 200 && hi - lo > 1e-15; i++)
        {
            var mid = (lo + hi) / 2;
            if (C(mid, x1, x2) < t) lo = mid;
            else hi = mid;
        }
        return C((lo + hi) / 2, y1, y2);
    }

    public static TheoryData<string> Presets => ["Linear", "EaseIn", "EaseOut", "EaseInOut", "Accelerate", "Decelerate", "Standard"];

    [Theory]
    [MemberData(nameof(Presets))]
    public void BezierPresets_MatchAHighPrecisionReference(string preset)
    {
        var easing = (RAnim.Easing)typeof(RAnim.Easing).GetField(preset)!.GetValue(null)!;
        var compiled = CurveFunctions.Compile(RAnim.Curve.Ease(300, easing));
        for (var i = 0; i <= 100; i++)
        {
            var t = i / 100.0;
            var expected = ReferenceBezier(easing.X1, easing.Y1, easing.X2, easing.Y2, t);
            Assert.True(Math.Abs(compiled.Evaluate(t) - expected) < 1e-6, $"{preset} at {t}: {compiled.Evaluate(t)} vs {expected}");
        }
    }

    [Fact]
    public void BezierControlPointsOutsideTheUnitRange_AreClampedAndReported_NonFiniteIsImmediate()
    {
        using var h = new AnimationHarness();
        var clamped = CurveFunctions.Compile(RAnim.Curve.Ease(300, new RAnim.Easing(-0.5f, 0, 1.5f, 1)));
        Assert.False(clamped.Immediate);
        Assert.Contains(h.Reports, r => r.Contains("clamped", StringComparison.Ordinal));
        for (var i = 1; i <= 100; i++) Assert.True(clamped.Evaluate(i / 100.0) >= clamped.Evaluate((i - 1) / 100.0) - 1e-9);
        // The clamped curve is exactly the one with X1 = 0 and X2 = 1.
        var reference = CurveFunctions.Compile(RAnim.Curve.Ease(300, new RAnim.Easing(0, 0, 1, 1)));
        for (var i = 0; i <= 100; i++) Assert.Equal(reference.Evaluate(i / 100.0), clamped.Evaluate(i / 100.0), 9);
        Assert.True(CurveFunctions.Compile(RAnim.Curve.Ease(300, new RAnim.Easing(float.NaN, 0, 1, 1))).Immediate);
        Assert.True(CurveFunctions.Compile(RAnim.Curve.Ease(0)).Immediate);
        Assert.True(CurveFunctions.Compile(RAnim.Curve.Linear(-5)).Immediate);
    }

    [Fact]
    public void Durations_AreCappedAt10Seconds_AndNeverShortened()
    {
        using var h = new AnimationHarness();
        Assert.Equal(10_000u, CurveFunctions.Compile(RAnim.Curve.Linear(60_000)).LengthMs);
        Assert.Equal(301u, CurveFunctions.Compile(new RAnim.LinearCurve(TimeSpan.FromMilliseconds(300.2))).LengthMs);
        Assert.Contains(h.Reports, r => r.Contains("capped", StringComparison.Ordinal));
    }

    // ── Springs (F7): an adaptive Dormand–Prince 5(4) reference, convergence-checked ──────────────────

    /// <summary>
    /// x'' + 2ζω₀x' + ω₀²x = ω₀², x(0) = x'(0) = 0, integrated by adaptive Dormand–Prince 5(4) with dense output
    /// (Hermite on each accepted step), sampled at <paramref name="times"/>.
    /// </summary>
    private static double[] DormandPrince(double zeta, double period, double[] times, double rtol, double atol)
    {
        var w0 = 2 * Math.PI / period;
        (double, double) F((double X, double V) y) => (y.V, w0 * w0 * (1 - y.X) - 2 * zeta * w0 * y.V);
        double[] c = [0, 1.0 / 5, 3.0 / 10, 4.0 / 5, 8.0 / 9, 1, 1];
        double[][] a =
        [
            [], [1.0 / 5], [3.0 / 40, 9.0 / 40], [44.0 / 45, -56.0 / 15, 32.0 / 9],
            [19372.0 / 6561, -25360.0 / 2187, 64448.0 / 6561, -212.0 / 729],
            [9017.0 / 3168, -355.0 / 33, 46732.0 / 5247, 49.0 / 176, -5103.0 / 18656],
            [35.0 / 384, 0, 500.0 / 1113, 125.0 / 192, -2187.0 / 6784, 11.0 / 84],
        ];
        double[] b5 = [35.0 / 384, 0, 500.0 / 1113, 125.0 / 192, -2187.0 / 6784, 11.0 / 84, 0];
        double[] b4 = [5179.0 / 57600, 0, 7571.0 / 16695, 393.0 / 640, -92097.0 / 339200, 187.0 / 2100, 1.0 / 40];
        var result = new double[times.Length];
        var next = 0;
        double t = 0, h = Math.Min(1e-4, period / 1000);
        (double X, double V) y = (0, 0);
        while (next < times.Length)
        {
            if (times[next] <= t + 1e-15) { result[next++] = y.X; continue; }
            var k = new (double X, double V)[7];
            k[0] = F(y);
            for (var i = 1; i < 7; i++)
            {
                var yi = y;
                for (var j = 0; j < i; j++) yi = (yi.X + h * a[i][j] * k[j].X, yi.V + h * a[i][j] * k[j].V);
                k[i] = F(yi);
            }
            (double X, double V) y5 = y, y4 = y;
            for (var i = 0; i < 7; i++)
            {
                y5 = (y5.X + h * b5[i] * k[i].X, y5.V + h * b5[i] * k[i].V);
                y4 = (y4.X + h * b4[i] * k[i].X, y4.V + h * b4[i] * k[i].V);
            }
            var scaleX = atol + rtol * Math.Max(Math.Abs(y.X), Math.Abs(y5.X));
            var scaleV = atol + rtol * Math.Max(Math.Abs(y.V), Math.Abs(y5.V));
            var err = Math.Sqrt((Math.Pow((y5.X - y4.X) / scaleX, 2) + Math.Pow((y5.V - y4.V) / scaleV, 2)) / 2);
            if (err <= 1)
            {
                // Dense output inside this step: cubic Hermite from (x, v) at both ends.
                while (next < times.Length && times[next] <= t + h)
                {
                    var s = (times[next] - t) / h;
                    var h00 = 2 * s * s * s - 3 * s * s + 1;
                    var h10 = s * s * s - 2 * s * s + s;
                    var h01 = -2 * s * s * s + 3 * s * s;
                    var h11 = s * s * s - s * s;
                    result[next++] = h00 * y.X + h10 * h * y.V + h01 * y5.X + h11 * h * y5.V;
                }
                t += h;
                y = y5;
            }
            h *= Math.Clamp(0.9 * Math.Pow(Math.Max(err, 1e-10), -0.2), 0.2, 5);
            h = Math.Min(h, period / 50);
        }
        return result;
    }

    private static double[] Rk4(double zeta, double period, double[] times, double step)
    {
        var w0 = 2 * Math.PI / period;
        (double, double) F((double X, double V) y) => (y.V, w0 * w0 * (1 - y.X) - 2 * zeta * w0 * y.V);
        var result = new double[times.Length];
        (double X, double V) y = (0, 0);
        double t = 0;
        var next = 0;
        while (next < times.Length)
        {
            while (next < times.Length && times[next] <= t + 1e-12) result[next++] = y.X;
            var k1 = F(y);
            var k2 = F((y.X + step / 2 * k1.Item1, y.V + step / 2 * k1.Item2));
            var k3 = F((y.X + step / 2 * k2.Item1, y.V + step / 2 * k2.Item2));
            var k4 = F((y.X + step * k3.Item1, y.V + step * k3.Item2));
            y = (y.X + step / 6 * (k1.Item1 + 2 * k2.Item1 + 2 * k3.Item1 + k4.Item1), y.V + step / 6 * (k1.Item2 + 2 * k2.Item2 + 2 * k3.Item2 + k4.Item2));
            t += step;
        }
        return result;
    }

    public static TheoryData<double, double> SpringCases()
    {
        var data = new TheoryData<double, double>();
        foreach (var zeta in new[] { 0, 1e-4, 0.05, 0.5, 0.8, 1 - 1e-7, 1, 1 + 1e-7, 2, 20 })
            foreach (var period in new[] { 0.01, 0.05, 1 })
                data.Add(zeta, period);
        return data;
    }

    [Theory]
    [MemberData(nameof(SpringCases))]
    public void Springs_MatchAConvergenceCheckedAdaptiveReference(double zeta, double period)
    {
        var lengthS = CurveFunctions.LengthMs(CurveFunctions.SpringSettleSeconds(zeta, period), CurveFunctions.SpringCapMs) / 1000.0;
        var times = Enumerable.Range(0, 401).Select(i => lengthS * i / 400).ToArray();
        var reference = DormandPrince(zeta, period, times, 1e-12, 1e-13);
        var tighter = DormandPrince(zeta, period, times, 1e-13, 1e-14);
        for (var i = 0; i < times.Length; i++)
            Assert.True(Math.Abs(reference[i] - tighter[i]) < 1e-9, $"instrument: the reference didn't converge at t = {times[i]} ({reference[i]} vs {tighter[i]})");
        var max = 0.0;
        for (var i = 0; i < times.Length; i++) max = Math.Max(max, Math.Abs(CurveFunctions.SpringResponse(zeta, period, times[i]) - reference[i]));
        Assert.True(max < 1e-5, $"ζ = {zeta}, period {period}: max error {max}");
        // The compiled curve, what the driver evaluates: progress t is the response at t × its length, against the same
        // reference (with the curve's float parameters), and exactly 1 at the end.
        var (zf, pf) = ((double)(float)zeta, (double)(float)period);
        var compiled = CurveFunctions.Compile(new RAnim.SpringCurve((float)zeta, (float)period));
        var compiledS = compiled.LengthMs / 1000.0;
        var at = Enumerable.Range(0, 400).Select(i => compiledS * i / 400).ToArray();
        var expected = DormandPrince(zf, pf, at, 1e-12, 1e-13);
        var compiledMax = at.Select((_, i) => Math.Abs(compiled.Evaluate(i / 400.0) - expected[i])).Max();
        Assert.True(compiledMax < 1e-5, $"ζ = {zeta}, period {period}: the compiled curve is off by {compiledMax}");
        Assert.Equal(1, compiled.Evaluate(1));
    }

    [Fact]
    public void TheStiffCase_PassesUnderTheAdaptiveReference_WhereAFixedRk4StepFails()
    {
        const double zeta = 20, period = 0.01;
        var lengthS = CurveFunctions.LengthMs(CurveFunctions.SpringSettleSeconds(zeta, period), CurveFunctions.SpringCapMs) / 1000.0;
        // The grid includes every RK4 step of the first 2 ms, where the fast pole (≈ −2.5×10⁴ s⁻¹) still matters.
        var times = Enumerable.Range(0, 401).Select(i => lengthS * i / 400).Concat(Enumerable.Range(0, 41).Select(i => i * 0.05e-3))
            .Distinct().Order().ToArray();
        var reference = DormandPrince(zeta, period, times, 1e-12, 1e-13);
        var rk4 = Rk4(zeta, period, times, 0.05e-3);
        var rk4Error = times.Select((t, i) => Math.Abs(CurveFunctions.SpringResponse(zeta, period, t) - rk4[i])).Max();
        var error = times.Select((t, i) => Math.Abs(CurveFunctions.SpringResponse(zeta, period, t) - reference[i])).Max();
        // The instrument's positive control: the fixed-step reference is off by more than the bound, so the check can fail.
        Assert.True(rk4Error > 1e-5, $"RK4's own error {rk4Error}");
        Assert.True(error < 1e-5, $"{error}");
        // And a perturbed closed form fails against the adaptive reference.
        var perturbed = times.Select((t, i) => Math.Abs(CurveFunctions.SpringResponse(zeta, period, t) * (1 + 1e-4) - reference[i])).Max();
        Assert.True(perturbed > 1e-5);
    }

    [Theory]
    [InlineData(1.5, 0.3)]
    [InlineData(1.0, 0.3)]
    [InlineData(20.0, 0.1)]
    public void OverdampedAndCriticalSprings_AreMonotonic(double zeta, double period)
    {
        var length = CurveFunctions.SpringSettleSeconds(zeta, period);
        var previous = 0.0;
        for (var i = 1; i <= 400; i++)
        {
            var r = CurveFunctions.SpringResponse(zeta, period, length * i / 400);
            Assert.True(r >= previous - 1e-12, $"at {i}: {r} < {previous}");
            previous = r;
        }
    }

    [Theory]
    [InlineData(0.05, 0.3)]
    [InlineData(0.5, 0.3)]
    [InlineData(0.8, 1.0)]
    public void AnUnderdampedSpring_OvershootsByTheAnalyticPeak(double zeta, double period)
    {
        var w0 = 2 * Math.PI / period;
        var wd = w0 * Math.Sqrt(1 - zeta * zeta);
        var peakT = Math.PI / wd;
        var analytic = 1 + Math.Exp(-zeta * Math.PI / Math.Sqrt(1 - zeta * zeta));
        Assert.Equal(analytic, CurveFunctions.SpringResponse(zeta, period, peakT), 9);
    }

    [Fact]
    public void Springs_EndAtTheExactTarget_AndAreNotNormalized()
    {
        // ζ = 0, capped: the raw response stays in [0, 2], never divided by its endpoint; with a period of 0.75 s the cap
        // (3 s) falls on a full cycle, where r(T) = 0.
        foreach (var period in new[] { 0.7f, 0.75f })
        {
            var undamped = CurveFunctions.Compile(new RAnim.SpringCurve(0, period));
            Assert.Equal(CurveFunctions.SpringCapMs, undamped.LengthMs);
            for (var i = 0; i < 1000; i++)
            {
                var v = undamped.Evaluate(i / 1000.0);
                Assert.InRange(v, -1, 3);
            }
            Assert.Equal(1, undamped.Evaluate(1));
        }
        Assert.Equal(1, CurveFunctions.Compile(RAnim.Curve.Spring()).Evaluate(1));
    }

    [Fact]
    public void TheSpringsLength_FollowsTheSettleEnvelope()
    {
        var spring = new RAnim.SpringCurve(0.5f, 0.4f);
        var compiled = CurveFunctions.Compile(spring);
        var expected = (uint)Math.Ceiling(CurveFunctions.SpringSettleSeconds(0.5f, 0.4f) * 1000);
        Assert.Equal(expected, compiled.LengthMs);
        // At the length the response is within 0.1% of the distance (the envelope bounds it).
        Assert.True(compiled.Residual <= CurveFunctions.SettleFraction, $"{compiled.Residual}");
    }

    [Theory]
    [InlineData(float.NaN, 0.5f)]
    [InlineData(float.PositiveInfinity, 0.5f)]
    [InlineData(-0.1f, 0.5f)]
    [InlineData(0.5f, 0f)]
    [InlineData(0.5f, -1f)]
    [InlineData(0.5f, float.NaN)]
    [InlineData(0.5f, float.PositiveInfinity)]
    public void InvalidSprings_AreImmediate_WithOneReportPerCurve(float zeta, float period)
    {
        using var h = new AnimationHarness();
        var spring = new RAnim.SpringCurve(zeta, period);
        Assert.True(CurveFunctions.Compile(spring).Immediate);
        CurveFunctions.ResetForTests();
        Assert.True(CurveFunctions.Compile(spring).Immediate);
        Assert.Single(h.Reports);
    }

    public static TheoryData<float, float> Extremes()
    {
        var data = new TheoryData<float, float>();
        foreach (var period in new[] { 1e-9f, 1e-6f, 1e-3f, 10f, 1e3f, 1e6f, float.MaxValue })
            foreach (var zeta in new[] { 0f, 1e-9f, 1e-3f, 1f, 1e3f, 1e6f, float.MaxValue })
                data.Add(period, zeta);
        return data;
    }

    [Theory]
    [MemberData(nameof(Extremes))]
    public void SpringLengths_AtTheExtremes_AreBoundedWholeMilliseconds(float period, float zeta)
    {
        using var h = new AnimationHarness();
        var compiled = CurveFunctions.Compile(new RAnim.SpringCurve(zeta, period));
        Assert.False(compiled.Immediate);
        Assert.InRange(compiled.LengthMs, 1u, CurveFunctions.SpringCapMs);
        var settle = CurveFunctions.SpringSettleSeconds(zeta, period);
        var expected = double.IsFinite(settle) ? (uint)Math.Clamp(Math.Ceiling(settle * 1000), 1, CurveFunctions.SpringCapMs) : CurveFunctions.SpringCapMs;
        Assert.Equal(expected, compiled.LengthMs);
        // Every value is finite, and a real tick on MAUI's Tweener writes a finite value in range.
        for (var i = 0; i <= 50; i++) Assert.True(double.IsFinite(compiled.Evaluate(i / 50.0)), $"t = {i / 50.0}");
        Element Tree(double opacity) => Microsoft.UI.Reactor.Maui.Factories.VStack(Microsoft.UI.Reactor.Maui.Factories.Label("x").AutomationId("x")
            .Opacity(opacity).Animate(new RAnim.SpringCurve(zeta, period)));
        h.Render(Tree(1));
        h.Render(Tree(0));
        h.Tick(16);
        var shown = h.Find<IView>("x").Opacity;
        Assert.True(double.IsFinite(shown) && shown is >= 0 and <= 1, $"{shown} after one tick");
        if (compiled.Residual > CurveFunctions.ReportedResidual) Assert.NotEmpty(h.Reports);
        if (period >= 1e6f) Assert.True(compiled.Residual > 0.9, $"{compiled.Residual}");
    }
}
