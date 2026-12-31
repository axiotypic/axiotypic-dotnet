// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

/// <summary>Compares doses and their confidence sets with the 50-digit results in inverse_response.json.</summary>
public sealed class InverseReferenceTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("inverse_response.json");
    private static readonly JsonElement s_cases = s_reference.GetProperty("cases");

    public static TheoryData<string> Names => ReferenceFile.Names(s_cases);

    [Theory]
    [MemberData(nameof(Names))]
    public void EveryConfidenceSetAgreesWithAScanOfTheTest(string name)
    {
        var reference = ReferenceFile.Find(s_cases, name);
        var link = reference.GetProperty("link").GetString() switch
        {
            "logit" => MeanLink.Logit,
            "probit" => MeanLink.Probit,
            _ => MeanLink.Cloglog,
        };
        var doses = ReferenceFile.Doubles(s_reference.GetProperty("doses"));
        int[] response = [.. reference.GetProperty("response").EnumerateArray().Select(count => count.GetInt32())];
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", Array.ConvertAll(doses, Math.Log)).Build();
        var spec = GlmSpec.Create(design, Response.Binomial(response, 10), link, VarianceLaw.Binomial);
        var inference = Glm.Fit(spec).GetFitOrThrow().WithDispersion(Dispersion.Fixed(1));
        var line = LinearEstimatePair.From(inference);
        Near(ReferenceFile.Doubles(reference.GetProperty("line")),
            [line.Intercept, line.Slope, line.InterceptVariance, line.Covariance, line.SlopeVariance]);

        // The probability is a decimal number, so the target of 0.1 is not exactly that of the double.
        var target = link.GetPredictor(double.Parse(reference.GetProperty("probability").GetString()!, null));
        Near(reference.GetProperty("target").GetDouble(), target);
        var critical = line.GetCriticalValue(double.Parse(reference.GetProperty("level").GetString()!, null));
        Near(reference.GetProperty("critical").GetDouble(), critical);
        var estimate = InverseResponse.Estimate(line, target, DoseTransform.Log);
        Near(ReferenceFile.Doubles(reference.GetProperty("estimate")),
            [estimate.TransformedDose, estimate.TransformedStandardError, estimate.Dose, estimate.StandardError]);
        Assert.Equal(estimate.Dose < doses[0] || estimate.Dose > doses[^1], estimate.IsExtrapolated);
        foreach (var (scale, expected) in new[] { (DoseScale.Transformed, "transformed"), (DoseScale.Original, "original") })
        {
            var delta = InverseResponse.Delta(line, target, critical, DoseTransform.Log, scale);
            var limits = Assert.Single(delta.Ranges);
            Near(ReferenceFile.Doubles(reference.GetProperty(expected)), [limits.Lower, limits.Upper]);
            Assert.Equal(limits.Lower == 0 ? ConfidenceSetKind.HalfLine : ConfidenceSetKind.Interval, delta.Kind);
        }

        var set = InverseResponse.Fieller(line, target, critical, DoseTransform.Log);
        var ranges = reference.GetProperty("fieller").EnumerateArray().ToArray();
        Assert.Equal(ranges.Length, set.Ranges.Count);
        for (var i = 0; i < ranges.Length; i++)
        {
            Check(ranges[i][0], double.NegativeInfinity, set.TransformedRanges[i].Lower, set.Ranges[i].Lower);
            Check(ranges[i][1], double.PositiveInfinity, set.TransformedRanges[i].Upper, set.Ranges[i].Upper);
        }

        static void Check(JsonElement expected, double none, double transformed, double dose)
        {
            if (expected.ValueKind == JsonValueKind.Null)
            {
                Assert.Equal((none, Math.Exp(none)), (transformed, dose));
            }
            else
            {
                Near(expected.GetDouble(), transformed);
                Near(Math.Exp(expected.GetDouble()), dose);
            }
        }
    }
}
