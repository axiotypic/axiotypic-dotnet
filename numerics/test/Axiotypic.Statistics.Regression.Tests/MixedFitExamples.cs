// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Mixed fits that reach each part of the saved format, and everything that a fit answers without its rows.</summary>
internal static class MixedFitExamples
{
    private const int Rows = 60;

    // Twelve schools with five rows each, crossed with four raters. The school "unused" has no rows.
    private static readonly string[] s_schools = [.. Enumerable.Range(0, Rows).Select(i => (i % 2 == 0 ? "S" : "s") + (i / 5))];
    private static readonly long[] s_raters = [.. Enumerable.Range(0, Rows).Select(i => (long)(i * 7 % 4))];
    private static readonly double[] s_x = [.. Enumerable.Range(0, Rows).Select(i => (i % 5) + (0.1 * Math.Sin(i)))];
    private static readonly double[] s_z = [.. Enumerable.Range(0, Rows).Select(i => Math.Cos(1.3 * i))];
    private static readonly double[] s_eta = [.. Enumerable.Range(0, Rows).Select(i =>
        (0.3 * s_x[i]) + (1.1 * Math.Sin(1.7 * (i / 5))) + (0.4 * s_x[i] * Math.Cos(2.1 * (i / 5))) +
        (0.6 * Math.Sin(2.9 * (i * 7 % 4))) + (0.5 * Math.Sin(12.9898 * i)))];

    public static Dictionary<string, Func<MixedModelFit>> All { get; } = new()
    {
        ["reml"] = () => Fit(Crossed(Gaussian(), Link.Identity, Offset.Fixed(s_z))),
        ["ml"] = () => Fit(Crossed(Gaussian(), Link.Identity), MixedModelMethod.MaximumLikelihood),
        ["dense"] = () => Fit(Slopes(Gaussian(), Link.Identity), factorization: MixedModelFactorization.Dense),
        ["sparse"] = () => Fit(Slopes(Gaussian(), Link.Identity), factorization: MixedModelFactorization.Sparse),
        ["binomial"] = () => Fit(Crossed(Response.Binomial([.. s_eta.Select(v => (int)Math.Round(20 / (1 + Math.Exp(-v))))], 20), Link.Logit)),
        ["poisson"] = () => Fit(Slopes(Response.Poisson([.. s_eta.Select(v => (int)Math.Round(3 * Math.Exp(v)))]), Link.Log,
            Offset.LogExposure([.. s_z.Select(v => 2 + v)]))),
        ["quadrature"] = () => GeneralizedLinearMixedModel.Fit(new RegressionSpec(Line(),
            Response.Binomial([.. s_eta.Select((v, i) => Math.Sin(i * i) < v ? 1 : 0)], 1), Link.Logit)
            .WithVarying(Schools(), new DesignMatrixBuilder(Rows).Intercept().Build()), MixedModelMethod.AdaptiveQuadrature,
            quadratureOrder: 9).GetFitOrThrow(),
        ["small response"] = () => Fit(Slopes(Gaussian(1e-150), Link.Identity)),
        ["large response"] = () => Fit(Slopes(Gaussian(1e150), Link.Identity)),
        ["singular"] = () => Fit(Intercepts([1, 1, 1, 2, 2, 2, 3, 3, 3], [1d, 2, 3, 2, 3, 1, 3, 2, 1])),
        ["unidentified"] = () => Fit(new RegressionSpec(new DesignMatrixBuilder(6).Intercept().Build(),
            Response.Gaussian([1d, 2, 3, 4, 5, 6]), Link.Identity).WithVarying(Groups([1, 2, 3, 4, 5, 6]),
            new DesignMatrixBuilder().Continuous("sign", [-1d, 1, -1, 1, -1, 1]).Build())),
    };

    /// <summary>Gets the balanced design of the README: four schools of three rows, with exact estimates.</summary>
    public static MixedModelFit Balanced() =>
        Fit(Intercepts([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], [0d, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8]));

    /// <summary>Gets the bits of every number, or the type and message of an error, in a fixed order.</summary>
    public static List<string> Results(MixedModelFit fit)
    {
        var results = new List<string>();
        Try(() => [(int)fit.Method, (int)fit.CovarianceMethod, fit.QuadratureOrder, (int)fit.Factorization, fit.ObservationCount, fit.Iterations, fit.Rank, fit.IsSingular ? 1 : 0]);
        Try(() => [fit.ProjectedGradientNorm, fit.Dispersion, fit.LogLikelihood]);
        Try(() => fit.Coefficients.AsReadOnlySpan().ToArray());
        Try(() => Values(fit.Covariance));
        foreach (var effects in fit.Varying)
        {
            Try(() => [.. Values(effects.Covariance), .. Values(effects.Modes), effects.IsSingular ? 1 : 0, (int)effects.Structure,
                effects.Groups.Count, effects.Schema.ColumnCount]);
            Try(() => Values(effects.ModeErrors));
        }

        // Known keys in other rows, a declared key without training rows, a missing predictor and an unknown key.
        string[] schools = ["s11", "unused", "S3", "s0"];
        foreach (var offset in new[] { null, Offset.Fixed([0.5, 1, 2, -1]), Offset.LogExposure([1d, 2, 3, 0.5]) })
        {
            var rows = NewRows(fit.Schema, 4);
            Try(() => fit.PredictPopulationMean(rows, offset));
            Try(() => fit.PredictMean(rows, Map(fit, schools), offset));
        }

        Try(() => fit.PredictMean(NewRows(fit.Schema, 4), Map(fit, ["S3", "new", "S3", "S3"])));
        Try(() => fit.PredictMean(NewRows(fit.Schema, 4), []));

        Contrast[] columns = [.. fit.Schema.Columns.Select(Contrast.ForColumn)];
        foreach (var contrast in (Contrast[])[.. columns, Contrast.Stack(columns), Contrast.Difference(NewRows(fit.Schema, 4), 0, 3)])
        {
            var hypothesis = contrast.EqualTo([.. Enumerable.Repeat(0.25, contrast.RowCount)]);
            Try(() =>
            {
                var estimate = fit.Estimate(contrast);
                return [.. estimate.Values, .. Values(estimate.Covariance), .. Enumerable.Range(0, contrast.RowCount).SelectMany(i => Test(estimate[i]))];
            });
            Try(() => Test(fit.TTest(hypothesis)));
            Try(() => fit.WaldTest(hypothesis) is var test ? [test.Statistic, test.NumeratorDegreesOfFreedom, test.DenominatorDegreesOfFreedom, test.PValue] : []);
            Try(() => Adjusted(fit.KenwardRoger.TTest(hypothesis)));
            Try(() => fit.KenwardRoger.WaldTest(hypothesis) is var test
                ? [test.Statistic, test.NumeratorDegreesOfFreedom, test.DenominatorDegreesOfFreedom, test.PValue, test.Scaling] : []);
        }

        Try(() => Values(fit.KenwardRoger.Covariance));
        for (var i = 0; i < fit.Rank; i++)
        {
            Try(() => Test(fit.GetCoefficientTest(i)));
            Try(() => Adjusted(fit.KenwardRoger.GetCoefficientTest(i)));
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

        static double[] Test(SatterthwaiteTTest test)
        {
            var (lower, upper) = test.GetConfidenceInterval();
            return [test.Estimate, test.StandardError, test.Statistic, test.DegreesOfFreedom, test.PValue, lower, upper];
        }

        static double[] Adjusted(KenwardRogerTTest test)
        {
            var (lower, upper) = test.GetConfidenceInterval(0.9);
            return [test.Estimate, test.StandardError, test.Statistic, test.DegreesOfFreedom, test.PValue, lower, upper];
        }
    }

    /// <summary>Maps one key per row to each block, whatever the type of its keys.</summary>
    public static GroupPredictionRows[] Map(MixedModelFit fit, string[] schools) =>
    [
        .. fit.Varying.Select(effects => effects.ForRows(NewRows(effects.Schema, schools.Length), effects.Groups switch
        {
            GroupIndex<string> keys => keys.Map(schools),
            GroupIndex<long> keys => keys.Map([.. schools.Select((_, i) => (long)(3 - (i % 4)))]),
            GroupIndex<int> keys => keys.Map([.. schools.Select((_, i) => 1 + (i % 3))]),
            _ => throw new InvalidOperationException("Unknown keys."),
        })),
    ];

    /// <summary>Gets the rows of <see cref="Map"/> as columns, with a key of each type.</summary>
    public static ReadOnlyDataFrame Frame(string[] schools) =>
    [
        ReadOnlySeries.Create([1 / 3d, -0.0, double.NaN, 40], name: "x"),
        ReadOnlySeries.Create([0.1, 4, 7, -2], name: "z"),
        ReadOnlySeries.Create([1d, -1, 1, 1], name: "sign"),
        ReadOnlySeries.Create(schools, name: "school"),
        ReadOnlySeries.Create([3L, 2, 1, 0], name: "rater"),
        ReadOnlySeries.Create([1, 2, 3, 1], name: "group"),
        ReadOnlySeries.Create([0.5, 1, 2, -1], name: "offset"),
        ReadOnlySeries.Create([1d, 2, 3, 0.5], name: "exposure"),
    ];

    public static DesignMatrix NewRows(DesignSchema schema, int count) =>
        schema.Inputs.Count == 0 ? schema.Transform(count) : schema.Transform(Frame(["s0", "s0", "s0", "s0"]));

    private static double[] Values(ReadOnlyTensorSpan<double> matrix)
    {
        var values = new double[(int)matrix.FlattenedLength];
        matrix.FlattenTo(values);
        return values;
    }

    private static MixedModelFit Fit(RegressionSpec spec, MixedModelMethod method = MixedModelMethod.Automatic,
        MixedModelFactorization factorization = MixedModelFactorization.Automatic) =>
        GeneralizedLinearMixedModel.Fit(spec, method, factorization: factorization).GetFitOrThrow();

    private static GaussianResponse Gaussian(double scale = 1) => Response.Gaussian([.. s_eta.Select(v => v * scale)]);

    // The keys ignore case, and the mean and deviation of x have no short decimal form.
    private static GroupIndex<string> Schools()
    {
        var keys = new HashSet<string>(s_schools, StringComparer.OrdinalIgnoreCase) { "unused" };
        return GroupIndex.Create(Series.Create(s_schools, name: "school", categories: CategorySet.Create(keys)),
            [.. Enumerable.Range(0, 12).Select(g => "S" + (11 - g)), "unused"]);
    }

    private static DesignMatrix Line() => new DesignMatrixBuilder().Intercept()
        .Continuous("x", s_x, Center.Mean, Scale.SampleStandardDeviation).Build();

    // One block that shares the population design.
    private static RegressionSpec Slopes(Response response, Link link, Offset? offset = null)
    {
        var line = Line();
        return new RegressionSpec(line, response, link, offset).WithVarying(Schools(), line);
    }

    // Two blocks of one group, the second with a design of its own, and a crossed group with another type of key.
    private static RegressionSpec Crossed(Response response, Link link, Offset? offset = null)
    {
        var line = Line();
        var schools = Schools();
        return new RegressionSpec(line, response, link, offset)
            .WithVarying(schools, new DesignMatrixBuilder(Rows).Intercept().Build())
            .WithVarying(schools, new DesignMatrixBuilder().Continuous("x", s_x, Center.Mean, Scale.SampleStandardDeviation).Build(), Covariance.Diagonal)
            .WithVarying(GroupIndex.Create(Series.Create(s_raters, name: "rater"), [3L, 1, 0, 2]), new DesignMatrixBuilder(Rows).Intercept().Build());
    }

    private static RegressionSpec Intercepts(int[] keys, double[] y)
    {
        var design = new DesignMatrixBuilder(keys.Length).Intercept().Build();
        return new RegressionSpec(design, Response.Gaussian(y), Link.Identity).WithVarying(Groups(keys), design);
    }

    private static GroupIndex<int> Groups(int[] keys) => GroupIndex.Create(Series.Create(keys, name: "group"), [.. keys.Distinct()]);
}
