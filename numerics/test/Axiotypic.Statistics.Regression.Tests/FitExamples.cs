// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Fits that reach each part of the saved format, and everything that a fit can answer without its rows.</summary>
internal static class FitExamples
{
    private static readonly double[] s_x = [0.1, 0.2, 0.7, 1.3, 1.9, 2.2, 2.9, 3.1, 3.3];
    private static readonly double[] s_y = [2.1, 2.8, 3.0, 2.3, 3.1, 3.9, 2.4, 3.6, 4.1];
    private static readonly string[] s_groups = ["A", "b", "A", "C", "B", "a", "c", "B", "C"];

    public static Dictionary<string, Func<RegressionFit>> All { get; } = new()
    {
        ["gaussian"] = () => Fit(Coded(), Response.Gaussian(s_y), Link.Identity, Offset.Fixed([1d, 1, 1, 2, 2, 2, 3, 3, 3])),
        ["no intercept"] = () => Fit(new DesignMatrixBuilder().Continuous("x", s_x, Center.Mean, Scale.SampleStandardDeviation)
            .Continuous("z", [3f, 1, 4, 1, 5, 9, 2, 6, 5]).Build(), Response.Gaussian(s_y), Link.Identity),
        ["large origins"] = () => Fit(new DesignMatrixBuilder().Intercept()
            .Continuous("x", [2001d, 2002, 2003, 2004, 2005, 2006, 2007, 2008, 2009])
            .Continuous("z", [4004001f, 4008004, 4012009, 4016016, 4020025, 4024036, 4028049, 4032064, 4036081]).Build(),
            Response.Gaussian([1e6 + 2.1, 1e6 + 2.8, 1e6 + 3, 1e6 + 2.3, 1e6 + 3.1, 1e6 + 3.9, 1e6 + 2.4, 1e6 + 3.6, 1e6 + 4.1]), Link.Identity),
        ["split response"] = () => Fit(Line(s_x), Response.Gaussian([1e200, -1e200, 1e-200, 2e-200, 3e200, -2e200, 5e-200, 1e200, 0]), Link.Identity),
        ["covariance out of range"] = () => Fit(Line([.. s_x.Select(x => x * 1e-200)]), Response.Gaussian(s_y), Link.Identity),
        ["slope below the normal range"] = () => Fit(Line([.. s_x.Select(x => x * 1e300)]),
            Response.Gaussian([.. s_y.Select(y => y * 1e-20)]), Link.Identity),
        ["smallest residual norm"] = () => Fit(new DesignMatrixBuilder().Continuous("x", [1, double.Epsilon]).Build(),
            Response.Gaussian([double.Epsilon, 0]), Link.Identity),
        ["largest residual norm"] = () => Fit(new DesignMatrixBuilder().Continuous("x", [1, double.Epsilon]).Build(),
            Response.Gaussian([0, double.MaxValue]), Link.Identity),
        ["intercept"] = () => Fit(new DesignMatrixBuilder(9).Intercept().Build(), Response.Gaussian(s_y), Link.Identity,
            Offset.Fixed(s_x)),
        ["saturated"] = () => Fit(Line([0.1, 0.7]), Response.Gaussian([2.1, 2.8]), Link.Identity),
        ["perfect"] = () => Fit(Line([0, 1, 2, 3]), Response.Gaussian([1d, 3, 5, 7]), Link.Identity),
        ["constant response"] = () => Fit(Line([0, 1, 2, 3]), Response.Gaussian([5d, 5, 5, 5]), Link.Identity),
        ["binomial"] = () => Fit(Coded(), Response.Binomial([2, 3, 4, 3, 5, 7, 4, 6, 8], 10), Link.Logit),
        ["binomial offset"] = () => Fit(new DesignMatrixBuilder(9).Intercept().Build(),
            Response.Binomial([2, 3, 4, 3, 5, 7, 4, 6, 8], 10), Link.Logit, Offset.Fixed(s_x)),
        ["poisson"] = () => Fit(Coded(), Response.Poisson([0, 2, 4, 3, 1, 5, 7, 10, 6]), Link.Log,
            Offset.LogExposure([1d, 2, 1, 1, 1, 2, 2, 1, 3])),
        ["saturated poisson"] = () => Fit(Line([0.1, 0.7]), Response.Poisson([2, 9]), Link.Log),
    };

    public static DesignMatrix NewRows(RegressionFit fit) => fit.Schema.Inputs.Count == 0
        ? fit.Schema.Transform(3)
        : fit.Schema.Transform(new ReadOnlyDataFrame(
        [
            ReadOnlySeries.Create([1 / 3d, double.NaN, 2010], name: "x"),
            ReadOnlySeries.Create(["c", "B", "a"], name: "k"),
            ReadOnlySeries.Create([0.1f, 4, 7], name: "z"),
        ]));

    /// <summary>Gets the bits of every number, or the type and message of an error, in a fixed order.</summary>
    public static List<string> Results(RegressionFit fit)
    {
        var results = new List<string>();
        var rows = NewRows(fit);
        Try(() => [fit.ObservationCount, fit.Iterations, fit.Rank, fit.DegreesOfFreedom]);
        Try(() => [fit.Deviance, fit.LogLikelihood]);
        Try(() => fit.Coefficients.AsReadOnlySpan().ToArray());
        Try(() => [.. Values(fit.Covariance)]);
        foreach (var offset in new[] { null, Offset.Fixed([0.5, 1, double.NaN]), Offset.LogExposure([1d, 2, 3]) })
        {
            Try(() => fit.PredictMean(rows, offset));
            foreach (var level in new[] { 0.95, 0.5 })
            {
                Try(() => Bounds(fit is GaussianFit gaussian ? gaussian.GetConfidenceIntervals(rows, offset, level)
                    : ((CountFit)fit).GetConfidenceIntervals(rows, offset, level)));
                Try(() => fit is GaussianFit gaussian ? Bounds(gaussian.GetPredictionIntervals(rows, offset, level)) : []);
            }
        }

        Contrast[] columns = [.. fit.Schema.Columns.Select(Contrast.ForColumn)];
        Contrast[] contrasts = [.. columns, .. fit.Schema.Terms.Select(Contrast.ForTerm), Contrast.Stack(columns),
            Contrast.Difference(NewRows(fit), 0, 2)];
        foreach (var contrast in contrasts)
        {
            double[] targets = [.. Enumerable.Repeat(0.25, contrast.RowCount)];
            Try(() =>
            {
                var estimate = fit.Estimate(contrast);
                return [.. estimate.Values, .. Values(estimate.Covariance), .. Enumerable.Range(0, contrast.RowCount).SelectMany(i => Marginal(estimate[i]))];
            });
            Try(() => Wald(fit.WaldTest(contrast.EqualTo())));
            Try(() => Wald(fit.WaldTest(contrast.EqualTo(targets))));
            Try(() => fit is GaussianFit gaussian ? Student(gaussian.TTest(contrast.EqualTo(targets))) : []);
        }

        for (var i = 0; i <= columns.Length; i++)
        {
            Try(() => fit is GaussianFit gaussian ? Student(gaussian.GetCoefficientTest(i)) : Marginal(((CountFit)fit).GetCoefficientTest(i)));
        }

        if (fit is GaussianFit linear)
        {
            Try(() => [linear.HasResidualVariance ? 1 : 0, linear.ResidualVariance, linear.ResidualStandardDeviation, linear.ResidualSumOfSquares, linear.RSquared]);
            Try(() => linear.OverallTest is { } test
                ? [test.Statistic, test.PValue, test.NumeratorDegreesOfFreedom, test.DenominatorDegreesOfFreedom] : []);
        }

        return results;

        void Try(Func<double[]> read)
        {
            try
            {
                results.Add(string.Join(' ', read().Select(value => BitConverter.DoubleToInt64Bits(value).ToString("x16", null))));
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or ArithmeticException)
            {
                results.Add($"{ex.GetType().Name}: {ex.Message}");
            }
        }

        static IEnumerable<double> Values(System.Numerics.Tensors.ReadOnlyTensorSpan<double> matrix)
        {
            var values = new double[(int)matrix.FlattenedLength];
            matrix.FlattenTo(values);
            return values;
        }

        static double[] Bounds(FittedInterval[] intervals) => [.. intervals.SelectMany(x => new[] { x.Mean, x.Lower, x.Upper })];

        static double[] Wald(WaldTestResult test) =>
            [test.Statistic, test.PValue, test.NumeratorDegreesOfFreedom, test.DenominatorDegreesOfFreedom ?? -1];

        static double[] Marginal(MarginalEstimate estimate)
        {
            var (lower, upper) = estimate.GetConfidenceInterval();
            return [estimate.Estimate, estimate.StandardError, estimate.Statistic, estimate.DegreesOfFreedom ?? -1, estimate.PValue, lower, upper];
        }

        static double[] Student(TTestResult test) => [test.Estimate, test.StandardError, test.Statistic, test.DegreesOfFreedom, test.PValue];
    }

    private static RegressionFit Fit(DesignMatrix design, Response response, Link link, Offset? offset = null) =>
        GeneralizedLinearModel.Fit(new RegressionSpec(design, response, link, offset)).GetFitOrThrow();

    private static DesignMatrix Line(double[] x) => new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();

    // The keys ignore case, and the mean and deviation of x have no short decimal form.
    private static DesignMatrix Coded() => new DesignMatrixBuilder().Intercept()
        .Categorical(Series.Create(s_groups, name: "k", categories: CategorySet.Create(new HashSet<string>(["A", "B", "C"], StringComparer.OrdinalIgnoreCase))),
            Coding.Treatment("B"), ["A", "B", "C"])
        .Continuous("x", s_x, Center.Mean, Scale.SampleStandardDeviation).Build();
}
