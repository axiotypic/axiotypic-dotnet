// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Whole-batch leave-one-out scores, calculated without the model, sampler or scoring library.</summary>
public sealed class WorkflowReferenceTests
{
    private const int Trials = 10;
    private static readonly int[] s_counts = [1, 1, 2, 2, 2, 3, 3, 4, 5, 5, 5, 5, 6, 7, 7, 8, 8, 8, 9, 9];

    // Full precision for the sample checks. ReferenceValues/README.md gives the integration and rounding checks.
    internal const double Common = -56.5307104041059;
    internal const double Varying = -47.626719919707;
    internal const double Separate = -36.65029976523338;
    internal const double Balanced = -58.56053467167823;
    internal const double OriginalError = 2.498892192149464;
    internal const double BalancedError = 4.635688998658453;

    /// <summary>The results of a Python script, which also has the exact shares of simulated datasets.</summary>
    internal static readonly JsonElement Exact = JsonElement.Parse(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "batch_comparison.json")));

    [Theory]
    [InlineData("original", Separate, OriginalError)]
    [InlineData("balanced", Balanced, BalancedError)]
    public void ThePythonScriptGivesTheSameScores(string name, double separate, double error)
    {
        Assert.Equal(s_counts, Exact.GetProperty("successes").EnumerateArray().Select(count => count.GetInt32()));
        var assignment = Exact.GetProperty("assignments").GetProperty(name);
        Func<int, char> label = name == "original" ? Original : Reassigned;
        Assert.Equal(string.Concat(Enumerable.Range(0, s_counts.Length).Select(label)), assignment.GetProperty("labels").GetString());
        var scores = assignment.GetProperty("elpd");
        Assert.Equal(Common, scores.GetProperty("common").GetDouble(), 1e-10);
        Assert.Equal(Varying, scores.GetProperty("varying").GetDouble(), 1e-10);
        Assert.Equal(separate, scores.GetProperty("separate").GetDouble(), 1e-10);
        var change = assignment.GetProperty("separateMinusVarying");
        Assert.Equal(separate - Varying, change.GetProperty("difference").GetDouble(), 1e-10);
        Assert.Equal(error, change.GetProperty("standardError").GetDouble(), 1e-10);
    }

    [Fact]
    public void OnlyTheAssignmentChanges()
    {
        var path = Path.Combine(SampleProgram.DirectoryFor("Workflow"), "Batches.csv");
        var rows = File.ReadAllLines(path);
        Assert.Equal("key,successes,trials,original,balanced", rows[0]);
        Assert.Equal(s_counts.Length + 1, rows.Length);
        for (var i = 0; i < s_counts.Length; i++)
        {
            Assert.Equal(FormattableString.Invariant(
                $"{i + 1:D2},{s_counts[i]},{Trials},{Original(i)},{Reassigned(i)}"), rows[i + 1]);
        }
    }

    [Fact]
    public void BetaPosteriorsGiveTheSignedDifferenceAndDeletionEffect()
    {
        var a = Shapes(Original, 'A');
        var b = Shapes(Original, 'B');
        Assert.Equal((30, 74), a);
        Assert.Equal((74, 30), b);
        Assert.Equal(440.0 / 104, Trials * (Mean(b) - Mean(a)), 1e-14);
        var omitted = Shapes(Original, 'A', omit: 8);
        Assert.Equal((25, 69), omitted);
        Assert.Equal(0.225, Trials * (Mean(a) - Mean(omitted)), 0.0001);
        Assert.Equal((52, 52), Shapes(Reassigned, 'A'));
        Assert.Equal((52, 52), Shapes(Reassigned, 'B'));

        static double Mean((int A, int B) shapes) => (double)shapes.A / (shapes.A + shapes.B);
    }

    [Fact]
    public void WholeBatchPredictionsGiveTheReversalAndItsPairedError()
    {
        var common = Conjugate(_ => 'A');
        var separate = Conjugate(Original);
        var balanced = Conjugate(Reassigned);
        var varying = Integrated(120, 240, 8);
        Assert.Equal(Common, common.Sum(), 1e-11);
        Assert.Equal(Separate, separate.Sum(), 1e-11);
        Assert.Equal(Balanced, balanced.Sum(), 1e-11);
        Assert.Equal(Varying, varying.Sum(), 1e-10);

        // The varying model sees no labels. Each experiment pairs its own units with the same reference.
        CheckPair(separate, varying, 10.97642015447363, OriginalError);
        CheckPair(balanced, varying, -10.93381475197123, BalancedError);
    }

    [Fact]
    public void VaryingRateScoresAreStableUnderSeparateChangesOfGridAndLimits()
    {
        var fine = Integrated(120, 240, 8);
        Check(Integrated(60, 240, 8));
        Check(Integrated(120, 120, 8));
        // Keep the same spacing in z when removing one unit from each end.
        Check(Integrated(120, 210, 7));

        void Check(double[] other)
        {
            for (var i = 0; i < fine.Length; i++)
            {
                Assert.Equal(fine[i], other[i], 1e-10);
            }
        }
    }

    private static char Original(int i) => i < 10 ? 'A' : 'B';
    private static char Reassigned(int i) => Math.Min(i, 19 - i) % 2 == 0 ? 'A' : 'B';

    private static void CheckPair(double[] candidate, double[] reference, double total, double error)
    {
        var differences = candidate.Zip(reference, (x, y) => x - y).ToArray();
        var mean = differences.Average();
        var n = differences.Length;
        var variance = differences.Sum(d => (d - mean) * (d - mean)) / (n - 1);
        Assert.Equal(total, differences.Sum(), 1e-10);
        Assert.Equal(error, Math.Sqrt(n * variance), 1e-10);
    }

    private static (int A, int B) Shapes(Func<int, char> label, char group, int omit = -1)
    {
        var a = 2;
        var b = 2;
        for (var i = 0; i < s_counts.Length; i++)
        {
            if (i != omit && label(i) == group)
            {
                a += s_counts[i];
                b += Trials - s_counts[i];
            }
        }

        return (a, b);
    }

    private static double[] Conjugate(Func<int, char> label) =>
        [.. s_counts.Select((count, i) =>
        {
            var (a, b) = Shapes(label, label(i), i);
            return LogMass(count, a, b);
        })];

    // Midpoints in p and z = log(concentration) - 1. The full evidence divided by the evidence
    // without row i is its predictive mass. Grid area and normalizing constants cancel in the ratio.
    private static double[] Integrated(int means, int heights, double limit)
    {
        var full = 0.0;
        var omitted = new double[Trials + 1];
        var logMass = new double[Trials + 1];
        for (var j = 0; j < heights; j++)
        {
            var z = limit * ((2 * (j + 0.5) / heights) - 1);
            var size = Math.Exp(1 + z);
            for (var i = 0; i < means; i++)
            {
                var p = (i + 0.5) / means;
                var logJoint = Math.Log(6 * p * (1 - p)) - (0.5 * z * z);
                for (var count = 1; count < Trials; count++)
                {
                    logMass[count] = LogMass(count, p * size, (1 - p) * size);
                }

                foreach (var count in s_counts)
                {
                    logJoint += logMass[count];
                }

                full += Math.Exp(logJoint);
                // Equal counts have equal predictions. Omit a single occurrence.
                for (var count = 1; count < Trials; count++)
                {
                    omitted[count] += Math.Exp(logJoint - logMass[count]);
                }
            }
        }

        return [.. s_counts.Select(count => Math.Log(full / omitted[count]))];
    }

    private static double LogMass(int count, double a, double b)
    {
        // Choose(10, count) times the ratio of rising factorials.
        ReadOnlySpan<int> choose = [1, 10, 45, 120, 210, 252, 210, 120, 45, 10, 1];
        var value = Math.Log(choose[count]);
        for (var i = 0; i < Trials; i++)
        {
            var numerator = i < count ? a + i : b + (i - count);
            value += Math.Log(numerator) - Math.Log(a + b + i);
        }

        return value;
    }
}
