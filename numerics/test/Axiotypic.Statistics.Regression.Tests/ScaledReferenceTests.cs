// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

/// <summary>Compares tests and intervals with the 50-digit results in scaled_inference.json.</summary>
public sealed class ScaledReferenceTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("scaled_inference.json");
    private static readonly JsonElement s_cases = s_reference.GetProperty("cases");

    public static TheoryData<string> Names => ReferenceFile.Names(s_cases);

    [Theory]
    [MemberData(nameof(Names))]
    public void EveryTestAndIntervalAgreesWithMpmath(string name)
    {
        var reference = ReferenceFile.Find(s_cases, name);
        var spec = ExtendedReferenceTests.Read(reference.GetProperty("data"));
        var fit = Glm.Fit(spec).GetFitOrThrow();
        var reduced = Glm.Fit(spec.Without(spec.Design.Schema.Terms[^1])).GetFitOrThrow();
        var level = s_reference.GetProperty("level").GetDouble();
        var results = reference.GetProperty("results").EnumerateArray().ToArray();
        Assert.Equal(spec.Variance.HasUnitDeviance ? 3 : 2, results.Length);
        foreach (var expected in results)
        {
            var scaled = fit.WithDispersion(expected.GetProperty("method").GetString() switch
            {
                "Pearson" => Dispersion.Pearson,
                "deviance" => Dispersion.Deviance,
                _ => Dispersion.Fixed(s_reference.GetProperty("fixed").GetDouble()),
            });
            var df = expected.GetProperty("degreesOfFreedom");
            int? degrees = df.ValueKind == JsonValueKind.Null ? null : df.GetInt32();
            Assert.Equal(degrees, scaled.DegreesOfFreedom);
            Near(expected.GetProperty("dispersion").GetDouble(), scaled.Dispersion);
            Near(expected.GetProperty("scaledPearson").GetDouble(), scaled.ScaledPearson);
            var unit = reference.GetProperty("unitCovariance");
            for (var i = 0; i < fit.Rank; i++)
            {
                for (var j = 0; j < fit.Rank; j++)
                {
                    Near(unit[i][j].GetDouble(), scaled.UnitCovariance[i, j]);
                    Near(unit[i][j].GetDouble() * scaled.Dispersion, scaled.Covariance[i, j]);
                }

                var test = scaled.GetCoefficientTest(i);
                Near(ReferenceFile.Doubles(expected.GetProperty("tests")[i]),
                    [test.Estimate, test.StandardError, test.Statistic, test.PValue]);
                Assert.Equal(degrees, test.DegreesOfFreedom);
            }

            var intervals = scaled.GetConfidenceIntervals(spec.Design, spec.Offset, level);
            for (var i = 0; i < intervals.Length; i++)
            {
                var limits = expected.GetProperty("intervals")[i];
                Near(limits[0].GetDouble(), intervals[i].Lower);
                if (limits[1].ValueKind == JsonValueKind.Null)
                {
                    Assert.Equal(double.PositiveInfinity, intervals[i].Upper);
                }
                else
                {
                    Near(limits[1].GetDouble(), intervals[i].Upper);
                }

                Near(fit.FittedValues[i], intervals[i].Mean);
            }

            var slopes = Modeling.Contrast.Stack([.. spec.Design.Schema.Columns.Skip(1).Select(Modeling.Contrast.ForColumn)]);
            var wald = scaled.WaldTest(slopes.EqualTo());
            Near(ReferenceFile.Doubles(expected.GetProperty("wald")), [wald.Statistic, wald.PValue]);
            Assert.Equal((fit.Rank - 1, degrees), (wald.NumeratorDegreesOfFreedom, wald.DenominatorDegreesOfFreedom));
            if (!expected.TryGetProperty("comparison", out var comparison))
            {
                Assert.True(double.IsNaN(scaled.ScaledDeviance));
                Assert.Throws<InvalidOperationException>(() => scaled.Compare(reduced));
                continue;
            }

            Near(expected.GetProperty("scaledDeviance").GetDouble(), scaled.ScaledDeviance);
            var nested = scaled.Compare(reduced);
            Near(ReferenceFile.Doubles(comparison), [nested.DevianceDifference, nested.Statistic, nested.PValue]);
            Assert.Equal((1, degrees, scaled.Dispersion),
                (nested.NumeratorDegreesOfFreedom, nested.DenominatorDegreesOfFreedom, nested.Dispersion));
        }
    }
}
