// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class CategoricalReferenceTests
{
    private sealed record CaseManifest(string CaseId, string Source, int Version, DateOnly Created, string License,
        string Permission, string Input, string Sha256, string Reference, string Unit, string Event, string Order,
        string Support, string Transform, string[] Sampling, string Algorithm, string Randomness, string Precision,
        Tolerances Tolerances)
    {
        public void Validate()
        {
            if (CaseId != "C09-synthetic" || string.IsNullOrWhiteSpace(Source) || Version != 1 || Created == default
                || License != "MIT" || Permission != "original" || Input != "categorical_input.json"
                || Sha256 is not { Length: 64 } || Reference != "categorical_reference.json")
            {
                throw new InvalidDataException("C09 needs the original synthetic input and complete provenance.");
            }

            if (Unit != "one fictional occupant" || Event != "severe" || Order != "rollover, ejection, severity (fastest)"
                || Support != "all eight cells"
                || Sampling is not ["independent Poisson", "fixed AB totals"]
                || Transform != "No omissions or offsets. Group by rollover and ejection using all occupants as denominators."
                || string.IsNullOrWhiteSpace(Algorithm) || Randomness != "deterministic, no seed"
                || string.IsNullOrWhiteSpace(Precision) || Tolerances != new Tolerances(1e-10, 1e-8, 5e-17, 1e-9))
            {
                throw new InvalidDataException("C09 requires the declared measurement, sampling and comparison rules.");
            }
        }
    }

    private sealed record Tolerances(double Absolute, double Relative, double DevianceRounding, double ScaledMargin)
    {
        public void Check(double expected, double actual, double rounding = 0) =>
            Assert.Equal(expected, actual, Absolute + Relative * Math.Abs(expected) + rounding);
    }

    private sealed record Table(string[][] Axes, int[] Counts);

    private sealed record ReferenceResult(string CaseId, int Total, int[] AB, int[] AC, int[] BC, int[] Means,
        int[][] Probabilities, int[] Pearson, decimal Deviance)
    {
        public void CheckExactValues(CaseManifest manifest, Table table)
        {
            if (CaseId != manifest.CaseId)
                throw new InvalidDataException("The results and the input must describe the same fixture.");

            Assert.Equal(234, Total);
            Assert.Equal(Total, table.Counts.Sum());
            Assert.Equal(8, Means.Length);
            Assert.All(Means, value => Assert.True(value > 0));
            Assert.Equal(4, Probabilities.Length);
            Assert.All(Probabilities, ratio => Assert.True(ratio is [> 0, > 0]));
            Assert.True(Pearson is [> 0, > 0]);

            // Zero three-way log contrast means equal parity products. Either product is a common
            // denominator for all eight terms of Pearson's statistic.
            var m = Means;
            var denominator = (long)m[0] * m[3] * m[5] * m[6];
            Assert.Equal(denominator, (long)m[1] * m[2] * m[4] * m[7]);
            long numerator = 0;
            for (var i = 0; i < m.Length; i++)
            {
                var difference = table.Counts[i] - m[i];
                numerator += difference * difference * (denominator / m[i]);
            }

            Assert.Equal(numerator * Pearson[1], denominator * Pearson[0]);
            Assert.Equal(ReferenceDeviance(table.Counts, Means), Deviance);
        }

        // Expand log(n/m) about z = (n - m)/(n + m) using integer division, independently of the fits.
        // See ReferenceValues/README.md for the truncation error and the final rounding rule.
        private static decimal ReferenceDeviance(int[] observed, int[] means)
        {
            var scale = BigInteger.Pow(10, 40);
            var sum = BigInteger.Zero;
            for (var i = 0; i < observed.Length; i++)
            {
                var n = observed[i];
                var difference = n - means[i];
                var total = n + means[i];
                Assert.True(10 * Math.Abs(difference) <= total);
                for (var k = 1; k <= 47; k += 2)
                {
                    sum += scale * 4 * n * BigInteger.Pow(difference, k) / (k * BigInteger.Pow(total, k));
                }
            }

            // Round the positive sum once from 40 to 16 decimal places.
            var unit = BigInteger.Pow(10, 24);
            return (decimal)((sum + unit / 2) / unit) / 10_000_000_000_000_000m;
        }
    }

    private sealed record ProfileReading(string Rollover, string Ejection, int Severe, int Trials);

    // Independently entered by label and denominator, in a different order from the dense cells.
    private static ProfileReading[] SecondReading() =>
    [
        new("yes", "no", 19, 51),
        new("no", "yes", 29, 63),
        new("yes", "yes", 37, 65),
        new("no", "no", 9, 55),
    ];

    private static CaseManifest Manifest() =>
        ReferenceFile.Load("categorical_manifest.json").Deserialize<CaseManifest>(JsonSerializerOptions.Web)!;

    private static Table Read(CaseManifest manifest)
    {
        manifest.Validate();
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", manifest.Input));
        var bytes = Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n"));
        Assert.Equal(manifest.Sha256, Convert.ToHexString(SHA256.HashData(bytes)));
        return JsonSerializer.Deserialize<Table>(bytes, JsonSerializerOptions.Web)!;
    }

    private static void Verify(Table table, ProfileReading[] reading)
    {
        if (table.Axes is not [["rollover", "no", "yes"], ["ejection", "no", "yes"], ["severity", "less severe", "severe"]]
            || table.Counts.Length != 8 || reading.Length != 4)
        {
            throw new InvalidDataException("C09 axis or level order differs.");
        }

        for (var i = 0; i < 4; i++)
        {
            var a = table.Axes[0][1 + i / 2];
            var b = table.Axes[1][1 + i % 2];
            var profile = Array.Find(reading, p => p.Rollover == a && p.Ejection == b);
            if (profile is null)
                throw new InvalidDataException($"Missing second reading at rollover={a}, ejection={b}.");

            if (table.Counts[2 * i + 1] != profile.Severe || table.Counts[2 * i] != profile.Trials - profile.Severe)
            {
                throw new InvalidDataException($"C09 disagrees at rollover={a}, ejection={b}.");
            }
        }
    }

    [Fact]
    public void C09RejectsIncompleteOrUnclearedSources()
    {
        var source = Manifest();
        source.Validate();
        Assert.Throws<InvalidDataException>(() => (source with { CaseId = "C09" }).Validate());
        Assert.Throws<InvalidDataException>(() => (source with { Support = "unknown" }).Validate());
        Assert.Throws<InvalidDataException>(() => (source with { Source = " " }).Validate());
        Assert.Throws<InvalidDataException>(() => (source with { License = "" }).Validate());
        Assert.Throws<InvalidDataException>(() => (source with { Permission = "requires review" }).Validate());
        Assert.Throws<InvalidDataException>(() => (source with { Sha256 = "" }).Validate());
        Assert.Throws<InvalidDataException>(() => (source with { Event = "less severe" }).Validate());
        Assert.Throws<InvalidDataException>(() => (source with { Sampling = ["independent Poisson"] }).Validate());
        Assert.Throws<InvalidDataException>(() => (source with { Precision = "" }).Validate());
        Assert.Throws<InvalidDataException>(() => (source with { Randomness = "" }).Validate());
    }

    [Fact]
    public void C09CannotSubstituteBookResultsForSyntheticEvidence()
    {
        var source = Manifest();
        var table = Read(source);
        var reference = ReferenceFile.Load(source.Reference).Deserialize<ReferenceResult>(JsonSerializerOptions.Web)!;
        var other = reference with { CaseId = "C09" };
        Assert.Throws<InvalidDataException>(() => other.CheckExactValues(source, table));
    }

    [Fact]
    public void C09DetectsADuplicateKeyInTheSecondReading()
    {
        var table = Read(Manifest());
        var reading = SecondReading();
        reading[0] = reading[1];
        Assert.Throws<InvalidDataException>(() => Verify(table, reading));
    }

    [Fact]
    public void C09DetectsASwappedLevel()
    {
        var table = Read(Manifest());
        Array.Reverse(table.Axes[1], 1, 2);
        Assert.Throws<InvalidDataException>(() => Verify(table, SecondReading()));
    }

    [Fact]
    public void C09DetectsATranscriptionErrorEvenWhenTheTotalIsUnchanged()
    {
        var table = Read(Manifest());
        table.Counts[4]--;
        table.Counts[5]++;
        Assert.Throws<InvalidDataException>(() => Verify(table, SecondReading()));
    }

    [Fact]
    public void C09DetectsAChangedDenominator()
    {
        var table = Read(Manifest());
        var reading = SecondReading();
        reading[0] = reading[0] with { Trials = 52 };
        Assert.Throws<InvalidDataException>(() => Verify(table, reading));
    }

    [Fact]
    public void C09BothFitsMatchTheIndependentMarginSolution()
    {
        var source = Manifest();
        var table = Read(source);
        Verify(table, SecondReading());
        var expected = ReferenceFile.Load(source.Reference).Deserialize<ReferenceResult>(JsonSerializerOptions.Web)!;
        expected.CheckExactValues(source, table);
        var tolerance = source.Tolerances;
        var token = TestContext.Current.CancellationToken;

        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("A", [0, 0, 0, 0, 1, 1, 1, 1])
            .Continuous("B", [0, 0, 1, 1, 0, 0, 1, 1])
            .Continuous("C", [0, 1, 0, 1, 0, 1, 0, 1])
            .Interaction("A", "B").Interaction("A", "C").Interaction("B", "C").Build();
        var cells = new RegressionSpec(design, Response.Poisson(table.Counts), Link.Log);
        var options = new CountFitOptions { RankTolerance = 1e-13 };
        var recorded = GeneralizedLinearModel.FitPoisson(cells, options, token);
        Assert.Equal(options, recorded.Record.Count);
        var fit = recorded.GetFitOrThrow();
        Assert.Equal((7, 1), (fit.Rank, fit.DegreesOfFreedom));

        var m = expected.Means;
        for (var i = 0; i < m.Length; i++)
        {
            tolerance.Check(m[i], fit.FittedValues[i]);
        }

        // For each margin, pair a cell with the one that differs only on the omitted axis.
        CheckMargins(expected.AB, [0, 2, 4, 6], 1);
        CheckMargins(expected.AC, [0, 1, 4, 5], 2);
        CheckMargins(expected.BC, [0, 1, 2, 3], 4);

        var profiles = new DesignMatrixBuilder().Intercept()
            .Continuous("A", [0, 0, 1, 1]).Continuous("B", [0, 1, 0, 1]).Build();
        var events = table.Counts.Where((_, i) => i % 2 == 1).ToArray();
        var totals = Enumerable.Range(0, 4).Select(i => table.Counts[2 * i] + events[i]).ToArray();
        Assert.Equal(expected.AB, totals);
        var groups = new RegressionSpec(profiles, Response.Binomial(events, totals), Link.Logit);
        var logit = GeneralizedLinearModel.FitBinomial(groups, token).GetFitOrThrow();
        Assert.Equal((3, 1), (logit.Rank, logit.DegreesOfFreedom));
        for (var i = 0; i < 4; i++)
        {
            var probability = expected.Probabilities[i];
            Assert.Equal(probability[0] * expected.AB[i], probability[1] * m[2 * i + 1]);
            tolerance.Check((double)probability[0] / probability[1], logit.FittedValues[i]);
            var pair = fit.FittedValues.Slice(2 * i, 2);
            tolerance.Check(logit.FittedValues[i], pair[1] / (pair[0] + pair[1]));
        }

        // Conditioning on the AB totals removes exactly their independent Poisson log masses.
        var logMass = 0.0;
        foreach (var total in totals)
        {
            logMass += total * (Math.Log(total) - 1);
            for (var j = 2; j <= total; j++)
                logMass -= Math.Log(j);
        }

        tolerance.Check(logMass, fit.LogLikelihood - logit.LogLikelihood);

        CountFit[] models = [fit, logit];
        foreach (var model in models)
        {
            var pearson = model.PearsonResiduals.ToArray().Sum(r => r * r);
            tolerance.Check((double)expected.Pearson[0] / expected.Pearson[1], pearson);
            tolerance.Check((double)expected.Deviance, model.Deviance, tolerance.DevianceRounding);
        }

        void CheckMargins(int[] targets, ReadOnlySpan<int> first, int stride)
        {
            Assert.Equal(first.Length, targets.Length);
            for (var i = 0; i < first.Length; i++)
            {
                var j = first[i];
                var k = j + stride;
                Assert.Equal(targets[i], table.Counts[j] + table.Counts[k]);
                Assert.Equal(targets[i], m[j] + m[k]);
                Assert.Equal(targets[i], fit.FittedValues[j] + fit.FittedValues[k], targets[i] * tolerance.ScaledMargin);
            }
        }
    }
}
