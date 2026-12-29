// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

/// <summary>Checks the distribution, reported inference and next random word for both NumPy engines.</summary>
public sealed class StatisticalResamplingReferenceTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("statistical_resampling.json");

    public static TheoryData<string> ReplicateCases => ReferenceFile.Names(s_reference.GetProperty("bootstrap"));

    public static TheoryData<string> JackknifeCases => ReferenceFile.Names(s_reference.GetProperty("jackknife"));

    public static TheoryData<string, BootstrapIntervalMethod, AlternativeHypothesis> BootstrapCases
    {
        get
        {
            var cases = new TheoryData<string, BootstrapIntervalMethod, AlternativeHypothesis>();
            foreach (var entry in s_reference.GetProperty("bootstrap").EnumerateArray())
            {
                foreach (var method in Enum.GetValues<BootstrapIntervalMethod>())
                {
                    foreach (var alternative in Enum.GetValues<AlternativeHypothesis>())
                    {
                        cases.Add(entry.GetProperty("name").GetString()!, method, alternative);
                    }
                }
            }

            return cases;
        }
    }

    public static TheoryData<string, AlternativeHypothesis> PermutationCases
    {
        get
        {
            var cases = new TheoryData<string, AlternativeHypothesis>();
            foreach (var entry in s_reference.GetProperty("permutation").EnumerateArray())
            {
                foreach (var alternative in Enum.GetValues<AlternativeHypothesis>())
                {
                    cases.Add(entry.GetProperty("name").GetString()!, alternative);
                }
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(ReplicateCases))]
    public void ReplicatesMatchNumPyDraws(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("bootstrap"), name);
        var sample = ReferenceFile.Doubles(entry.GetProperty("sample"));
        var first = ReferenceFile.Doubles(entry.GetProperty("first"));
        var rng = Create(entry, 811);
        var values = Bootstrap.Replicates(sample, Statistic(entry), entry.GetProperty("iterations").GetInt32(), rng);
        Assert.Equal(first, values[..first.Length]);
        Assert.Equal(entry.GetProperty("standardError").GetDouble(), Stats.StandardDeviation(values), 1e-12);
        Assert.Equal(entry.GetProperty("trailing").GetUInt32(), rng.NextUInt32());
    }

    [Theory]
    [MemberData(nameof(BootstrapCases))]
    public void BootstrapMatchesSciPy(string name, BootstrapIntervalMethod method, AlternativeHypothesis alternative)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("bootstrap"), name);
        var sample = ReferenceFile.Doubles(entry.GetProperty("sample"));
        var level = entry.GetProperty("level").GetDouble();
        var iterations = entry.GetProperty("iterations").GetInt32();
        var rng = Create(entry, 811);
        var result = Bootstrap.ConfidenceInterval(sample, Statistic(entry), iterations, rng, level, method, alternative);
        Assert.Equal(method, result.Method);
        Assert.Equal(alternative, result.Alternative);
        Assert.Equal(level, result.Level);
        Assert.Equal(iterations, result.Iterations);
        Assert.Equal(entry.GetProperty("estimate").GetDouble(), result.Estimate);
        Assert.Equal(entry.GetProperty("standardError").GetDouble(), result.StandardError, 1e-12);
        var field = method switch
        {
            BootstrapIntervalMethod.Percentile => "percentile",
            BootstrapIntervalMethod.Basic => "basic",
            BootstrapIntervalMethod.BiasCorrectedAndAccelerated => "bca",
            _ => throw new ArgumentOutOfRangeException(nameof(method)),
        };
        var limits = entry.GetProperty(field).GetProperty(Tail(alternative));
        // Rounding in the adjusted probability moves the quantile index by
        // the rounding error times the number of bootstrap replicates.
        if (alternative == AlternativeHypothesis.Less)
        {
            Assert.Equal(JsonValueKind.Null, limits[0].ValueKind);
            Assert.Equal(double.NegativeInfinity, result.Lower);
        }
        else
        {
            Assert.Equal(limits[0].GetDouble(), result.Lower, 1e-11);
        }

        if (alternative == AlternativeHypothesis.Greater)
        {
            Assert.Equal(JsonValueKind.Null, limits[1].ValueKind);
            Assert.Equal(double.PositiveInfinity, result.Upper);
        }
        else
        {
            Assert.Equal(limits[1].GetDouble(), result.Upper, 1e-11);
        }

        Assert.Equal(entry.GetProperty("trailing").GetUInt32(), rng.NextUInt32());
    }

    [Theory]
    [MemberData(nameof(JackknifeCases))]
    public void JackknifeMatchesNumPyDeleteOneEstimates(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("jackknife"), name);
        var sample = ReferenceFile.Doubles(entry.GetProperty("sample"));
        var statistic = Statistic(entry);
        var expected = ReferenceFile.Doubles(entry.GetProperty("replicates"));
        var actual = Jackknife.Replicates(sample, statistic);
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < actual.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], 1e-13);
        }

        var result = Jackknife.Estimate(sample, statistic);
        Assert.Equal(entry.GetProperty("estimate").GetDouble(), result.Estimate);
        Assert.Equal(entry.GetProperty("standardError").GetDouble(), result.StandardError, 1e-13);
        Assert.Equal(entry.GetProperty("bias").GetDouble(), result.Bias, 1e-13);
        Assert.Equal(entry.GetProperty("corrected").GetDouble(), result.BiasCorrectedEstimate, 1e-13);
    }

    [Theory]
    [MemberData(nameof(PermutationCases))]
    public void PermutationTestsMatchSciPy(string name, AlternativeHypothesis alternative)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("permutation"), name);
        var x = ReferenceFile.Doubles(entry.GetProperty("x"));
        var y = ReferenceFile.Doubles(entry.GetProperty("y"));
        var iterations = entry.GetProperty("iterations").GetInt32();
        var kind = entry.GetProperty("kind").GetString();
        var statistic = kind == "pairings" ? null : Statistic(entry);
        var expected = ReferenceFile.Doubles(entry.GetProperty("first"));
        var calls = 0;
        var rng = Create(entry, 292);
        var result = kind switch
        {
            "independent" => PermutationTest.TwoSample(x, y, Evaluate, iterations, rng, alternative),
            "samples" => PermutationTest.Paired(x, y, Evaluate, iterations, rng, alternative),
            "pairings" => PermutationTest.Pairings(x, y, Evaluate, iterations, rng, alternative),
            _ => throw new InvalidOperationException(),
        };

        Assert.Equal(alternative, result.Alternative);
        Assert.Equal(entry.GetProperty("observed").GetDouble(), result.Statistic, 1e-14);
        Assert.Equal(entry.GetProperty("count").GetInt32(), result.Permutations);
        Assert.Equal(result.Permutations + 1, calls);
        Assert.Equal(entry.GetProperty("exact").GetBoolean(), result.IsExact);
        Assert.Equal(entry.GetProperty(Tail(alternative)).GetDouble(), result.PValue);
        Assert.Equal(entry.GetProperty("trailing").GetUInt32(), rng.NextUInt32());

        double Evaluate(ReadOnlySpan<double> a, ReadOnlySpan<double> b)
        {
            var value = statistic is null ? Stats.PearsonCorrelation(a, b) : statistic(a) - statistic(b);
            if (calls > 0 && calls <= expected.Length)
            {
                Assert.Equal(expected[calls - 1], value, 1e-14);
            }

            calls++;
            return value;
        }
    }

    private static string Tail(AlternativeHypothesis alternative) => alternative switch
    {
        AlternativeHypothesis.TwoSided => "two-sided",
        AlternativeHypothesis.Less => "less",
        AlternativeHypothesis.Greater => "greater",
        _ => throw new ArgumentOutOfRangeException(nameof(alternative)),
    };

    private static Func<ReadOnlySpan<double>, double> Statistic(JsonElement entry) =>
        entry.GetProperty("statistic").GetString() switch
        {
            "mean" => Stats.Mean,
            "median" => sample => Stats.Median(sample),
            "var" => sample => Stats.PopulationVariance(sample),
            _ => throw new ArgumentOutOfRangeException(nameof(entry)),
        };

    private static IRandomSource Create(JsonElement entry, uint seed)
    {
        var child = entry.GetProperty("stream");
        uint? stream = child.ValueKind == JsonValueKind.Null ? null : child.GetUInt32();
        return entry.GetProperty("engine").GetString() switch
        {
            "PCG64DXSM" => new Pcg64Dxsm(seed, stream),
            "Philox" => new Philox(seed, stream),
            _ => throw new ArgumentOutOfRangeException(nameof(entry)),
        };
    }
}
