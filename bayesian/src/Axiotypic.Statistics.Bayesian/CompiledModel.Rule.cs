// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// A prototype of the choices in https://github.com/axiotypic/axiotypic-dotnet/issues/1759. Do not merge it.
// Set AXIOTYPIC_RULE to 1, 2, 3 or 4, the numbers of the choices in the issue. The default is 1, which changes nothing.
// AXIOTYPIC_TINY sets the absolute error that choice 4 accepts.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    // 1: refuse only an overflow that a log-sum uses. 2: also one that meets a sum or a product. 3: every overflow.
    // 4: find limits for the exact value, and refuse only a result that the limits do not settle.
    private static readonly string s_rule = Environment.GetEnvironmentVariable("AXIOTYPIC_RULE") ?? "1";
    private static readonly double s_tiny = double.Parse(Environment.GetEnvironmentVariable("AXIOTYPIC_TINY")
        ?? "2.2250738585072014e-308", System.Globalization.CultureInfo.InvariantCulture);

    private static Step WithRule(in Step step) => s_rule switch
    {
        "3" => step with { AllowsLogOfZero = true }, // Forward then checks every element of the step.
        "4" => step with { AllowsLogOfZero = false, LogSumInputs = null },
        _ => step,
    };

    private static bool IsOverflowAt(Expr node, ReadOnlySpan<double> x, ReadOnlySpan<double> y, ReadOnlySpan<double> output, int i)
    {
        if (!double.IsInfinity(output[i]) || node.Operation is Operation.Gather or Operation.Concat or Operation.Constant)
        {
            return false;
        }

        // A quotient by zero has no value, even if a log of zero is the dividend.
        if (node.Operation == Operation.Divide && y[y.Length == 1 ? 0 : i] == 0)
        {
            return true;
        }

        if (node.Operation == Operation.BinomialOfLog)
        {
            return x[x.Length == 1 ? 0 : i] is < 0 and > double.NegativeInfinity;
        }

        if (GivesLogOfZero(node) && !(node.Operation == Operation.Log && double.IsPositiveInfinity(output[i])))
        {
            return false;
        }

        return node.Operation is Operation.Sum or Operation.CumulativeSum or Operation.LogSumExp or Operation.Dot
            ? !Reads(node, x, y, output.Length, i, static v => double.IsInfinity(v))
            : !Step.ReadsInfinity(node, x, y, i, output.Length);
    }

    // Whether any element that feeds this row has the property. An operand with one value per row holds the same rows.
    private static bool Reads(Expr node, ReadOnlySpan<double> x, ReadOnlySpan<double> y, int length, int i, Func<double, bool> has)
    {
        var whole = node.Operation is Operation.Dot or Operation.Sum or Operation.LogSumExp or Operation.CumulativeSum;
        return Operand(x, whole) || Operand(y, false);

        bool Operand(ReadOnlySpan<double> v, bool all)
        {
            if (!all && (v.Length == length || v.Length == 1))
            {
                return has(v[v.Length == 1 ? 0 : i]);
            }

            var end = node.Operation == Operation.CumulativeSum ? Math.Min(i + 1, v.Length) : v.Length;
            for (var j = 0; j < end; j++)
            {
                if (has(v[j])) return true;
            }

            return false;
        }
    }

    // Choice 2. A mark follows each infinity from an overflow. NaN replaces what a sum or a product makes of it.
    private static void RefuseSumsAndProducts(Step[] plan, Span<double> values)
    {
        var marks = new double[values.Length];
        foreach (var step in plan)
        {
            var node = step.Node;
            var output = values.Slice(step.Start, node.Length);
            var x = values.Slice(step.Left, node.Left?.Length ?? 0);
            var y = node.Right is { } r ? values.Slice(step.Right, r.Length) : default;
            var mx = marks.AsSpan(step.Left, x.Length);
            var my = node.Right is null ? default : marks.AsSpan(step.Right, y.Length);
            var mark = marks.AsSpan(step.Start, node.Length);
            if (node.Operation is Operation.Gather or Operation.Concat)
            {
                Step.ForwardMarks(node, mx, my, mark);
                // Recompute, because an earlier step can now hold NaN.
                Step.ForwardMarks(node, x, y, output);
                continue;
            }

            for (var i = 0; i < output.Length; i++)
            {
                if (Reads(node, x, y, output.Length, i, double.IsNaN))
                {
                    output[i] = double.NaN;
                    continue;
                }

                var isMarked = Reads(node, mx, my, output.Length, i, static v => v != 0);
                if (isMarked && node.Operation is Operation.Add or Operation.Subtract or Operation.Sum or Operation.CumulativeSum
                    or Operation.Dot or Operation.Multiply)
                {
                    if (isMarked) output[i] = double.NaN;
                }
                else if (double.IsInfinity(output[i]) && (isMarked || IsOverflowAt(node, x, y, output, i)))
                {
                    mark[i] = 1;
                }
            }
        }
    }

    // Choice 4. Replaces each value that the bounds do not settle with NaN. Only the results are read after this.
    private static void RefuseUnsettled(Step[] plan, Span<double> values)
    {
        var lo = new double[values.Length];
        var hi = new double[values.Length];
        foreach (var step in plan)
        {
            Bound(step, values, lo, hi);
        }

        foreach (var step in plan)
        {
            for (var i = step.Start; i < step.Start + step.Node.Length; i++)
            {
                if (double.IsFinite(values[i]) && lo[i] != hi[i]
                    && !(hi[i] - lo[i] <= Math.Max(s_tiny, 1e-12 * Math.Abs(values[i]))))
                {
                    values[i] = double.NaN;
                }
            }
        }
    }

    private static void Bound(in Step step, ReadOnlySpan<double> values, double[] lows, double[] highs)
    {
        var node = step.Node;
        var n = node.Length;
        var output = values.Slice(step.Start, n);
        var x = values.Slice(step.Left, node.Left?.Length ?? 0);
        var y = node.Right is { } r ? values.Slice(step.Right, r.Length) : default;
        ReadOnlySpan<double> xl = lows.AsSpan(step.Left, x.Length), xh = highs.AsSpan(step.Left, x.Length);
        ReadOnlySpan<double> yl = node.Right is null ? default : lows.AsSpan(step.Right, y.Length);
        ReadOnlySpan<double> yh = node.Right is null ? default : highs.AsSpan(step.Right, y.Length);
        var lo = lows.AsSpan(step.Start, n);
        var hi = highs.AsSpan(step.Start, n);
        if (Same(xl, xh) && Same(yl, yh))
        {
            output.CopyTo(lo);
            output.CopyTo(hi);
            for (var i = 0; i < n; i++)
            {
                if (IsOverflowAt(node, x, y, output, i))
                {
                    // A quotient by zero has no value. Terms of both signs can overflow on the way to a total that fits.
                    var unknown = (node.Operation == Operation.Divide && y[y.Length == 1 ? 0 : i] == 0)
                        || (node.Operation is Operation.Sum or Operation.CumulativeSum or Operation.Dot && !SameSigns(node, x));
                    lo[i] = unknown || output[i] < 0 ? double.NegativeInfinity : double.MaxValue;
                    hi[i] = unknown || output[i] > 0 ? double.PositiveInfinity : double.MinValue;
                }
            }

            return;
        }

        switch (node.Operation)
        {
            // Each of these increases with every operand.
            case Operation.Exp or Operation.Expm1 or Operation.Log or Operation.Sqrt or Operation.Logistic or Operation.LogLogistic
                or Operation.ScaledLogistic or Operation.PartialCorrelation or Operation.Phi or Operation.LogPhi
                or Operation.Add or Operation.Max or Operation.Min or Operation.LogAddExp:
                Step.ForwardRows(node, 0, xl, yl, lo);
                Step.ForwardRows(node, 0, xh, yh, hi);
                break;
            case Operation.Gather or Operation.Concat:
                Step.ForwardMarks(node, xl, yl, lo);
                Step.ForwardMarks(node, xh, yh, hi);
                break;
            case Operation.LogSumExp:
                lo[0] = LogSumKernels.LogSumExp(xl);
                hi[0] = LogSumKernels.LogSumExp(xh);
                break;
            case Operation.Sum:
                (lo[0], hi[0]) = (0, 0);
                for (var j = 0; j < x.Length; j++) (lo[0], hi[0]) = (Low(lo[0] + xl[j]), High(hi[0] + xh[j]));
                break;
            case Operation.CumulativeSum:
                var (a, b) = (0.0, 0.0);
                for (var j = 0; j < n; j++) (lo[j], hi[j]) = (a, b) = (Low(a + xl[j]), High(b + xh[j]));
                break;
            case Operation.Negate or Operation.Log1mExp:
                Step.ForwardRows(node, 0, xh, yh, lo);
                Step.ForwardRows(node, 0, xl, yl, hi);
                break;
            case Operation.Subtract:
                Step.ForwardRows(node, 0, xl, yh, lo);
                Step.ForwardRows(node, 0, xh, yl, hi);
                break;
            case Operation.Multiply or Operation.Divide:
                for (var i = 0; i < n; i++)
                {
                    int p = x.Length == 1 ? 0 : i, q = y.Length == 1 ? 0 : i;
                    (lo[i], hi[i]) = node.Operation == Operation.Multiply ? Product(xl[p], xh[p], yl[q], yh[q])
                        : Quotient(xl[p], xh[p], yl[q], yh[q]);
                }

                break;
            case Operation.Dot:
                for (var i = 0; i < n; i++)
                {
                    (lo[i], hi[i]) = (0, 0);
                    for (var j = 0; j < x.Length; j++)
                    {
                        var c = node.Data![(j * n) + i];
                        var (u, v) = Product(c, c, xl[j], xh[j]);
                        (lo[i], hi[i]) = (Low(lo[i] + u), High(hi[i] + v));
                    }
                }

                break;
            default:
                lo.Fill(double.NegativeInfinity);
                hi.Fill(double.PositiveInfinity);
                break;
        }

        for (var i = 0; i < n; i++)
        {
            // Rows whose own operands are exact keep their exact value.
            lo[i] = Low(lo[i]);
            hi[i] = High(hi[i]);
            if (lo[i] > hi[i]) (lo[i], hi[i]) = (hi[i], lo[i]);
            // The bounds only matter in rows that an inexact operand reaches.
            if (!Inexact(node, xl, xh, yl, yh, n, i))
            {
                lo[i] = hi[i] = output[i];
                if (IsOverflowAt(node, x, y, output, i))
                {
                    lo[i] = output[i] > 0 ? double.MaxValue : double.NegativeInfinity;
                    hi[i] = output[i] > 0 ? double.PositiveInfinity : double.MinValue;
                }
            }
        }
    }

    private static bool Inexact(Expr node, ReadOnlySpan<double> xl, ReadOnlySpan<double> xh, ReadOnlySpan<double> yl,
        ReadOnlySpan<double> yh, int n, int i)
    {
        if (node.Operation == Operation.Gather) return xl[node.Indices![i]] != xh[node.Indices[i]];
        if (node.Operation == Operation.Concat) return i < xl.Length ? xl[i] != xh[i] : yl[i - xl.Length] != yh[i - xl.Length];
        var whole = node.Operation is Operation.Dot or Operation.Sum or Operation.LogSumExp or Operation.CumulativeSum;
        return Differs(xl, xh, whole) || Differs(yl, yh, false);

        bool Differs(ReadOnlySpan<double> l, ReadOnlySpan<double> h, bool all)
        {
            if (!all && (l.Length == n || l.Length == 1)) return Different(l[l.Length == 1 ? 0 : i], h[h.Length == 1 ? 0 : i]);
            return !Same(l, h);
        }
    }

    private static bool Different(double l, double h) => l != h && !(double.IsNaN(l) && double.IsNaN(h));

    private static bool Same(ReadOnlySpan<double> l, ReadOnlySpan<double> h)
    {
        for (var i = 0; i < l.Length; i++) if (Different(l[i], h[i])) return false;
        return true;
    }

    private static bool SameSigns(Expr node, ReadOnlySpan<double> x)
    {
        if (node.Operation == Operation.Dot) return false;
        bool negative = false, positive = false;
        foreach (var v in x) { negative |= v < 0; positive |= v > 0; }
        return !(negative && positive);
    }

    // The exact value is a finite number, so an endpoint never has to pass the largest double from the inside.
    private static double Low(double v) => double.IsNaN(v) ? double.NegativeInfinity : double.IsPositiveInfinity(v) ? double.MaxValue : v;
    private static double High(double v) => double.IsNaN(v) ? double.PositiveInfinity : double.IsNegativeInfinity(v) ? double.MinValue : v;

    private static (double, double) Product(double al, double ah, double bl, double bh)
    {
        double p = Of(al, bl), q = Of(al, bh), r = Of(ah, bl), s = Of(ah, bh);
        return (Low(Math.Min(Math.Min(p, q), Math.Min(r, s))), High(Math.Max(Math.Max(p, q), Math.Max(r, s))));
        static double Of(double a, double b) => a == 0 || b == 0 ? 0 : a * b;
    }

    private static (double, double) Quotient(double al, double ah, double bl, double bh)
    {
        if (bl <= 0 && bh >= 0) return (double.NegativeInfinity, double.PositiveInfinity);
        var (l, h) = (double.PositiveInfinity, double.NegativeInfinity);
        foreach (var a in (ReadOnlySpan<double>)[al, ah])
        {
            foreach (var b in (ReadOnlySpan<double>)[bl, bh])
            {
                if (double.IsInfinity(a) && double.IsInfinity(b))
                {
                    var limit = Math.Sign(a) * Math.Sign(b) * double.PositiveInfinity;
                    (l, h) = (Math.Min(l, Math.Min(0, limit)), Math.Max(h, Math.Max(0, limit)));
                    continue;
                }

                (l, h) = (Math.Min(l, a / b), Math.Max(h, a / b));
            }
        }

        return (Low(l), High(h));
    }

    private readonly partial record struct Step
    {
        internal static void ForwardMarks(Expr node, ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> output)
        {
            if (node.Operation == Operation.Concat)
            {
                x.CopyTo(output);
                y.CopyTo(output[x.Length..]);
                return;
            }

            for (var i = 0; i < output.Length; i++) output[i] = x[node.Indices![i]];
        }
    }
}
