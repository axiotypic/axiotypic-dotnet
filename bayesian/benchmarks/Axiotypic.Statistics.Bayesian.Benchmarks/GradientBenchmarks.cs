// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using BenchmarkDotNet.Attributes;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian.Benchmarks;

/// <summary>The density of a regression and its gradient, on one thread, with whole vectors and with blocks of rows.</summary>
[MemoryDiagnoser]
public class GradientBenchmarks
{
    private const int Coefficients = 11;
    private CompiledModel _whole = null!;
    private CompiledModel _blocks = null!;
    private double[] _position = null!;
    private double[] _gradient = null!;

    /// <summary>
    /// Logistic has one design matrix. Groups adds a deviation for each ten rows. Counts is a difference of log gamma
    /// functions, whose cost per row is much larger.
    /// </summary>
    [Params("Logistic", "Groups", "Counts")]
    public string Model { get; set; } = "";

    /// <summary>Rows of data. Fewer than 4,096 never use blocks.</summary>
    [Params(1000, 4096, 16_000, 64_000, 256_000)]
    public int Rows { get; set; }

    /// <summary>Compiles the same terms twice. A factor that is first multiplied by one does not use blocks.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _whole = Build(factor => 1 * factor);
        _blocks = Build(factor => factor);
        _position = [.. Enumerable.Range(0, _whole.CoordinateCount).Select(i => 0.05 * (i % 11))];
        _gradient = new double[_position.Length];
    }

    /// <summary>Whole vectors.</summary>
    [Benchmark(Baseline = true)]
    public double Whole() => _whole.Evaluate(_position, _gradient);

    /// <summary>Blocks of 1,024 rows.</summary>
    [Benchmark]
    public double Blocks() => _blocks.Evaluate(_position, _gradient);

    private CompiledModel Build(Func<Expr, Expr> wrap)
    {
        var random = new Philox(3);
        var design = new double[Rows * Coefficients];
        for (var i = 0; i < design.Length; i++)
        {
            design[i] = i % Coefficients == 0 ? 1 : NormalDistribution.Standard.Sample(random);
        }

        var hits = new double[Rows];
        for (var i = 0; i < Rows; i++)
        {
            hits[i] = random.NextInt32(0, 2);
        }

        var model = new Model();
        var beta = model.Parameter("beta", new Normal(0, 2), new Dimension("coefficient", Coefficients));
        var eta = Dot(new ReadOnlyTensorSpan<double>(design, [Rows, Coefficients]), beta);
        var y = Expr.Constant(hits);
        if (Model == "Groups")
        {
            var groups = Rows / 10;
            var effect = model.FreeParameter("effect", new Dimension("group", groups));
            // A standard normal prior without its constant. With enough groups, it is long enough for blocks too.
            model.AddLogDensity(wrap(Sum(-0.5 * (effect * effect))));
            eta += Gather(effect, [.. Enumerable.Range(0, Rows).Select(_ => random.NextInt32(0, groups))]);
        }

        var terms = Model == "Counts"
            ? LogGamma(y + Exp(eta)) - LogGamma(Exp(eta))
            : (y * LogLogistic(eta)) + ((1 - y) * Log1mLogistic(eta));
        model.AddLogDensity(wrap(Sum(terms)));
        return model.Compile();
    }
}
