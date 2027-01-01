// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks factors that run a block of rows at a time against the same graph run as whole vectors.</summary>
/// <remarks>
/// A sum that is added straight into the density can use blocks. One that is first multiplied by one cannot, and that
/// product is exact. So <see cref="Compare"/> compiles the same factors both ways.
/// </remarks>
public sealed class RowBlockTests
{
    // The terms and their derivatives are near one. A row that is lost, repeated or misplaced changes a result by
    // far more than this much per row, and rounding by far less.
    private const double TolerancePerRow = 1e-12;

    // The second case ends with a block of one row. The last two have more blocks than parts.
    [Theory]
    [InlineData(4096)]
    [InlineData(4097)]
    [InlineData(40_000)]
    [InlineData(65_536)]
    public void ARegressionWithGroupsMatchesTheWholeGraph(int rows)
    {
        var random = new Philox(rows);
        var x = Uniform(random, 3 * rows);
        var y = Expr.Constant(Uniform(random, rows));
        var groups = Indices(random, rows, 40);
        Compare(random, rows, model =>
        {
            var beta = model.Parameter("beta", new Normal(0, 1), new Dimension("coefficient", 3));
            var scale = model.Parameter("scale", new HalfNormal(1));
            var z = model.Parameter("z", new Normal(0, 1), new Dimension("group", 40));
            var mean = Dot(new ReadOnlyTensorSpan<double>(x, [rows, 3]), beta) + Gather(scale * z, groups);
            return [Sum(new Normal(mean, scale).LogTerms(y))];
        });
    }

    // The runs of rows in a group do not end where the blocks do.
    [Fact]
    public void SortedGroupsMatchTheWholeGraph()
    {
        const int Rows = 20_000;
        var random = new Philox(9);
        var data = Expr.Constant(Uniform(random, Rows));
        int[] groups = [.. Enumerable.Range(0, Rows).Select(i => i / 700)];
        Compare(random, Rows, model =>
        {
            var effect = model.Parameter("effect", new Normal(0, 1), new Dimension("group", 29));
            return [Sum(LogLogistic(Gather(effect, groups) * data))];
        });
    }

    // The second case has as many thresholds as rows, which must not look like one threshold for each row.
    [Theory]
    [InlineData(20_000, 40)]
    [InlineData(6000, 2000)]
    public void OrderedAnswersMatchTheWholeGraph(int rows, int count)
    {
        var random = new Philox(1448);
        string[] labels = ["never", "sometimes", "often", "always"];
        var questions = GroupIndex.Create(Series.Create(Indices(random, rows, count), name: "question"),
            levels: [.. Enumerable.Range(0, count)]);
        var answers = new OrderedAnswers(labels, [.. Indices(random, rows, 4).Select(i => labels[i])]);
        var x = Expr.Constant(Uniform(random, rows));
        Compare(random, rows, model =>
        {
            var slope = model.Parameter("slope", new Normal(0, 1));
            var cut = model.Thresholds("cut", labels, new Normal(0, 1), new HalfNormal(1), questions);
            return [Sum(new OrderedLogistic(slope * x, cut[questions]).LogProbabilities(answers))];
        });
    }

    // Each part has its own copy of the group derivatives, so the first case has few parts and the second has one.
    [Theory]
    [InlineData(15_000)]
    [InlineData(100_000)]
    public void AModelWithManyGroupsMatchesTheWholeGraph(int count)
    {
        const int Rows = 20_000;
        var random = new Philox(3);
        var data = Expr.Constant(Uniform(random, Rows));
        var groups = Indices(random, Rows, count);
        Compare(random, Rows, model =>
        {
            var effect = model.FreeParameter("effect", new Dimension("group", count));
            return [Sum(LogLogistic(Gather(effect, groups) * data)), Sum(-0.5 * (effect * effect))];
        });
    }

    [Theory]
    [InlineData("arithmetic")]
    [InlineData("exponentials")]
    [InlineData("gamma")]
    [InlineData("log sums")]
    [InlineData("correlation")]
    [InlineData("counts, first shape by row")]
    [InlineData("counts, second shape by row")]
    [InlineData("counts, one expression for both shapes")]
    [InlineData("counts, fixed first shape")]
    [InlineData("counts, fixed second shape")]
    [InlineData("counts, mean by row")]
    [InlineData("counts, concentration by row")]
    [InlineData("events, rate by row")]
    [InlineData("events, common rate")]
    [InlineData("events, logarithm by row")]
    [InlineData("negative binomial, mean by row")]
    [InlineData("negative binomial, log mean by row")]
    [InlineData("negative binomial ranges, precision by row")]
    [InlineData("negative binomial ranges, log mean by row")]
    [InlineData("gamma data")]
    [InlineData("gamma scale data")]
    [InlineData("inverse gamma data")]
    [InlineData("student data")]
    [InlineData("half student prior")]
    [InlineData("gamma prior")]
    [InlineData("gamma scale prior")]
    [InlineData("inverse gamma prior")]
    [InlineData("ranges, common rate")]
    [InlineData("ranges, logarithm by row")]
    [InlineData("beta, common shapes")]
    [InlineData("beta, one shape by row")]
    [InlineData("normal prior")]
    [InlineData("half-normal data")]
    [InlineData("log-normal data")]
    [InlineData("beta data, common shapes")]
    [InlineData("beta data, one shape by row")]
    [InlineData("beta data, one expression for both shapes")]
    [InlineData("beta data, fixed first shape")]
    [InlineData("beta data, fixed second shape")]
    [InlineData("binomial, log odds by row")]
    [InlineData("binomial, normal probability by row")]
    [InlineData("binomial, common normal probability")]
    [InlineData("normal probabilities")]
    [InlineData("cloglog probabilities")]
    [InlineData("counts, cloglog by row")]
    [InlineData("counts, common cloglog")]
    [InlineData("binomial, cloglog by row")]
    [InlineData("binomial, common cloglog")]
    [InlineData("uniform prior by row")]
    [InlineData("no parameters")]
    public void EachOperationMatchesTheWholeGraph(string operation)
    {
        const int Rows = 5000;
        var random = new Philox(7);
        var data = Expr.Constant(Uniform(random, Rows));
        var shares = Expr.Constant([.. Enumerable.Range(0, Rows).Select(i => (i + 0.5) / Rows)]);
        var counts = Response.Binomial([.. Enumerable.Range(0, Rows).Select(i => i % 7)], 9);
        var events = Response.Poisson([.. Enumerable.Range(0, Rows).Select(i => i % 7)]);
        var upper = Enumerable.Range(0, Rows).Select(i => (i % 7) + (i % 5)).ToArray();
        Compare(random, Rows, model =>
        {
            var a = model.Parameter("a", new Normal(0, 1));
            var row = model.FreeParameter("row", new Dimension("row", Rows));
            var positive = Exp(row * data);
            var terms = operation switch
            {
                "arithmetic" => Log(positive + 1) - (data / positive) + (a / positive) - (positive / Exp(a)) + (positive / positive),
                "exponentials" => (Logistic(row) * LogLogistic(a - row)) - Log1mLogistic(row) + (row * row) + (a * a),
                "gamma" => LogGamma(positive) + LogGamma(Exp(a)),
                "log sums" => LogAddExp(row, a) + LogAddExp(data, LogAddExp(3 * row, row)) - LogAddExp(1, row * a),
                "correlation" => new Expr(Operation.PartialCorrelation, Rows, row)
                    + new Expr(Operation.LogSechSquaredHalf, Rows, row),
                "counts, first shape by row" => new BetaBinomial(positive, Exp(a)).LogTerms(counts),
                "counts, second shape by row" => new BetaBinomial(Exp(a), positive).LogTerms(counts),
                "counts, one expression for both shapes" => new BetaBinomial(positive, positive).LogTerms(counts),
                "counts, fixed first shape" => new BetaBinomial(2, positive).LogTerms(counts),
                "counts, fixed second shape" => new BetaBinomial(positive, 2).LogTerms(counts),
                "counts, mean by row" => BetaBinomial.FromMeanAndConcentration(Logistic(row), Exp(a)).LogTerms(counts),
                "counts, concentration by row" => BetaBinomial.FromMeanAndConcentration(Logistic(a), positive).LogTerms(counts),
                // A sum hides the exponential, which would otherwise give its logarithm.
                "events, rate by row" => new Poisson(positive + 1).LogTerms(events),
                "events, common rate" => new Poisson(Exp(a) + 1).LogTerms(events),
                "events, logarithm by row" => new Poisson(Exp(row)).LogTerms(events),
                "negative binomial, mean by row" => new NegativeBinomial(positive + 1, Exp(a)).LogTerms(events),
                "negative binomial, log mean by row" => new NegativeBinomial(positive, Exp(a)).LogTerms(events),
                "negative binomial ranges, precision by row" =>
                    new NegativeBinomial(Exp(a) + 1, positive).LogTerms(events, upper),
                "negative binomial ranges, log mean by row" =>
                    new NegativeBinomial(positive, Exp(a)).LogTerms(events, upper),
                "gamma data" => new Gamma(Exp(a), 2).ObservedTerms(shares),
                "gamma scale data" => Gamma.FromShapeAndScale(Exp(a), 2).ObservedTerms(shares),
                "inverse gamma data" => new InverseGamma(Exp(a), positive).ObservedTerms(shares),
                "student data" => new StudentT(Exp(a), a, 2).ObservedTerms(shares),
                "half student prior" => new HalfStudentT(3, Exp(a)).PriorTerms(row, positive).Target.Left!,
                "gamma prior" => new Gamma(Exp(a), 2).PriorTerms(row, positive).Target.Left!,
                "gamma scale prior" => Gamma.FromShapeAndScale(Exp(a), 2).PriorTerms(row, positive).Target.Left!,
                "inverse gamma prior" => new InverseGamma(Exp(a), 2).PriorTerms(row, positive).Target.Left!,
                "ranges, common rate" => new Poisson(Exp(a) + 1).LogTerms(events, [.. counts.Trials]),
                "ranges, logarithm by row" => new Poisson(Exp(row)).LogTerms(events, [.. counts.Trials]),
                "beta, common shapes" => new Expr(Operation.BetaLogit, Rows, row, new Expr(Operation.Concat, 2, Exp(a), 2)),
                "beta, one shape by row" => new Expr(Operation.BetaLogit, Rows, row,
                    new Expr(Operation.Concat, Rows + 1, positive, 2)),
                "normal prior" => new Normal(0.3, 0.7).LogTerms(row),
                "half-normal data" => new HalfNormal(Exp(a)).ObservedTerms(shares),
                "log-normal data" => new LogNormal(row, Exp(a)).ObservedTerms(shares),
                "beta data, common shapes" => new Beta(Exp(a), 2).ObservedTerms(shares),
                "beta data, one shape by row" => new Beta(positive, Exp(a)).ObservedTerms(shares),
                "beta data, one expression for both shapes" => new Beta(positive, positive).ObservedTerms(shares),
                "beta data, fixed first shape" => new Beta(2, positive).ObservedTerms(shares),
                "beta data, fixed second shape" => new Beta(positive, 2).ObservedTerms(shares),
                "binomial, log odds by row" => new Binomial(Logistic(row)).LogTerms(counts),
                "binomial, normal probability by row" => new Binomial(Phi(row)).LogTerms(counts),
                "binomial, common normal probability" => new Binomial(Phi(a)).LogTerms(counts),
                "normal probabilities" => (Phi(row) * LogPhi(a - row)) + LogPhi(row) + Phi(a),
                "cloglog probabilities" => (InverseCloglog(row) * LogInverseCloglog(a - row)) + Log(1 - InverseCloglog(row)),
                "counts, cloglog by row" => BetaBinomial.FromMeanAndConcentration(InverseCloglog(row), Exp(a)).LogTerms(counts),
                "counts, common cloglog" => BetaBinomial.FromMeanAndConcentration(1 - InverseCloglog(a), positive).LogTerms(counts),
                "binomial, cloglog by row" => new Binomial(1 - InverseCloglog(row)).LogTerms(counts),
                "binomial, common cloglog" => new Binomial(InverseCloglog(a)).LogTerms(counts),
                "uniform prior by row" => positive * model.Parameter("u", new Uniform(-1, 3), new Dimension("row", Rows)),
                _ => 1 - (data * data),
            };
            return [Sum(terms), Sum(-0.5 * (row * row))];
        });
    }

    [Fact]
    public void OperandsWithSeveralUsesMatchTheWholeGraph()
    {
        const int Rows = 5000;
        var random = new Philox(11);
        var data = Expr.Constant(Uniform(random, Rows));
        var order = Indices(random, Rows, Rows);
        Compare(random, Rows, model =>
        {
            var a = model.Parameter("a", new Normal(0, 1));
            var row = model.FreeParameter("row", new Dimension("row", Rows));
            var fitted = model.UpdateInput(Rows, null);
            var shared = Logistic((a * row) + data);
            var twice = Sum(shared * data);
            return
            [
                // Two factors read one vector.
                Sum(shared * row), Sum(Exp(shared)),
                // One factor reads a vector by row and in another order.
                Sum(row * Gather(row, order)), Sum(Logistic(row) * Gather(Logistic(row), order)),
                // A factor inside another, one that is added twice and one that is not only added.
                Sum(data * Logistic(Sum(row * data))), twice, twice, Sum(shared * shared) / Rows,
                // Values that are fixed within a trajectory.
                Sum(fitted * row), Sum(Exp(Gather(fitted, order)) * a),
                // Factors with nothing to divide.
                Sum(data), Sum(row),
            ];
        });
    }

    [Fact]
    public void RandomGraphsMatchTheWholeGraph()
    {
        const int Rows = 4100;
        for (var seed = 0; seed < 40; seed++)
        {
            var random = new Philox(seed);
            var data = Expr.Constant(Uniform(random, Rows));
            var matrix = Uniform(random, 2 * Rows);
            Compare(random, Rows, model =>
            {
                // Replay the same choices for each of the two graphs.
                var choices = new Philox(seed, 1);
                var pair = model.Parameter("pair", new Normal(0, 1), new Dimension("pair", 2));
                var row = model.FreeParameter("row", new Dimension("row", Rows));
                var vectors = new List<Expr> { data, row };
                var scalars = new List<Expr> { 0.5, model.Parameter("a", new Normal(0, 1)) };
                for (var i = 0; i < 14; i++)
                {
                    var x = Pick(vectors);
                    var y = choices.NextDouble() < 0.3 ? Pick(scalars) : Pick(vectors);
                    vectors.Add(choices.NextInt32(0, 10) switch
                    {
                        0 => 0.5 * (x + y),
                        1 => 0.5 * (y - x),
                        2 => Logistic(x) * y,
                        3 => x / (1.5 + Logistic(y)),
                        4 => Logistic(y) / Exp(Logistic(x)),
                        5 => -LogLogistic(x) / 2,
                        6 => Logistic(Dot(new ReadOnlyTensorSpan<double>(matrix, [Rows, 2]), pair)),
                        7 => Gather(x, Indices(choices, Rows, Rows)),
                        8 => 0.5 * LogAddExp(x, y),
                        _ => Gather(pair, Indices(choices, Rows, 2)),
                    });
                    scalars.Add(Sum(Pick(vectors)) / Rows);
                }

                return [Sum(vectors[^1]), Sum(Pick(vectors)), Sum(Pick(vectors)), Pick(scalars), Sum(-0.5 * (row * row))];

                Expr Pick(List<Expr> from) => from[choices.NextInt32(0, from.Count)];
            }, $"Seed {seed}");
        }
    }

    // The later terms add large derivatives that cancel. A factor that adds its own derivatives before they have
    // canceled loses them to rounding. The first case has one part for all the rows and the second has several.
    [Theory]
    [InlineData(100_000)]
    [InlineData(10)]
    public void LaterTermsThatCancelLeaveTheGradientOfAFactor(int count)
    {
        const int Rows = 4096;
        var random = new Philox(5);
        var groups = Indices(random, Rows, count);
        Compare(random, Rows, model =>
        {
            var scalar = model.FreeParameter("scalar");
            var row = model.FreeParameter("row", new Dimension("row", Rows));
            var effect = model.FreeParameter("effect", new Dimension("group", count));
            return [Sum(LogLogistic(scalar + row + Gather(effect, groups))), Cancel(scalar), Cancel(row), Cancel(effect)];
        });

        static Expr Cancel(Expr value) => Sum(1e20 * value) - Sum(1e20 * value);
    }

    [Fact]
    public void AFactorThatReadsFewOfManyGroupsNeedsNoCopyOfTheirDerivatives()
    {
        const int Groups = 100_000;
        var model = new Model();
        var effect = model.FreeParameter("effect", new Dimension("group", Groups));
        model.AddLogDensity(Sum(Gather(effect, Indices(new Philox(1), 4096, Groups))));
        // The groups and the sum have a value and a derivative. The rest is one block of the 4,096 rows.
        Assert.Equal((2 * (Groups + 1)) + (2 * 1024), model.Compile().WorkspaceLength);
    }

    [Theory]
    [InlineData(4095, false)]
    [InlineData(4096, true)]
    public void OnlyALongFactorUsesBlocks(int rows, bool blocks)
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(Sum(x * Expr.Constant(Uniform(new Philox(1), rows))));
        // The whole graph holds the parameter, the data, the product and the sum, each with a derivative.
        var whole = 2 * (1 + rows + rows + 1);
        Assert.Equal(blocks, model.Compile().WorkspaceLength != whole);
    }

    // The kernel of a new operation can need all its rows. It must say that it takes a range before blocks use it.
    [Fact]
    public void AnOperationThatBlocksDoNotKnowRunsAsAWhole()
    {
        const int Rows = 5000;
        var model = new Model();
        var row = model.FreeParameter("row", new Dimension("row", Rows));
        model.AddLogDensity(Sum(new Expr((Operation)int.MaxValue, Rows, row)));
        // The whole graph holds the parameter, the operation and the sum, each with a derivative.
        Assert.Equal(2 * (Rows + Rows + 1), model.Compile().WorkspaceLength);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ARowWithNoFiniteValueRejectsThePosition(int workers)
    {
        // Only the last row is negative at zero.
        CheckRejection(workers, x => Log(x + LastRow(1, -1)), rejected: 0, accepted: 2, finiteDensity: false);
        // The last exponential overflows, but its reciprocal and so the sum are finite.
        CheckRejection(workers, x => 1 / Exp(x * LastRow(1, 1000)), rejected: 1, accepted: 0.5, finiteDensity: false);
        // Every row is finite, and only the sum of the derivatives overflows.
        CheckRejection(workers, x => LastRow(1e306, 1e306) * x, rejected: 0, accepted: null, finiteDensity: true);
    }

    [Fact]
    public void AnEvaluationInCallerStorageAllocatesNothing()
    {
        var target = Regression(5000);
        double[] position = [0.1, -0.2, 0.3];
        var gradient = new double[3];
        var workspace = new double[target.WorkspaceLength];
        target.Evaluate(position, gradient, workspace);
        var before = AllocationCounter.Start();
        target.Evaluate(position, gradient, workspace);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void SamplingReplaysForAnyWorkerLimit(int chains)
    {
        var target = Regression(8000);
        Assert.True(target.RepaysWorkers);
        var options = new NutsOptions(31) { Chains = chains, Warmup = 25, Draws = 10 };
        double[]? first = null;
        foreach (var workers in new[] { 1, 2, 7, -1 })
        {
            var run = NutsSampler.Sample(target, options with { MaxDegreeOfParallelism = workers },
                cancellationToken: TestContext.Current.CancellationToken);
            var draws = new double[chains * options.Draws * target.CoordinateCount];
            run.CopyDrawsTo(new TensorSpan<double>(draws, [chains, options.Draws, target.CoordinateCount]));
            first ??= draws;
            Assert.Equal(first, draws);
        }
    }

    [Fact]
    public void RunningChainsShareTheSpareWorkers()
    {
        var target = new SpareWorkerTarget(Regression(8000), 8);
        Assert.Equal(8, target.Workers);
        target.Start(10);
        Assert.Equal(1, target.Workers);
        for (var running = 9; running > 0; running--)
        {
            target.Finish();
            Assert.Equal(Math.Max(1, 8 / running), target.Workers);
        }

        target.Finish();
        Assert.Equal(1, target.Workers);
    }

    private static Expr LastRow(double others, double last)
    {
        var values = new double[50_000];
        Array.Fill(values, others);
        values[^1] = last;
        return Expr.Constant(values);
    }

    private static void CheckRejection(int workers, Func<Expr, Expr> terms, double rejected, double? accepted,
        bool finiteDensity)
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        // The last term is costly enough for several workers.
        model.AddLogDensity(Sum(terms(x) + LogGamma(Exp(x))));
        var target = model.Compile();
        Assert.True(target.RepaysWorkers);
        var gradient = new double[1];
        Assert.Equal(double.NegativeInfinity, target.Evaluate([rejected], gradient, workers, out var rejection));
        Assert.True(double.IsNaN(gradient[0]));
        Assert.Equal(finiteDensity, rejection.FiniteDensity);
        if (accepted is { } position)
        {
            Assert.True(double.IsFinite(target.Evaluate([position], gradient, workers, out _)));
            Assert.True(double.IsFinite(gradient[0]));
        }
    }

    private static CompiledModel Regression(int rows)
    {
        var random = new Philox(rows);
        var design = new ReadOnlyTensorSpan<double>(Uniform(random, 2 * rows), [rows, 2]);
        var model = new Model();
        var beta = model.Parameter("beta", new Normal(0, 1), new Dimension("coefficient", 2));
        model.Observe("y", new Normal(Dot(design, beta), model.Parameter("sd", new HalfNormal(1))), Uniform(random, rows));
        return model.Compile();
    }

    // Checks the blocks against whole vectors, and then every way to run the blocks against each other.
    private static void Compare(Philox random, int rows, Func<Model, Expr[]> factors, string? message = null)
    {
        var whole = Compile(factor => 1 * factor);
        var blocks = Compile(factor => factor);
        Assert.True(blocks.WorkspaceLength < whole.WorkspaceLength, message);
        var position = Uniform(random, whole.CoordinateCount);
        var expected = new double[position.Length];
        var density = whole.Evaluate(position, expected);
        Assert.True(double.IsFinite(density), message);
        var gradient = new double[position.Length];
        var workspace = new double[blocks.WorkspaceLength];
        Array.Fill(workspace, double.NaN);
        var value = blocks.Evaluate(position, gradient, workspace);
        var tolerance = TolerancePerRow * rows;
        Assert.True(Math.Abs(value - density) <= tolerance, $"{message} Density {value}, expected {density}.");
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.True(Math.Abs(gradient[i] - expected[i]) <= tolerance,
                $"{message} Coordinate {i} has {gradient[i]}, expected {expected[i]}.");
        }

        foreach (var workers in new[] { 1, 2, 3, 8 })
        {
            var again = new double[position.Length];
            Assert.Equal(value, blocks.Evaluate(position, again, workers, out _));
            Assert.Equal(gradient, again);
        }

        CompiledModel Compile(Func<Expr, Expr> wrap)
        {
            var model = new Model();
            foreach (var factor in factors(model))
            {
                model.AddLogDensity(wrap(factor));
            }

            return model.Compile();
        }
    }

    private static double[] Uniform(Philox random, int length) =>
        [.. Enumerable.Range(0, length).Select(_ => (2 * random.NextDouble()) - 1)];

    private static int[] Indices(Philox random, int length, int limit) =>
        [.. Enumerable.Range(0, length).Select(_ => random.NextInt32(0, limit))];
}
