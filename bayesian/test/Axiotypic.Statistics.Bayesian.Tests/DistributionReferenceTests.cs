// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Compares densities and derivatives with high-precision values. <c>ReferenceValues/README.md</c> derives the
/// tolerances, which come from the inputs and not from our results.
/// </summary>
public sealed class DistributionReferenceTests
{
    private static readonly JsonElement s_data = ReferenceFile.Load("distributions.json");

    public static TheoryData<string> LogGamma => ReferenceFile.Names(s_data.GetProperty("logGamma"));
    public static TheoryData<string> Beta => ReferenceFile.Names(s_data.GetProperty("beta"));
    public static TheoryData<string> BetaBinomial => ReferenceFile.Names(s_data.GetProperty("betaBinomial"));
    public static TheoryData<string> DirichletMultinomial => ReferenceFile.Names(s_data.GetProperty("dirichletMultinomial"));
    public static TheoryData<string> BinomialProbability => ReferenceFile.Names(s_data.GetProperty("binomialProbability"));
    public static TheoryData<string> BinomialLogit => ReferenceFile.Names(s_data.GetProperty("binomialLogit"));
    public static TheoryData<string> PoissonRate => ReferenceFile.Names(s_data.GetProperty("poissonRate"));
    public static TheoryData<string> PoissonLog => ReferenceFile.Names(s_data.GetProperty("poissonLog"));
    public static TheoryData<string> PoissonRanges => ReferenceFile.Names(s_data.GetProperty("poissonRanges"));
    public static TheoryData<string> NegativeBinomialRanges =>
        ReferenceFile.Names(s_data.GetProperty("negativeBinomialRanges"));
    public static TheoryData<string> LogNormal => ReferenceFile.Names(s_data.GetProperty("logNormal"));

    public static TheoryData<string> HalfNormalData => ReferenceFile.Names(s_data.GetProperty("halfNormalData"));
    public static TheoryData<string> LogNormalData => ReferenceFile.Names(s_data.GetProperty("logNormalData"));
    public static TheoryData<string> BetaData => ReferenceFile.Names(s_data.GetProperty("betaData"));
    public static TheoryData<string> InverseGammaPrior => ReferenceFile.Names(s_data.GetProperty("inverseGammaPrior"));
    public static TheoryData<string, string> GammaStudentAndCountCases
    {
        get
        {
            var cases = new TheoryData<string, string>();
            foreach (var group in new[]
                { "gammaPrior", "gammaData", "gammaScalePrior", "gammaScaleData", "studentPrior", "studentData",
                    "halfStudentPrior", "halfStudentData", "inverseGammaPrior", "inverseGammaData", "negativeBinomial", "negativeBinomialLog" })
            {
                foreach (var test in s_data.GetProperty(group).EnumerateArray())
                {
                    cases.Add(group, test.GetProperty("name").GetString()!);
                }
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(GammaStudentAndCountCases))]
    public void GammaStudentAndCountDensitiesAndTheirDerivativesMatch(string group, string name)
    {
        var test = Find(group, name);
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var model = new Model();
        if (group is "negativeBinomial" or "negativeBinomialLog")
        {
            var x = model.FreeParameter("x");
            var mean = group == "negativeBinomialLog" ? Functions.Exp(x) : x;
            model.Observe("events", new NegativeBinomial(mean, model.FreeParameter("precision")),
                Response.Poisson([(int)inputs[0]]));
            Check(test, model, inputs[1..]);
            return;
        }

        RealDistribution distribution = group switch
        {
            "gammaPrior" or "gammaData" => new Gamma(model.FreeParameter("shape"), model.FreeParameter("rate")),
            "gammaScalePrior" or "gammaScaleData" =>
                Gamma.FromShapeAndScale(model.FreeParameter("shape"), model.FreeParameter("scale")),
            "inverseGammaPrior" or "inverseGammaData" =>
                new InverseGamma(model.FreeParameter("shape"), model.FreeParameter("scale")),
            "studentPrior" or "studentData" => new StudentT(model.FreeParameter("degrees"),
                model.FreeParameter("location"), model.FreeParameter("scale")),
            _ => new HalfStudentT(model.FreeParameter("degrees"), model.FreeParameter("scale")),
        };
        if (group is "gammaPrior" or "gammaScalePrior" or "inverseGammaPrior" or "studentPrior" or "halfStudentPrior")
        {
            model.Parameter("x", distribution);
            Check(test, model, inputs);
        }
        else
        {
            model.Observe("x", distribution, [inputs[^1]]);
            Check(test, model, inputs[..^1]);
        }
    }

    // The density of the value itself, without the change of variables that the sampler needs. The points include values
    // down to 1e-304, where almost all of the density is exp(-scale / x).
    [Theory]
    [MemberData(nameof(InverseGammaPrior))]
    public void TheInverseGammaDensityOnTheDeclaredScaleMatches(string name)
    {
        var test = Find("inverseGammaPrior", name);
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var model = new Model();
        var u = model.FreeParameter("u");
        model.AddLogDensity(new InverseGamma(inputs[0], inputs[1]).PriorTerms(u, Functions.Exp(u)).Density);
        var expected = test.GetProperty("density").GetDouble();
        Near("density", expected, model.Compile().Evaluate([inputs[2]], new double[1]), 1e-12 * Math.Abs(expected));
    }

    [Theory]
    [MemberData(nameof(LogGamma))]
    public void LogGammaAndItsDerivativeMatch(string name)
    {
        var test = Find("logGamma", name);
        var model = new Model();
        model.AddLogDensity(Functions.LogGamma(model.FreeParameter("z")));
        Check(test, model, ReferenceFile.Doubles(test.GetProperty("inputs")));
    }

    [Theory]
    [MemberData(nameof(Beta))]
    public void TheBetaPriorMatches(string name)
    {
        var test = Find("beta", name);
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var model = new Model();
        model.Parameter("x", new Beta(model.FreeParameter("alpha"), model.FreeParameter("beta")));
        CheckJacobian(test, Check(test, model, inputs));

        // Fixed shapes take a path that skips their derivatives.
        var known = new Model();
        known.Parameter("x", new Beta(inputs[0], inputs[1]));
        var gradient = new double[1];
        Assert.Equal(model.Compile().Evaluate(inputs, new double[3]), known.Compile().Evaluate([inputs[2]], gradient));
        Near("logit", ReferenceFile.Doubles(test.GetProperty("gradient"))[2], gradient[0],
            ReferenceFile.Doubles(test.GetProperty("gradientTolerance"))[2]);
    }

    [Theory]
    [MemberData(nameof(BetaBinomial))]
    public void TheBetaBinomialLikelihoodMatches(string name)
    {
        var test = Find("betaBinomial", name);
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var model = new Model();
        var distribution = new BetaBinomial(model.FreeParameter("alpha"), model.FreeParameter("beta"));
        model.Observe("hits", distribution, Response.Binomial([(int)inputs[0]], (int)inputs[1]));
        Check(test, model, inputs[2..]);
    }

    [Theory]
    [MemberData(nameof(DirichletMultinomial))]
    public void TheDirichletMultinomialLikelihoodMatches(string name)
    {
        var test = Find("dirichletMultinomial", name);
        int[] row = [.. test.GetProperty("counts").EnumerateArray().Select(x => x.GetInt32())];
        var model = new Model();
        DistributionInput[] shapes = [.. row.Select((_, j) => DistributionInput.FromExpr(model.FreeParameter($"a{j}")))];
        model.Observe("counts", new DirichletMultinomial(shapes), Response.Multinomial([row]));
        Check(test, model, ReferenceFile.Doubles(test.GetProperty("inputs")));
    }

    [Theory]
    [MemberData(nameof(BinomialProbability))]
    public void TheBinomialLikelihoodOfAProbabilityMatches(string name) =>
        CheckBinomial(Find("binomialProbability", name), p => new Binomial(p));

    [Theory]
    [MemberData(nameof(BinomialLogit))]
    public void TheBinomialLikelihoodOfALogitMatches(string name) =>
        CheckBinomial(Find("binomialLogit", name), logit => new Binomial(Functions.Logistic(logit)));

    private static void CheckBinomial(JsonElement test, Func<Expr, Binomial> create)
    {
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var model = new Model();
        model.Observe("hits", create(model.FreeParameter("x")), Response.Binomial([(int)inputs[0]], (int)inputs[1]));
        Check(test, model, inputs[2..]);
    }

    [Theory]
    [MemberData(nameof(PoissonRate))]
    public void ThePoissonLikelihoodOfARateMatches(string name) =>
        CheckPoisson(Find("poissonRate", name), rate => new Poisson(rate));

    [Theory]
    [MemberData(nameof(PoissonLog))]
    public void ThePoissonLikelihoodOfALogarithmMatches(string name) =>
        CheckPoisson(Find("poissonLog", name), log => new Poisson(Functions.Exp(log)));

    [Theory]
    [MemberData(nameof(PoissonRanges))]
    public void TheProbabilityOfAPoissonRangeAndItsDerivativeMatch(string name)
    {
        var test = Find("poissonRanges", name);
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var model = new Model();
        var x = model.FreeParameter("x");
        var rate = test.GetProperty("isLog").GetBoolean() ? Functions.Exp(x) : x;
        model.Observe("events", new Poisson(rate), [new CountRange((int)inputs[0], (int)inputs[1])]);
        Check(test, model, inputs[2..]);
    }

    [Theory]
    [MemberData(nameof(NegativeBinomialRanges))]
    public void TheProbabilityOfANegativeBinomialRangeAndBothDerivativesMatch(string name)
    {
        var test = Find("negativeBinomialRanges", name);
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var model = new Model();
        var x = model.FreeParameter("x");
        var mean = test.GetProperty("isLog").GetBoolean() ? Functions.Exp(x) : x;
        var law = new NegativeBinomial(mean, model.FreeParameter("precision"));
        model.Observe("events", law, [new CountRange((int)inputs[0], (int)inputs[1])]);
        Check(test, model, inputs[2..]);
    }

    private static void CheckPoisson(JsonElement test, Func<Expr, Poisson> create)
    {
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var model = new Model();
        model.Observe("events", create(model.FreeParameter("x")), Response.Poisson([(int)inputs[0]]));
        Check(test, model, inputs[1..]);
    }

    [Theory]
    [MemberData(nameof(LogNormal))]
    public void TheLogNormalPriorMatches(string name)
    {
        var test = Find("logNormal", name);
        var model = new Model();
        model.Parameter("x", new LogNormal(model.FreeParameter("logMean"), model.FreeParameter("logSd")));
        CheckJacobian(test, Check(test, model, ReferenceFile.Doubles(test.GetProperty("inputs"))));
    }

    [Theory]
    [MemberData(nameof(HalfNormalData))]
    public void HalfNormalDataMatch(string name) =>
        CheckData(Find("halfNormalData", name), model => new HalfNormal(model.FreeParameter("scale")));

    [Theory]
    [MemberData(nameof(LogNormalData))]
    public void LogNormalDataMatch(string name)
    {
        var test = Find("logNormalData", name);
        CheckJacobian(test, CheckData(test,
            model => new LogNormal(model.FreeParameter("logMean"), model.FreeParameter("logSd"))));
    }

    [Theory]
    [MemberData(nameof(BetaData))]
    public void BetaDataMatch(string name)
    {
        var test = Find("betaData", name);
        CheckJacobian(test, CheckData(test, model => new Beta(model.FreeParameter("alpha"), model.FreeParameter("beta"))));
    }

    // Several equal rows of normal data go to a kernel that takes them all at once.
    [Theory]
    [MemberData(nameof(HalfNormalData))]
    public void TheMeanOfManyHalfNormalDataMatches(string name) =>
        CheckManyData(Find("halfNormalData", name), model => new HalfNormal(model.FreeParameter("scale")));

    [Theory]
    [MemberData(nameof(LogNormalData))]
    public void TheMeanOfManyLogNormalDataMatches(string name) => CheckManyData(Find("logNormalData", name),
        model => new LogNormal(model.FreeParameter("logMean"), model.FreeParameter("logSd")));

    // The last input is the observed value.
    private static double CheckData(JsonElement test, Func<Model, RealDistribution> create)
    {
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var model = new Model();
        model.Observe("y", create(model), [inputs[^1]]);
        return Check(test, model, inputs[..^1]);
    }

    private static void CheckManyData(JsonElement test, Func<Model, RealDistribution> create)
    {
        const int Rows = 32;
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var model = new Model();
        double[] data = [.. Enumerable.Repeat(inputs[^1], Rows)];
        var terms = create(model).LogDensities(data);
        Assert.Contains(Operation.NormalData, CompiledModel.Order([terms.Unnamed]).Select(node => node.Operation));
        // Divide before the sum, which can overflow. This power of two divides exactly.
        model.AddLogDensity(Functions.Sum(terms / Rows));
        Check(test, model, inputs[..^1]);
    }

    private static JsonElement Find(string group, string name) => ReferenceFile.Find(s_data.GetProperty(group), name);

    private static double Check(JsonElement test, Model model, double[] point)
    {
        var gradient = new double[point.Length];
        var value = model.Compile().Evaluate(point, gradient);
        Near("value", test.GetProperty("value").GetDouble(), value, test.GetProperty("tolerance").GetDouble());
        var expected = ReferenceFile.Doubles(test.GetProperty("gradient"));
        var tolerance = ReferenceFile.Doubles(test.GetProperty("gradientTolerance"));
        for (var i = 0; i < gradient.Length; i++)
        {
            Near($"derivative {i}", expected[i], gradient[i], tolerance[i]);
        }

        return value;
    }

    // The value would fail its check without the log of the change of variables.
    private static void CheckJacobian(JsonElement test, double value)
    {
        var jacobian = test.GetProperty("jacobian").GetDouble();
        var error = Math.Abs(value - jacobian - test.GetProperty("value").GetDouble());
        Assert.True(jacobian == 0 || error > 1000 * test.GetProperty("tolerance").GetDouble());
    }

    private static void Near(string what, double expected, double actual, double tolerance)
    {
        Assert.True(Math.Abs(actual - expected) <= tolerance,
            $"The {what} is {actual:R}. Expected {expected:R} within {tolerance:R}.");
    }
}
