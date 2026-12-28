// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace FilePerformance;

internal sealed record Workload(Action Run, Func<double[]> Results)
{
    internal static Workload Create(string name) => name switch
    {
        "linear" => Linear(),
        "logit" => Logit(),
        "gp" => ProcessFit(),
        "hierarchy" => Hierarchy(),
        "nuts" => LogisticModel(512, 6, sample: true),
        "large" => LogisticModel(4096, 11, sample: true),
        "long" => LogisticModel(4096, 11, sample: true, transitions: 500),
        "gradient" => LogisticModel(4096, 11, sample: false),
        _ => throw new ArgumentException("Unknown workload.", nameof(name)),
    };

    private static Workload Linear()
    {
        const int Rows = 2048;
        const int Columns = 12;
        var random = new Pcg64Dxsm(1793);
        var x = new double[Rows * Columns];
        var y = new double[Rows];
        for (var i = 0; i < Rows; i++)
        {
            y[i] = 0.5 + random.NextDouble();
            for (var j = 0; j < Columns; j++)
            {
                var value = 2 * random.NextDouble() - 1;
                x[i * Columns + j] = value;
                y[i] += value / (j + 1);
            }
        }

        MultipleLinearRegressionResult fit = null!;
        return new(() => fit = MultipleLinearRegression.Fit(new ReadOnlyTensorSpan<double>(x, [Rows, Columns]), y),
            () => [fit.Intercept, .. fit.Slopes, fit.RSquared]);
    }

    private static Workload Logit()
    {
        const int Rows = 1024;
        var builder = new DesignMatrixBuilder().Intercept();
        var random = new Pcg64Dxsm(2719);
        var eta = new double[Rows];
        for (var j = 0; j < 5; j++)
        {
            var column = new double[Rows];
            for (var i = 0; i < Rows; i++)
            {
                column[i] = 2 * random.NextDouble() - 1;
                eta[i] += column[i] / (j + 1);
            }

            builder.Continuous("x" + j.ToString(CultureInfo.InvariantCulture), column);
        }

        var hits = Array.ConvertAll(eta, v => random.NextBinomial(1, 1 / (1 + Math.Exp(-v))));
        var spec = new RegressionSpec(builder.Build(), Response.Bernoulli(hits), Link.Logit);
        RegressionFit fit = null!;
        return new(() => fit = GeneralizedLinearModel.Fit(spec).GetFitOrThrow(),
            () => [fit.LogLikelihood, .. fit.Coefficients.AsReadOnlySpan()]);
    }

    private static Workload ProcessFit()
    {
        var t = Enumerable.Range(0, 160).Select(i => i / 160.0).ToArray();
        var y = Array.ConvertAll(t, v => Math.Sin(8 * v) + 0.1 * Math.Cos(27 * v));
        ConditionedGaussianProcess fit = null!;
        return new(() => fit = GaussianProcess.Condition(t, y, 0.05, 1, 0.1),
            () => [fit.LogMarginalLikelihood, .. fit.Predict(t)]);
    }

    private static Workload Hierarchy()
    {
        int[] trials = [12, 45, 8, 110, 30, 22, 64, 5];
        int[] successes = [3, 21, 1, 62, 9, 14, 25, 4];
        var model = new Model();
        var average = model.Parameter("average", new Normal(0, 1.5));
        var spread = model.Parameter("spread", new HalfNormal(1));
        var deviation = model.Parameter("deviation", new Normal(0, 1), new Dimension("group", trials.Length));
        var rate = model.Deterministic("rate", Functions.Logistic(average + (spread * deviation)));
        model.Observe("successes", new Binomial(rate), Response.Binomial(successes, trials));
        return Sample(model.Compile(), new NutsOptions(1)
        {
            Chains = 1,
            Warmup = 200,
            Draws = 200,
            MaxDegreeOfParallelism = 1,
            TargetAcceptance = 0.95,
        });
    }

    private static Workload LogisticModel(int rows, int columns, bool sample, int transitions = 100)
    {
        var random = new Philox(3);
        var design = new double[rows * columns];
        var hits = new double[rows];
        for (var i = 0; i < rows; i++)
        {
            var eta = 0.0;
            for (var j = 0; j < columns; j++)
            {
                var x = j == 0 ? 1 : NormalDistribution.Standard.Sample(random);
                design[i * columns + j] = x;
                eta += x * (j % 2 == 0 ? 0.3 : -0.3);
            }

            hits[i] = random.NextDouble() < 1 / (1 + Math.Exp(-eta)) ? 1 : 0;
        }

        var model = new Model();
        var beta = model.Parameter("beta", new Normal(0, 2), new Dimension("coefficient", columns));
        var predictor = Functions.Dot(new ReadOnlyTensorSpan<double>(design, [rows, columns]), beta);
        var y = Expr.Constant(hits);
        model.AddLogDensity(Functions.Sum((y * Functions.LogLogistic(predictor))
            + ((1 - y) * Functions.Log1mLogistic(predictor))));
        var target = model.Compile();
        if (sample)
        {
            return Sample(target, new NutsOptions(3)
            {
                Chains = 1,
                Warmup = transitions,
                Draws = transitions,
                MaxDegreeOfParallelism = 1,
            });
        }

        var position = Enumerable.Range(0, columns).Select(i => i % 2 == 0 ? 0.3 : -0.3).ToArray();
        var gradient = new double[columns];
        var workspace = new double[target.WorkspaceLength];
        var density = 0.0;
        return new(() => density = target.Evaluate(position, gradient, workspace), () => [density, .. gradient]);
    }

    private static Workload Sample(CompiledModel target, NutsOptions options)
    {
        NutsSample fit = null!;
        return new(() => fit = NutsSampler.Sample(target, options), () =>
        {
            var chain = fit.Chains[0];
            var result = new List<double> { chain.StepSize, chain.WarmupDivergences };
            var points = chain.Positions;
            for (var d = 0; d < options.Draws; d++)
            {
                var record = chain.Diagnostics[d];
                result.Add(record.LeapfrogSteps);
                result.Add((int)record.Termination);
                result.Add(record.LogDensity);
                for (var i = 0; i < fit.CoordinateCount; i++)
                {
                    result.Add(points[d, i]);
                }
            }

            return result.ToArray();
        });
    }
}
