// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

// Priors for two probabilities give the prior for an intercept and a slope. The numbers are chosen so that arithmetic by
// hand gives every expected value.

// Every exact value is a fraction or the logarithm of one, so this absolute tolerance allows for rounding only.
const double Tolerance = 1e-12;

// The distribution function of Beta(2, 1) is x squared. So a quarter of it lies below 1/2, and 9/16 below 3/4.
var elicited = BetaElicitation.FromQuantiles((0.25, 0.5), (0.5625, 0.75));
Near("first shape", 2, elicited.Distribution.Alpha);
Near("second shape", 1, elicited.Distribution.Beta);

// Group 0 has the elicited prior and group 1 has Beta(3, 3).
var design = new DesignMatrixBuilder().Intercept().Continuous<double>("group", [0, 1]).Build();
var chances = ProfileProbabilityPrior.Create(design, elicited.Distribution, new BetaDistribution(3, 3));
var prior = InducedPrior.Logit(chances);

// When both coefficients are 0, both probabilities are 1/2. The log odds then have the densities (1/2)^3 / B(2, 1) = 1/4
// and (1/2)^6 / B(3, 3) = 30/64. The determinant of the profiles is 1.
Near("log density of the prior", Math.Log(15d / 128), prior.LogDensity([0, 0]));

// The other two links use the same chances. At 1/2 the two beta densities are 1 and 15/8. A normal curve rises by
// 1 / sqrt(2 pi) per unit at its center. The other curve is at 1/2 for the predictor ln(ln 2), and rises by ln(2) / 2 there.
Near("log density of the probit prior", Math.Log(15 / (16 * Math.PI)), InducedPrior.Probit(chances).LogDensity([0, 0]));
Near("log density of the complementary log-log prior", Math.Log(15 * Math.Pow(Math.Log(2), 2) / 32),
    InducedPrior.Cloglog(chances).LogDensity([Math.Log(Math.Log(2)), 0]));

// The log odds of 1/2 and 3/4 are 0 and ln 3.
var coefficients = prior.Solve([0.5, 0.75]);
Near("intercept", 0, coefficients[0]);
Near("slope", Math.Log(3), coefficients[1]);

// Three successes in four trials have the probability 4/16 at 1/2, and two in two have 1/4.
var model = new Model();
var beta = model.Coefficients("beta", prior);
model.Observe("y", new RegressionSpec(design, Response.Binomial([3, 2], [4, 2]), Link.Logit), beta);
var gradient = new double[2];
Near("log density of the posterior", Math.Log(15d / 2048), model.Compile().Evaluate([0, 0], gradient));

// Each prior acts like its shapes in successes and failures. Group 0 has 2 + 3 successes in 3 + 4 trials, which is 3/2
// above half. Group 1 has 3 + 2 in 6 + 2, which is 1 above half. The intercept is in both groups.
Near("derivative for the intercept", 5d / 2, gradient[0]);
Near("derivative for the slope", 1, gradient[1]);

// One success and one failure at the same predictor. At x = 4 the success probability rounds to one.
var binary = new Model();
var x = binary.FreeParameter("x");
binary.AddLogDensity(Functions.LogInverseCloglog(x));
binary.Observe("miss", new Binomial(1 - Functions.InverseCloglog(x)), Response.Binomial([1], 1));
var derivative = new double[1];
var value = binary.Compile().Evaluate([4], derivative);
Near("complementary log-log density", -Math.Exp(4), value);
Near("complementary log-log derivative", -Math.Exp(4), derivative[0]);

ReadOnlyDataFrame repeated = [ReadOnlySeries.Create([1d, 1], name: "group")];
try
{
    ProfileProbabilityPrior.Create(design.Schema.Transform(repeated), new(2, 1), new(3, 3));
}
catch (ArgumentException error) when (error.ParamName == "anchors")
{
    Console.WriteLine("A repeated profile was refused.");
    return;
}

throw new InvalidOperationException("A repeated profile was accepted.");

// The comparison is false for NaN, so NaN fails too.
static void Near(string name, double expected, double actual)
{
    if (!(Math.Abs(actual - expected) <= Tolerance))
    {
        throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
            $"Expected the {name} to be {expected:R}, found {actual:R}."));
    }

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: {actual:F6}"));
}
