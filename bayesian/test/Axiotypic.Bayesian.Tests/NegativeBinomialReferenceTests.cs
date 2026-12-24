// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using static Axiotypic.Bayesian.DistributionReferenceTests;

namespace Axiotypic.Bayesian;

/// <summary>
/// Compares the negative binomial log probabilities and derivatives with high-precision values.
/// <c>ReferenceValues/README.md</c> derives the tolerances, which come from the inputs and not from our results.
/// </summary>
public sealed class NegativeBinomialReferenceTests
{
    private static readonly JsonElement s_data = ReferenceFile.Load("negative_binomial.json");

    public static TheoryData<string> Means => ReferenceFile.Names(s_data.GetProperty("mean"));
    public static TheoryData<string> LogMeans => ReferenceFile.Names(s_data.GetProperty("logMean"));

    [Fact]
    public void TheFileHasEveryCase()
    {
        Assert.Equal(33, Means.Count);
        Assert.Equal(11, LogMeans.Count);
    }

    [Theory]
    [MemberData(nameof(Means))]
    public void TheProbabilityMatches(string name) => CheckCounts("mean", name, x => x);

    [Theory]
    [MemberData(nameof(LogMeans))]
    public void TheProbabilityMatchesFromTheLogarithmOfTheMean(string name)
    {
        CheckCounts("logMean", name, Functions.Exp);
        // A lookup of the rows keeps the logarithm too.
        CheckCounts("logMean", name, x => Functions.Gather(Functions.Exp(x), [0]));
    }

    private static void CheckCounts(string group, string name, Func<Expr, Expr> mean)
    {
        var test = ReferenceFile.Find(s_data.GetProperty(group), name);
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var model = new Model();
        var likelihood = new NegativeBinomial(mean(model.Parameter("x")), model.Parameter("overdispersion"));
        model.Observe("y", likelihood, Response.Poisson([(int)inputs[0]]));
        Check(test, model, inputs[1..]);
    }
}
