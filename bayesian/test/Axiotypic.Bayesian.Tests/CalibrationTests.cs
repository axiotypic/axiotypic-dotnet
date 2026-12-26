// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Bayesian.Sampling;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Statistics;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Bayesian;

// Simulation-based calibration (Talts et al., arXiv:1804.06788). Draw parameters from the prior, simulate data from
// them, fit the model and count how many posterior draws lie below each true value. If the density and the sampler are
// right, every count from zero to the number of draws is equally likely. docs/numerical-validation.md gives the reasons
// for the design. The seed, the threshold and the sizes for the correct model were fixed before the first run. If a
// check fails, look for the cause. Another seed would hide it.
public sealed class CalibrationTests
{
    private const uint Seed = 20261222;
    private const int Groups = 4;
    private const int Draws = 19;
    private const int Bins = 10; // Each holds two of the 20 possible ranks.
    private const string Correlation = "group.correlation.logits";

    // The nominal chance that any quantity of a correct model fails, for each family. The quantities get equal shares,
    // 0.000125 for each of the eight with Gaussian data and 0.000143 for each of the seven with counts. The
    // chi-squared test and the thinning are approximations, so the true chance differs a little.
    private const double FalseAlarmRate = 0.001;

    // Little data for each group keeps the posterior wide, so an omitted Jacobian moves it further.
    private const double ResidualPrior = 2;
    private const double InterceptPrior = 1;
    private const double SlopePrior = 0.5;
    private static readonly double[] X = [-1, -1d / 3, 1d / 3, 1];

    // The trials of a binomial row or the exposure of a Poisson row, for each value of X. They differ, so that a
    // density that reads the size of another row is wrong.
    private static readonly int[] Sizes = [1, 8, 4, 2];

    private static readonly string[] CountQuantities =
    [
        "population intercept", "population slope", "intercept scale", "slope scale", "correlation",
        "slope effect of the first group", "log likelihood",
    ];

    private static readonly string[] GaussianQuantities = [.. CountQuantities, "residual scale"];

    private static readonly Settings Short = new(Datasets: 500, Warmup: 150, Thinning: 10);

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(Family.Gaussian)]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void TheHierarchicalModelIsCalibrated(Family family)
    {
        var result = Run(family, Short, Seed);
        Assert.True(result.Passes, result.Report);
    }

    // This error widens the posterior without moving its center, so a check of the average rank would miss it.
    // Rounding differs between platforms and changes the chains. With 500 datasets that alone could hide the error.
    [Fact]
    [Trait("Tier", "Slow")]
    public void AnOmittedCorrelationJacobianFails()
    {
        var result = Run(Family.Gaussian, Short with { Datasets = 1000 }, Seed, new(OmittedJacobian: Correlation));
        Assert.True(result.Rejects("correlation"), result.Report);
    }

    // As a group scale nears zero the likelihood levels off, so without the Jacobian the density has no finite
    // integral. The chains drift until the scale rounds to zero, and the library then refuses to return the draws.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData("group.intercept.scale")]
    [InlineData("group.slope.scale")]
    public void AnOmittedGroupScaleJacobianStopsTheRun(string parameter)
    {
        var error = Assert.Throws<AggregateException>(() =>
            Run(Family.Gaussian, Short, Seed, new(OmittedJacobian: parameter)));
        Assert.Contains(error.Flatten().InnerExceptions, e =>
            e is ArithmeticException && e.Message.Contains($"Invalid '{parameter}'", StringComparison.Ordinal));
    }

    // The scheduled workflow sets a new seed for each run. To repeat a failure, set the seed that its report gives.
    [Theory(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    [InlineData(Family.Gaussian)]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void TheHierarchicalModelIsCalibratedInALongRun(Family family)
    {
        // The calibration workflow supplies the run number unless a specific seed is requested.
        var seed = Environment.GetEnvironmentVariable("CALIBRATION_SEED") is { Length: > 0 } text
            ? uint.Parse(text, CultureInfo.InvariantCulture)
            : Seed;
        var result = Run(family, new(Datasets: 4000, Warmup: 500, Thinning: 30), seed);
        Assert.True(result.Passes, result.Report);
    }

    // The data say more about this scale than about the others, so its Jacobian matters less and needs more datasets.
    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void AnOmittedResidualScaleJacobianFailsInALongRun()
    {
        var result = Run(Family.Gaussian, Short with { Datasets = 3000 }, Seed, new(OmittedJacobian: "sigma"));
        Assert.True(result.Rejects("residual scale"), result.Report);
    }

    [Theory(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void AnOmittedCorrelationJacobianFailsWithCounts(Family family)
    {
        var result = Run(family, Short with { Datasets = 1000 }, Seed, new(OmittedJacobian: Correlation));
        Assert.True(result.Rejects("correlation"), result.Report);
    }

    // An error in the likelihood alone. The fit reads every trial count or exposure as one more than it is.
    [Theory(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void WrongTrialsOrExposuresFail(Family family)
    {
        var result = Run(family, Short, Seed, new(ExtraSize: 1));
        Assert.True(result.Rejects("population intercept"), result.Report);
    }

    // The prior is a calibrated answer for every parameter, so only the log likelihood shows that the data are unused.
    // See Modrák et al., doi:10.1214/23-BA1404.
    [Theory(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    [InlineData(Family.Gaussian)]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void OnlyTheLogLikelihoodRevealsAModelThatIgnoresItsData(Family family)
    {
        var result = Run(family, Short, Seed, new(IgnoresData: true));
        foreach (var quantity in result.Quantities)
        {
            Assert.True(result.Rejects(quantity) == (quantity == "log likelihood"), result.Report);
        }
    }

    private static Result Run(Family family, Settings settings, uint seed, Fault? fault = null)
    {
        var token = TestContext.Current.CancellationToken;
        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine($"Starting {family} with seed {seed}. {settings}.");
        var ranks = new int[settings.Datasets][];
        var divergences = 0;
        Parallel.For(0, settings.Datasets, new ParallelOptions { CancellationToken = token }, i =>
        {
            try
            {
                (ranks[i], var diverged) = Rank(family, settings, seed, i, fault ?? new(), token);
                Interlocked.Add(ref divergences, diverged);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // The report below never appears, so record which dataset to repeat.
                output?.WriteLine($"{family} dataset {i} of seed {seed} failed. {e.GetType().Name}: {e.Message}");
                throw;
            }
        });

        var quantities = family == Family.Gaussian ? GaussianQuantities : CountQuantities;
        var counts = quantities.Select(_ => new int[Bins]).ToArray();
        foreach (var rank in ranks)
        {
            for (var j = 0; j < rank.Length; j++)
            {
                counts[j][rank[j] * Bins / (Draws + 1)]++;
            }
        }

        var result = new Result(family, seed, settings, divergences, quantities, counts);
        output?.WriteLine(result.Report);
        return result;
    }

    // Simulates and fits one dataset. The family, the seed and the index alone determine the result.
    private static (int[] Ranks, int Divergences) Rank(Family family, Settings settings, uint seed, int index,
        Fault fault, CancellationToken token)
    {
        // Each dataset has its own stream, separate from the stream of the sampler that fits it. The families have
        // different parameters, so that one unlucky set cannot fail them all.
        var rng = new Philox(((UInt128)(uint)family << 64) | seed, (uint)index);
        var truth = DrawFromPrior(family, rng);
        var y = Simulate(family, truth, rng);
        var model = Build(family, y, fault);
        ILogDensity target = fault.OmittedJacobian is null
            ? model
            : new WithoutJacobian(model, model.Parameters.Single(p => p.Name == fault.OmittedJacobian));
        var options = new NutsOptions(((ulong)seed << 32) | (uint)index)
        {
            Chains = 1,
            Warmup = settings.Warmup,
            Draws = Draws * settings.Thinning,
            MaxDegreeOfParallelism = 1,
        };
        var posterior = Posterior.From(NutsSampler.Sample(target, options, cancellationToken: token), model, token);

        var expected = Evaluate(family, truth, y);
        var ranks = new int[expected.Length];
        for (var draw = settings.Thinning - 1; draw < options.Draws; draw += settings.Thinning)
        {
            var actual = Evaluate(family, Read(family, posterior.GetDraw(0, draw)), y);
            for (var j = 0; j < ranks.Length; j++)
            {
                ranks[j] += actual[j] < expected[j] ? 1 : 0;
            }
        }

        return (ranks, posterior.Divergences);
    }

    // Everything from here to Evaluate repeats the model without using the library's own priors, transforms, densities
    // or count generators. An error shared by the simulation and the fit would cancel.
    private static Values DrawFromPrior(Family family, Philox rng)
    {
        // The median of three uniform values is Beta(2, 2). That is the LKJ(2) prior for (1 + correlation) / 2.
        double[] uniform = [rng.NextDouble(), rng.NextDouble(), rng.NextDouble()];
        Array.Sort(uniform);
        var correlation = 2 * uniform[1] - 1;
        var interceptScale = InterceptPrior * Math.Abs(NextNormal(rng));
        var slopeScale = SlopePrior * Math.Abs(NextNormal(rng));
        var intercepts = new double[Groups];
        var slopes = new double[Groups];
        for (var j = 0; j < Groups; j++)
        {
            var z = NextNormal(rng);
            intercepts[j] = interceptScale * z;
            slopes[j] = slopeScale * (correlation * z + Math.Sqrt(1 - correlation * correlation) * NextNormal(rng));
        }

        var intercept = NextNormal(rng);
        var slope = NextNormal(rng);
        var residual = family == Family.Gaussian ? ResidualPrior * Math.Abs(NextNormal(rng)) : double.NaN;
        return new(intercept, slope, residual, interceptScale, slopeScale, correlation, intercepts, slopes);
    }

    // Rows are in group order, with one row for each value of X.
    private static double[] Simulate(Family family, Values truth, Philox rng)
    {
        var y = new double[Groups * X.Length];
        for (var i = 0; i < y.Length; i++)
        {
            var eta = truth.Predictor(i);
            var size = Sizes[i % X.Length];
            y[i] = family switch
            {
                Family.Gaussian => eta + truth.Residual * NextNormal(rng),
                Family.Binomial => NextBinomial(rng, size, 1 / (1 + Math.Exp(-eta))),
                _ => NextPoisson(rng, size * Math.Exp(eta)),
            };
        }

        return y;
    }

    private static int NextBinomial(Philox rng, int trials, double probability)
    {
        var successes = 0;
        for (var i = 0; i < trials; i++)
        {
            successes += rng.NextDouble() < probability ? 1 : 0;
        }

        return successes;
    }

    // Counts the events of a process with one event per unit of time on average. The waits are exponential.
    private static int NextPoisson(Philox rng, double mean)
    {
        var events = 0;
        for (var time = NextWait(); time < mean; time += NextWait())
        {
            events++;
        }

        return events;

        double NextWait()
        {
            return -Math.Log(1 - rng.NextDouble());
        }
    }

    // The Box-Muller transform.
    private static double NextNormal(Philox rng)
    {
        var radius = Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble()));
        return radius * Math.Cos(2 * Math.PI * rng.NextDouble());
    }

    // The values to rank, in the order of the quantities. The log likelihood omits terms that depend only on the data.
    private static double[] Evaluate(Family family, Values values, double[] y)
    {
        var logLikelihood = 0d;
        for (var i = 0; i < y.Length; i++)
        {
            var eta = values.Predictor(i);
            var size = Sizes[i % X.Length];
            logLikelihood += family switch
            {
                Family.Gaussian => -Math.Log(values.Residual) - 0.5 * Math.Pow((y[i] - eta) / values.Residual, 2),
                // The log of 1 + exp(eta), written so that a large eta does not overflow.
                Family.Binomial => y[i] * eta - size * (Math.Max(eta, 0) + Math.Log(1 + Math.Exp(-Math.Abs(eta)))),
                _ => y[i] * eta - size * Math.Exp(eta),
            };
        }

        double[] shared =
        [
            values.Intercept, values.Slope, values.InterceptScale, values.SlopeScale, values.Correlation,
            values.Slopes[0], logLikelihood,
        ];
        return family == Family.Gaussian ? [.. shared, values.Residual] : shared;
    }

    private static CompiledModel Build(Family family, double[] y, Fault fault)
    {
        string[] levels = [.. Enumerable.Range(0, Groups).Select(j => $"g{j}")];
        var x = Series.Create(Enumerable.Range(0, y.Length).Select(i => X[i % X.Length]).ToArray(), name: "x");
        var group = Series.Create(Enumerable.Range(0, y.Length).Select(i => levels[i / X.Length]).ToArray(),
            name: "group", categories: new CategorySet<string>(levels));
        var sizes = Enumerable.Range(0, y.Length).Select(i => Sizes[i % X.Length] + fault.ExtraSize).ToArray();
        var response = Series.Create(y, name: "y");
        var line = Intercept + x;
        var terms = line + (line | group);
        var spec = family switch
        {
            Family.Gaussian => Gaussian(response).On(terms),
            Family.Binomial => Binomial(response, Series.Create(sizes, name: "trials")).On(terms),
            _ => Poisson(response).On(terms, offset: Offset.LogExposure<int>(sizes)),
        };

        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var sigma = family == Family.Gaussian ? model.Parameter("sigma", new HalfNormal(ResidualPrior)) : null;
        var prior = GaussianGroupPrior.Correlated([new HalfNormal(InterceptPrior), new HalfNormal(SlopePrior)],
            CorrelationPrior.Lkj(2));
        var effects = model.GroupEffects("group", spec.Varying[0], prior);
        if (!fault.IgnoresData)
        {
            model.Observe("y", spec, beta, varying: [effects], standardDeviation: sigma);
        }

        return model.Compile();
    }

    private static Values Read(Family family, JointDraw draw)
    {
        var residual = family == Family.Gaussian ? draw["sigma"] : double.NaN;
        return new(draw["beta", 0], draw["beta", 1], residual, draw["group.intercept.scale"], draw["group.slope.scale"],
            draw["group.correlation"], ReadEffects("group.intercept.effect"), ReadEffects("group.slope.effect"));

        double[] ReadEffects(string name)
        {
            return [.. Enumerable.Range(0, Groups).Select(j => draw[name, j])];
        }
    }

    /// <summary>One set of parameter values, true or drawn from the posterior. Counts have no residual scale.</summary>
    private sealed record Values(double Intercept, double Slope, double Residual, double InterceptScale,
        double SlopeScale, double Correlation, double[] Intercepts, double[] Slopes)
    {
        // The mean of a Gaussian row, the log odds of a binomial row or the log rate of a Poisson row.
        internal double Predictor(int row)
        {
            var group = row / X.Length;
            return Intercept + Intercepts[group] + X[row % X.Length] * (Slope + Slopes[group]);
        }
    }

    /// <summary>Datasets to simulate, and the length and thinning of the one chain that fits each.</summary>
    private sealed record Settings(int Datasets, int Warmup, int Thinning);

    /// <summary>A deliberate error in the fitted model. The simulation stays correct.</summary>
    private sealed record Fault(string? OmittedJacobian = null, bool IgnoresData = false, int ExtraSize = 0);

    /// <summary>The number of ranks in each bin, for each quantity.</summary>
    private sealed class Result(Family family, uint seed, Settings settings, int divergences, string[] quantities,
        int[][] counts)
    {
        private readonly double[] _p = [.. counts.Select(c => ChiSquaredTest.GoodnessOfFit<int>(c).PValue)];

        internal string[] Quantities => quantities;

        internal bool Passes => Array.TrueForAll(_p, p => p >= FalseAlarmRate / _p.Length);

        internal string Report
        {
            get
            {
                var report = new StringBuilder();
                report.AppendLine(CultureInfo.InvariantCulture,
                    $"{family}. Seed {seed}. {settings}. {divergences} divergences.");
                report.AppendLine(CultureInfo.InvariantCulture,
                    $"Each p-value should be at least {FalseAlarmRate / _p.Length:G3}. Then the ranks, low to high:");
                for (var j = 0; j < _p.Length; j++)
                {
                    report.AppendLine(CultureInfo.InvariantCulture,
                        $"  {quantities[j],-32} p = {_p[j],-8:G2} {string.Join(' ', counts[j])}");
                }

                return report.ToString();
            }
        }

        internal bool Rejects(string quantity)
        {
            return _p[Array.IndexOf(quantities, quantity)] < FalseAlarmRate / _p.Length;
        }
    }

    /// <summary>A model whose density lacks the Jacobian term of one scalar parameter.</summary>
    private sealed class WithoutJacobian(CompiledModel model, ParameterBlock block) : ILogDensity
    {
        public int CoordinateCount => model.CoordinateCount;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            var density = model.Evaluate(position, gradient);
            var u = position[block.Offset];
            if (block.Transform == ParameterTransform.Log)
            {
                // The parameter is exp(u), so the term is u.
                gradient[block.Offset] -= 1;
                return density - u;
            }

            // The correlation is tanh(u / 2), so the term is -2 log cosh(u / 2) - log 2.
            gradient[block.Offset] += Math.Tanh(0.5 * u);
            return density + (2 * Math.Log(Math.Cosh(0.5 * u))) + Math.Log(2);
        }
    }
}
