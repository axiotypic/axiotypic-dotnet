// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

// The package checks also publish this program for the browser, where it must print the same lines. The last bits of a
// result can differ there, so a result is checked to a tolerance and printed with six decimals.
// The expected values lie between 0 and 6 and are exactly representable.
const double Tolerance = 1e-12;

// The shared Gaussian test in docs/statistical-modelling-plan.md.
var x = Series.Create([-1d, 0, 1], name: "x");
var y = Series.Create([1d, 4, 4], name: "y");
DataFrame observations = [x, y];
ReadOnlyDataFrame future = [ReadOnlySeries.Create([2d], name: "x")];

var design = new DesignMatrixBuilder().Intercept().Continuous(x).Build();
Check("builder", new RegressionSpec(design, Response.Gaussian(y), Link.Identity));
Check("series formula", Gaussian(y).On(Intercept + x, Link.Identity));
Check("frame formula", Formula.Gaussian("y")
    .On(Formula.Intercept + Formula.Continuous<double>("x"), Link.Identity).Bind(observations));

// The estimates are 3 and 1.5, and six digits hide the last bits of the other numbers.
var printed = GeneralizedLinearModel.FitGaussian(new RegressionSpec(design, Response.Gaussian(y), Link.Identity)).GetFitOrThrow().ToString();
if (!printed.Contains("3 rows, 1 residual degree of freedom.", StringComparison.Ordinal))
{
    throw new InvalidOperationException($"printed fit: the notes have no number of rows in:\n{printed}");
}

Console.WriteLine(printed);

// The compiler warns if this switch misses a case or a type of fit, and this project treats warnings as errors.
var aliased = new DesignMatrixBuilder().Intercept().Continuous(x).Continuous("copy", [-1d, 0, 1]).Build();
var failure = GeneralizedLinearModel.Fit(new RegressionSpec(aliased, Response.Gaussian(y), Link.Identity)) switch
{
    GaussianFit or BinomialFit or PoissonFit => "fit",
    MissingData => "missing data",
    RankDeficient => "rank deficient",
    Separated => "separated",
    NotConverged => "not converged",
    null => "empty",
};
if (failure != "rank deficient")
{
    throw new InvalidOperationException($"aliased design: expected a rank-deficient result, found {failure}.");
}

Console.WriteLine($"aliased design: {failure}");

// The row at zero stands for two observations. The mean of the predictor stays zero, and the mean response is 13/4.
var weights = ObservationWeights.Frequency([1, 2, 1]);
var weighted = Glm.Fit(GlmSpec.Create(design, Response.Gaussian(y), MeanLink.Identity, VarianceLaw.Constant,
    weights: weights)).GetFitOrThrow();
Near("weighted fit", "intercept", 3.25, weighted.Coefficients[0]);
Near("weighted fit", "slope", 1.5, weighted.Coefficients[1]);
Near("weighted fit", "slope variance", 0.5625, weighted.Covariance[1, 1]);

// The compiler warns if this switch misses a case.
var refused = Glm.Fit(GlmSpec.From(new RegressionSpec(aliased, Response.Gaussian(y), Link.Identity), weights)) switch
{
    ExtendedGlmResult.Fitted => "fit",
    ExtendedGlmResult.Failure reason => reason.Error.ToString(),
};
if (refused != nameof(ExtendedGlmError.RankDeficient))
{
    throw new InvalidOperationException($"weighted aliased design: expected a rank-deficient result, found {refused}.");
}

Console.WriteLine($"weighted aliased design: {refused}");

// The mean of 1, 2, 4 and 5 is 3, and the squared relative residuals add up to 10/9 over three degrees of freedom.
var times = Glm.Fit(GlmSpec.Gamma(new DesignMatrixBuilder(4).Intercept().Build(), Response.Gaussian([1d, 2, 4, 5]),
    MeanLink.Log)).GetFitOrThrow();
var scaled = times.WithDispersion(Dispersion.Pearson);
Near("gamma fit", "mean", 3, Math.Exp(times.Coefficients[0]));
Near("gamma fit", "dispersion", 10d / 27, scaled.Dispersion);
Near("gamma fit", "variance", 10d / 108, scaled.Covariance[0, 0]);

// Only the intercept is uncertain here, so the limits are the solution of 2 with two standard errors of 0.1 on each side.
var known = InverseResponse.Fieller(new LinearEstimatePair(-2, 1, 0.01, 0, 0), 0, 2, DoseTransform.Identity);
Near("dose", "lower limit", 1.8, known.Ranges[0].Lower);
Near("dose", "upper limit", 2.2, known.Ranges[0].Upper);

// A slope of zero excludes no dose near the target, and has no estimate.
var flat = new LinearEstimatePair(1, 0, 1, 0, 1);
var kinds = (InverseResponse.Fieller(flat, 0, 2, DoseTransform.Log).Kind,
    InverseResponse.Delta(flat, 0, 2, DoseTransform.Log, DoseScale.Transformed).Kind);
if (kinds != (ConfidenceSetKind.All, ConfidenceSetKind.Unidentified))
{
    throw new InvalidOperationException($"flat line: expected every dose and no estimate, found {kinds}.");
}

Console.WriteLine($"flat line: {kinds}");

// A program for the browser has one thread, so there the calling thread must run every replicate.
var one = Resample(1);
if (one != Resample(-1) || !(one.StandardError > 0))
{
    throw new InvalidOperationException("seeded bootstrap: the number of workers changed the result.");
}

Console.WriteLine("seeded bootstrap: the same for any number of workers");

BootstrapResult Resample(int workers) => Bootstrap.ConfidenceInterval(
    x, values => Stats.Mean(values), iterations: 199, seed: 811, maxDegreeOfParallelism: workers);

void Check(string label, RegressionSpec spec)
{
    var schema = spec.Design.Schema;
    var rows = schema.Transform(future);
    Near(label, "prediction at 2 for the coefficients 1 and 2", 5,
        spec.PredictMean(rows, schema.BindCoefficients([1, 2]))[0]);

    var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
    if (fit.Coefficients.Length != 2 || fit.DegreesOfFreedom != 1)
    {
        throw new InvalidOperationException($"{label}: found {fit.Coefficients.Length} " +
            $"coefficients and {fit.DegreesOfFreedom} residual degrees of freedom.");
    }

    Near(label, "intercept", 3, fit.Coefficients[0]);
    Near(label, "slope", 1.5, fit.Coefficients[1]);
    Near(label, "residual sum of squares", 1.5, fit.ResidualSumOfSquares);
    Near(label, "intercept variance", 0.5, fit.Covariance[0, 0]);
    Near(label, "slope variance", 0.75, fit.Covariance[1, 1]);
    Near(label, "covariance of intercept and slope", 0, fit.Covariance[0, 1]);
    Near(label, "covariance of slope and intercept", 0, fit.Covariance[1, 0]);
    Near(label, "fitted mean at 2", 6, fit.PredictMean(rows)[0]);
}

static void Near(string label, string name, double expected, double actual)
{
    // The comparison is false for NaN, so NaN fails too.
    if (!(Math.Abs(actual - expected) <= Tolerance))
    {
        throw new InvalidOperationException($"{label}: expected the {name} to be {expected:R}, found {actual:R}.");
    }

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{label}, {name}: {actual:F6}"));
}
