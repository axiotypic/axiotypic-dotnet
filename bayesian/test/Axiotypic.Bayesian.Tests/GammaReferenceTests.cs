// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using static Axiotypic.Bayesian.DistributionReferenceTests;

namespace Axiotypic.Bayesian;

/// <summary>
/// Compares the gamma and exponential densities and derivatives with high-precision values.
/// <c>ReferenceValues/README.md</c> derives the tolerances, which come from the inputs and not from our results.
/// </summary>
public sealed class GammaReferenceTests
{
    private static readonly JsonElement s_data = ReferenceFile.Load("gamma_exponential.json");

    public static TheoryData<string> Gamma => ReferenceFile.Names(s_data.GetProperty("gamma"));
    public static TheoryData<string> GammaData => ReferenceFile.Names(s_data.GetProperty("gammaData"));
    public static TheoryData<string> Exponential => ReferenceFile.Names(s_data.GetProperty("exponential"));
    public static TheoryData<string> ExponentialData => ReferenceFile.Names(s_data.GetProperty("exponentialData"));

    [Fact]
    public void TheFileHasEveryCase()
    {
        Assert.Equal(25, Gamma.Count);
        Assert.Equal(10, GammaData.Count);
        Assert.Equal(7, Exponential.Count);
        Assert.Equal(7, ExponentialData.Count);
    }

    [Theory]
    [MemberData(nameof(Gamma))]
    public void TheGammaPriorMatches(string name) =>
        CheckPrior(Find("gamma", name), model => new Gamma(model.Parameter("shape"), model.Parameter("rate")));

    [Theory]
    [MemberData(nameof(GammaData))]
    public void GammaDataMatch(string name)
    {
        var test = Find("gammaData", name);
        CheckJacobian(test, CheckData(test, model => new Gamma(model.Parameter("shape"), model.Parameter("rate"))));
    }

    [Theory]
    [MemberData(nameof(Exponential))]
    public void TheExponentialPriorMatches(string name) =>
        CheckPrior(Find("exponential", name), model => new Exponential(model.Parameter("rate")));

    [Theory]
    [MemberData(nameof(ExponentialData))]
    public void ExponentialDataMatch(string name) =>
        CheckData(Find("exponentialData", name), model => new Exponential(model.Parameter("rate")));

    private static void CheckPrior(JsonElement test, Func<Model, RealDistribution> create)
    {
        var model = new Model();
        model.Parameter("x", create(model));
        var value = Check(test, model, ReferenceFile.Doubles(test.GetProperty("inputs")));
        if (value > -1e6)
        {
            // The rounding of a larger value hides the change of variables.
            CheckJacobian(test, value);
        }
    }

    private static JsonElement Find(string group, string name) => ReferenceFile.Find(s_data.GetProperty(group), name);
}
