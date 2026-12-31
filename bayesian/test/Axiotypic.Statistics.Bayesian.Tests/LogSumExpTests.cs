// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Compares sums of logarithms with high-precision values. <c>ReferenceValues/README.md</c> derives the tolerances,
/// which come from the inputs and not from our results.
/// </summary>
public sealed class LogSumExpTests
{
    private const double Infinity = double.PositiveInfinity;

    private static readonly JsonElement s_data = ReferenceFile.Load("log_sum_exp.json");

    private static readonly BinomialResponse s_successes = Response.Binomial([0, 0, 3, 2], [0, 3, 3, 5]);
    private static readonly PoissonResponse s_counts = Response.Poisson([0, 1, 3, 3]);
    private static readonly MultinomialResponse s_categories = Response.Multinomial([[1, 0], [0, 1], [2, 1], [0, 3]]);
    private static readonly CountRange[] s_ranges = [new(0, 0), new(0, 2), new(3, 3), new(3, 9)];

    // Each total depends on a step that overflows. The parameter is close to 1, so 1e308 times it fits in a double, and
    // twice that does not. The comments give the exact total. Without a check, each calculation gives another number.
    private static readonly Dictionary<string, Func<Expr, Expr>> s_overflows = new(StringComparer.Ordinal)
    {
        // The terms cancel to 0, so each total is ln(2).
        ["product"] = x => LogAddExp((-2 * Large(x)) + Large(x) + Large(x), 0),
        ["quotient"] = x => LogAddExp((-Large(x) / 0.5) + Large(x) + Large(x), 0),
        ["negated product"] = x => LogAddExp(-(2 * Large(x)) + Large(x) + Large(x), 0),
        ["matrix product"] = x =>
            LogAddExp(Dot(Matrix(2, 1, 1, 1, 1), Concat(-Large(x), -Large(x))) + Large(x) + Large(x), 0)[0],
        ["larger of two"] = x => LogAddExp(Max(-2 * Large(x), -3 * Large(x)) + Large(x) + Large(x), 0),
        ["smaller of two"] = x => LogAddExp(Min(-2 * Large(x), 0) + Large(x) + Large(x), 0),
        ["another log-sum"] = x => LogAddExp(-LogAddExp(2 * Large(x), 0) + Large(x) + Large(x), 0),
        ["row beside a log of zero"] = x =>
            LogAddExp((-2 * Concat(Log(0 * x), Large(x))) + Large(x) + Large(x), 0)[1],
        // A later step turns each infinity into a finite number, and some of those into a probability of zero.
        ["exponential"] = x => LogAddExp(Log(0.5 * Exp((-2 * Large(x)) + Large(x) + Large(x))), 0), // ln(1.5)
        ["inverse logit"] = x => LogAddExp(Log(0.5 * Logistic((-2 * Large(x)) + Large(x) + Large(x))), 0), // ln(1.25)
        ["reciprocal"] = x => LogAddExp(Log(1 / (1 + Exp(710 * x))), -712), // About -709.87, and not -712
        // The remaining steps overflow on their own scale.
        ["small factor"] = x => LogAddExp(-(1e-308 * Exp(710 * x)), 0), // About 0.10, and not 0
        ["normal tail"] = x => LogAddExp(1e-308 * LogPhi(-2e154 * x), 0), // About 0.13, and not 0
        ["complementary log-log"] = x => LogAddExp(1e-308 * Log(1 - InverseCloglog(710 * x)), 0), // About 0.10, and not 0
        ["logarithm"] = x => LogAddExp(-Log(10 * Large(x)), -711), // About -710.53, and not -711
        ["division by zero"] = x => LogAddExp(-1 / (0 * x), 0), // No value
        // A log of zero in the same calculation does not excuse them.
        ["log of zero divided by zero"] = x => LogAddExp(Log(0 * x) / (0 * x), 0),
        ["logs of zero divided by one zero"] = x => LogAddExp(Log(0 * Concat(x, x)) / (0 * x), 0)[1],
        ["log of zero divided by a row of zero"] = x => LogAddExp(Log(0 * x) / Concat(x, 0 * x), 0)[1],
        ["log of zero divided by negative zero"] = x => LogAddExp(-Log(0 * x) / (-1 * (0 * x)), 0),
        ["row beside an infinite rate"] = x =>
            LogAddExp(new Gamma(1, Concat(-Log(0 * x), 1e300 * x)).LogDensities([1.0, 1e10]), 0)[1],
        ["count of a category"] = x => LogAddExp(1e-308 * Count([3, 0], -Large(x), 0 * x), 0), // About 0.05, and not 0
        ["unordered answer"] = x => LogAddExp(1e-308 * new Categorical(-Large(x), Large(x))
            .LogProbabilities(new UnorderedAnswers(["a", "b", "c"], ["b"])), 0),
        ["grouped unordered answers"] = x => LogAddExp(1e-308 * new Categorical(-Large(x), 0)
            .LogProbabilities(Response.Multinomial([[0, 3, 0]])), 0),
        ["category beside one without a count"] = x => LogAddExp(
            1e-308 * new Multinomial(Exp(Concat(Log(0 * x), -Large(x), 0 * x)))
                .LogProbabilities(Response.Multinomial([[0, 1, 0], [0, 3, 0]])), 0)[1],
        ["mean beside a missing measurement"] = x => // About 0.13, and not 0
            LogAddExp(1e-308 * Densities(Concat(Log(0 * x), 2e154 * x), 1, double.NaN, 0), 0),
        ["mean beside the mean of another row"] = x =>
            LogAddExp(1e-308 * Densities(Concat(0, Log(0 * x), 0, 2e154 * x), 2, 0, 0, 0, 0), 0)[1],
    };

    // Each total has an impossible term, so it is the other term, which is 0.
    private static readonly Dictionary<string, Func<Expr, Expr>> s_zeros = new(StringComparer.Ordinal)
    {
        ["product"] = x => LogAddExp(2 * Log(0 * x), 0),
        ["quotient"] = x => LogAddExp(Log(0 * x) / 2, 0),
        ["quotient beside a division by zero"] = x => LogAddExp(Log(0 * x) / Concat(x, 0 * x), 0)[0],
        ["matrix product"] = x => Sum(LogAddExp(Dot(Matrix(2, 1, 2, 3, 4), Concat(Log(0 * x), x)), 0)),
        ["one value for two rows"] = x => Sum(LogAddExp(Log(0 * x) * Expr.Constant([1, 2]), 0)),
        ["larger of two"] = x => LogAddExp(Max(Log(0 * x), 2 * Log(0 * x)), 0),
        ["complement"] = x => LogAddExp(3 * Log1mExp(0 * x), 0),
        ["count of successes"] = x => LogAddExp(2 * new Binomial(0 * x).LogProbabilities(Response.Binomial([1], 2)), 0),
        ["count of a category"] = x => LogAddExp(
            2 * new Multinomial(Concat(0 * x, 1)).LogProbabilities(Response.Multinomial([[1, 0]])), 0),
        ["count of a category with a logarithm"] = x => LogAddExp(2 * Count([1, 2], Log(0 * x), 0 * x), 0),
        ["count"] = x => LogAddExp(2 * new Poisson(0 * x).LogProbabilities(Response.Poisson([1])), 0),
        ["exponential"] = x => LogAddExp(Log(0.5 * Exp(2 * Log(0 * x))), 0),
        ["mean for every row"] = x => Sum(LogAddExp(Densities(Concat(x, Log(0 * x)), 2, 0, 0, 0, 0), 0)),
        // The operand is plus infinity in these. It is -ln(0), and not a number that is too large for a double.
        ["product of negatives"] = x => LogAddExp(-1 * (-1 * Log(0 * x)), 0),
        ["negated twice"] = x => LogAddExp(-(-Log(0 * x)), 0),
        ["subtracted"] = x => LogAddExp(5 - (-Log(0 * x)), 0),
    };

    // The first value is 0 and the second is a total. They share a vector with an overflow that the total does not use.
    private static readonly Dictionary<string, Func<Expr, (Expr Value, Expr Total)>> s_shared = new(StringComparer.Ordinal)
    {
        ["lookup"] = x => Share(Exp(Concat(800 * x, x)), rates => LogAddExp(-rates[1], 0)),
        ["sum"] = x => Share(Concat(Large(x), x) + Concat(Large(x), x), rates => LogAddExp(-rates[1], 0)),
        ["running total"] = x =>
        {
            var rates = Exp(Concat(x, 800 * x));
            return (1 / (1 + rates[1]), LogAddExp(-CumulativeSum(rates)[0], 0));
        },
        ["row of a log-sum"] = x => Share(Exp(Concat(800 * x, x)), rates => LogAddExp(-rates, 0)[1]),
        ["mean of another row"] = x => Share(Exp(Concat(800 * x, x)), rates =>
            LogAddExp(Densities(Concat(1 / (1 + rates[0]), 0, rates[1], 0), 2, 0, 0, 0, 0)[1], 0)),
        ["category without a count"] = x => Share(Exp(Concat(800 * x, x)), rates =>
            LogAddExp(Count([0, 2], -rates[0], 0 * rates[1]), 0)),
        ["mean of a missing measurement"] = x => Share(Exp(Concat(800 * x, x)), rates =>
            LogAddExp(Densities(Concat(1 / (1 + rates[0]), rates[1]), 2, 0, 0, double.NaN, 0)[1], 0)),
    };

    // Each distribution has an input that is not finite because of an overflow. Some rows have no trials or a count of zero.
    private static readonly Dictionary<string, Func<Expr, Expr>> s_distributions = new(StringComparer.Ordinal)
    {
        ["binomial"] = input => new Binomial(input).LogProbabilities(s_successes),
        ["binomial of a logarithm"] = input => new Binomial(Exp(input)).LogProbabilities(s_successes),
        ["binomial of a logit"] = input => new Binomial(Logistic(input)).LogProbabilities(s_successes),
        ["binomial of a probit"] = input => new Binomial(Phi(input)).LogProbabilities(s_successes),
        ["binomial of probits"] = input => new Binomial(Phi(input * Expr.Constant([1, 1, 1, 1]))).LogProbabilities(s_successes),
        ["binomial of a complementary log-log"] = input => new Binomial(InverseCloglog(input)).LogProbabilities(s_successes),
        ["binomial of its complement"] = input => new Binomial(1 - InverseCloglog(input)).LogProbabilities(s_successes),
        ["beta-binomial"] = input => new BetaBinomial(input, 2).LogProbabilities(s_successes),
        ["beta-binomial of a complementary log-log"] = input =>
            new BetaBinomial(InverseCloglog(input), 2).LogProbabilities(s_successes),
        ["Dirichlet-multinomial"] = input => new DirichletMultinomial(1, input, 2).LogProbabilities(
            Response.Multinomial([[0, 0, 0], [2, 0, 0], [0, 3, 0], [1, 0, 1]])),
        ["multinomial"] = input => new Multinomial(Concat(input, 1 - input)).LogProbabilities(s_categories),
        ["multinomial of a logarithm"] = input =>
            new Multinomial(Exp(Concat(input, Log1mExp(input)))).LogProbabilities(s_categories),
        ["Poisson"] = input => new Poisson(input).LogProbabilities(s_counts),
        ["Poisson of a logarithm"] = input => new Poisson(Exp(input)).LogProbabilities(s_counts),
        ["negative binomial"] = input => new NegativeBinomial(input, 2).LogProbabilities(s_counts),
        ["negative binomial of a logarithm"] = input => new NegativeBinomial(Exp(input), 2).LogProbabilities(s_counts),
        ["negative binomial precision"] = input => new NegativeBinomial(2, input).LogProbabilities(s_counts),
        ["Poisson range"] = input => new Poisson(input).LogProbabilities(s_ranges),
        ["Poisson range of a logarithm"] = input => new Poisson(Exp(input)).LogProbabilities(s_ranges),
        ["negative binomial range"] = input => new NegativeBinomial(input, 2).LogProbabilities(s_ranges),
    };

    public static TheoryData<string> Vectors => ReferenceFile.Names(s_data.GetProperty("vectors"));
    public static TheoryData<string> Pairs => ReferenceFile.Names(s_data.GetProperty("pairs"));
    public static TheoryData<string> Ties => ReferenceFile.Names(s_data.GetProperty("ties"));
    public static TheoryData<string> Scales => ReferenceFile.Names(s_data.GetProperty("scales"));
    public static TheoryData<string> Spreads => ReferenceFile.Names(s_data.GetProperty("spreads"));
    public static TheoryData<string> Overflows => [.. s_overflows.Keys];
    public static TheoryData<string> Zeros => [.. s_zeros.Keys];
    public static TheoryData<string> Shared => [.. s_shared.Keys];
    public static TheoryData<string> Distributions => [.. s_distributions.Keys];

    [Theory]
    [MemberData(nameof(Vectors))]
    public void ASumAndItsDerivativesMatch(string name)
    {
        var test = ReferenceFile.Find(s_data.GetProperty("vectors"), name);
        var terms = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var (value, gradient) = Evaluate(LogSumExp, terms);
        Check(test, value, gradient);
        CheckTotal(gradient);
        if (terms.Length == 1)
        {
            Assert.Equal(terms[0], value);
            Assert.Equal(1, gradient[0]);
        }

        if (Array.TrueForAll(terms, x => x == terms[0]))
        {
            Assert.All(gradient, share => Assert.Equal(1.0 / terms.Length, share));
        }
    }

    [Theory]
    [MemberData(nameof(Spreads))]
    public void ASumOfThousandsOfTermsMatches(string name)
    {
        var test = ReferenceFile.Find(s_data.GetProperty("spreads"), name);
        var count = test.GetProperty("count").GetInt32();
        var center = test.GetProperty("center").GetDouble();
        var width = test.GetProperty("width").GetDouble();
        var terms = new double[count];
        for (var i = 0; i < count; i++)
        {
            terms[i] = center + (width * (i * 7919L % count / (double)count));
        }

        var (value, gradient) = Evaluate(LogSumExp, terms);
        CheckTotal(gradient);
        Check(test, value, [.. test.GetProperty("rows").EnumerateArray().Select(row => gradient[row.GetInt32()])]);
    }

    // The tolerances of the reference file are absolute near a total of zero, so they do not check these digits. The
    // expected values are ln(1 + exp(x)) from mpmath with 40 digits.
    [Theory]
    [InlineData(-20, 2.061153620314381E-09)]
    [InlineData(-37.5, 5.175555005801868E-17)]
    [InlineData(-700, 9.85967654375977E-305)]
    public void ATotalNearOneKeepsTheDigitsOfASmallTerm(double small, double expected)
    {
        var pair = new double[1];
        LogSumKernels.LogAddExp([0], [small], pair);
        Assert.Equal(expected, pair[0], 1e-13 * expected);
        Assert.Equal(expected, LogSumKernels.LogSumExp([0, small]), 1e-13 * expected);
    }

    // One element more than a chunk of scratch space must not leave that element to a scalar exponential.
    [Theory]
    [InlineData(17)]
    [InlineData(256)]
    [InlineData(257)]
    [InlineData(1025)]
    public void EqualElementsBelowTheLargestHaveEqualShares(int count)
    {
        for (var below = 0.25; below < 40; below += 0.25)
        {
            var terms = new double[count];
            Array.Fill(terms, -below);
            terms[1] = 0;
            var shares = new double[count];
            LogSumKernels.AccumulateLogSumExpDerivative(shares, 1, terms);
            Assert.All(shares.Where((_, i) => i != 1), share => Assert.Equal(shares[0], share));
        }
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void APairAndItsDerivativesMatch(string name)
    {
        var test = ReferenceFile.Find(s_data.GetProperty("pairs"), name);
        var terms = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var (value, gradient) = Evaluate(x => LogAddExp(Gather(x, [0]), Gather(x, [1])), terms);
        Check(test, value, gradient);
        CheckTotal(gradient);
    }

    // The rows cross the end of a chunk of scratch space.
    [Fact]
    public void PairsInAVectorMatchPairsAlone()
    {
        var pairs = s_data.GetProperty("pairs").EnumerateArray().ToArray();
        const int Rows = 600;
        var left = new double[Rows];
        var right = new double[Rows];
        for (var i = 0; i < Rows; i++)
        {
            var inputs = ReferenceFile.Doubles(pairs[i % pairs.Length].GetProperty("inputs"));
            (left[i], right[i]) = (inputs[0], inputs[1]);
        }

        var output = new double[Rows];
        LogSumKernels.LogAddExp(left, right, output);
        var upstream = new double[Rows];
        Array.Fill(upstream, 1);
        var (dx, dy) = (new double[Rows], new double[Rows]);
        LogSumKernels.AccumulateLogAddExpDerivatives(upstream, left, right, dx, dy);
        for (var i = 0; i < Rows; i++)
        {
            Check(pairs[i % pairs.Length], output[i], [dx[i], dy[i]]);
        }
    }

    [Fact]
    public void ASingleValuePairsWithEveryElement()
    {
        double[] position = [0.4, -1, 0.4, 3];
        var (value, gradient) = Evaluate(x => Sum(LogAddExp(Gather(x, [0]), Gather(x, [1, 2, 3]))), position);
        var (swapped, other) = Evaluate(x => Sum(LogAddExp(Gather(x, [1, 2, 3]), Gather(x, [0]))), position);
        var shares = position[1..].Select(x => 1 / (1 + Math.Exp(x - 0.4))).ToArray();
        Assert.Equal(position[1..].Sum(x => Math.Log(Math.Exp(0.4) + Math.Exp(x))), value, 14);
        Assert.Equal(shares.Sum(), gradient[0], 14);
        for (var i = 0; i < shares.Length; i++)
        {
            Assert.Equal(1 - shares[i], gradient[i + 1], 14);
        }

        Assert.Equal(value, swapped);
        Assert.Equal(gradient, other);
        Assert.Throws<ArgumentException>(() => LogAddExp(Expr.Constant([1, 2]), Expr.Constant([1, 2, 3])));
    }

    [Fact]
    public void TheDerivativesOfWhatFollowsReachEveryTerm()
    {
        var (value, gradient) = Evaluate(x => 3 * LogSumExp(x), [2, 2]);
        Assert.Equal(6 + (3 * Math.Log(2)), value, 14);
        Assert.Equal([1.5, 1.5], gradient);
        (value, gradient) = Evaluate(x => Sum(Expr.Constant([3, 5]) * LogAddExp(x, x)), [2, 1]);
        Assert.Equal(11 + (8 * Math.Log(2)), value, 13);
        Assert.Equal([3, 5], gradient);
    }

    [Fact]
    public void AnExpressionCanBeBothOperands()
    {
        var (value, gradient) = Evaluate(x => Sum(LogAddExp(x, x)), [1e6, -3]);
        Assert.Equal(1e6 - 3 + (2 * Math.Log(2)), value, 9);
        Assert.Equal([1, 1], gradient);
    }

    [Theory]
    [InlineData(new double[0], -Infinity)]
    [InlineData(new[] { -Infinity }, -Infinity)]
    [InlineData(new[] { -Infinity, -Infinity, -Infinity }, -Infinity)]
    [InlineData(new[] { -Infinity, -3, -Infinity }, -3)]
    [InlineData(new[] { 2, Infinity, -Infinity }, Infinity)]
    [InlineData(new[] { Infinity, Infinity }, Infinity)]
    [InlineData(new[] { 2, double.NaN, Infinity }, double.NaN)]
    [InlineData(new[] { double.MaxValue, -double.MaxValue }, double.MaxValue)]
    public void AnInfiniteTermFollowsArithmeticAndNaNGivesNaN(double[] terms, double expected)
    {
        ArgumentNullException.ThrowIfNull(terms);
        Assert.Equal(expected, LogSumKernels.LogSumExp(terms));
        if (terms.Length == 2)
        {
            var output = new double[1];
            LogSumKernels.LogAddExp(terms.AsSpan(0, 1), terms.AsSpan(1), output);
            Assert.Equal(expected, output[0]);
        }
    }

    [Fact]
    public void AnExpressionWithNoElementsCannotExist()
    {
        Assert.Throws<ArgumentException>(() => LogSumExp(Expr.Constant(ReadOnlySpan<double>.Empty)));
        Assert.Throws<ArgumentNullException>(() => LogSumExp(null!));
        Assert.Throws<ArgumentNullException>(() => LogAddExp(null!, 1));
    }

    // Each small term alone rounds away beside a tie. Together they do not, whichever comes first.
    [Theory]
    [MemberData(nameof(Ties))]
    public void SmallTermsBesideATieCountInAnyOrder(string name)
    {
        var test = ReferenceFile.Find(s_data.GetProperty("ties"), name);
        var terms = new double[2 + test.GetProperty("count").GetInt32()];
        Array.Fill(terms, test.GetProperty("small").GetDouble());
        terms.AsSpan(0, 2).Clear();
        var (value, gradient) = Evaluate(LogSumExp, terms);
        Check(test, value, [gradient[0], gradient[^1]]);
        Array.Reverse(terms);
        (value, gradient) = Evaluate(LogSumExp, terms);
        Check(test, value, [gradient[^1], gradient[0]]);
    }

    // A share can be too small for a double while the derivative, after a division by a tiny probability, is not.
    [Theory]
    [MemberData(nameof(Scales))]
    public void AShareThatRoundsToZeroKeepsTheScaleThatFollows(string name)
    {
        var test = ReferenceFile.Find(s_data.GetProperty("scales"), name);
        var x = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var scale = test.GetProperty("scale").GetDouble();
        var (value, gradient) = Evaluate(v => scale * LogSumExp(Log(v)), x);
        Check(test, value, gradient);
        (value, gradient) = Evaluate(v => scale * LogAddExp(Log(Gather(v, [0])), Log(Gather(v, [1]))), x);
        Check(test, value, gradient);
        // A single value for several rows adds up its derivatives in another way.
        (value, gradient) = Evaluate(v => scale / 2 * Sum(LogAddExp(Log(Gather(v, [0])), Log(Gather(v, [1, 1])))), x);
        Check(test, value, gradient);
    }

    // The rows are finite, so the sum is a logarithm that is too small for a double and not a probability of zero.
    [Fact]
    public void AFiniteCalculationThatOverflowsRejectsThePosition()
    {
        Assert.True(Rejects(x => LogAddExp(Sum(x), 0), [-1e308, -1e308, 1e308, 1e308]));
        Assert.True(Rejects(x => LogAddExp(x + x, 0), [-1e308]));
        Assert.True(Rejects(x => LogAddExp(x - Expr.Constant(1e308), 0), [-1e308]));
        Assert.True(Rejects(x => LogSumExp(Gather(x + x, [1, 0, 1])), [-1e308, 0]));
        var ten = Response.Binomial([10], 10);
        Assert.True(Rejects(x => LogAddExp(new Binomial(Exp(x)).LogTerms(ten), 0), [-1e308]));
        var events = Response.Poisson([10]);
        Assert.True(Rejects(x => LogAddExp(new Poisson(Exp(x)).LogTerms(events), 0), [-1e308]));

        var (value, gradient) = Evaluate(x => LogAddExp(Sum(x), 0), [-1e308, 1e308, -1e308, 1e308]);
        Assert.Equal(Math.Log(2), value);
        Assert.Equal([0.5, 0.5, 0.5, 0.5], gradient);
        // Here a log of zero is among the terms, so the total is a probability of zero.
        (value, gradient) = Evaluate(x => LogAddExp(Sum(LogOf(x)) + Gather(x, [1]), 0), [-800, -1e300]);
        Assert.Equal(0, value);
        Assert.Equal([0, 0], gradient);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ARowInBlocksThatOverflowsRejectsThePosition(int workers)
    {
        const int Rows = 20_000;
        var last = new double[Rows];
        last[^1] = 1;
        var model = new Model();
        var x = model.FreeParameter("x");
        var terms = x * Expr.Constant(last);
        model.AddLogDensity(Sum(LogAddExp(terms + terms, 0)));
        var target = model.Compile();
        Assert.True(target.RepaysWorkers);
        var gradient = new double[1];
        Assert.Equal((Rows - 1) * Math.Log(2), target.Evaluate([-1e307], gradient, workers, out _), 1e-8);
        Assert.Equal(double.NegativeInfinity, target.Evaluate([-1e308], gradient, workers, out var rejection));
        Assert.False(rejection.FiniteDensity);
    }

    // The lookup has more rows than the terms that it reads.
    [Fact]
    public void ALookupCanRepeatAnImpossibleTerm()
    {
        var (value, gradient) = Evaluate(x => LogSumExp(Gather(LogOf(x), [0, 1, 0, 0, 0])), [-800, 2]);
        Assert.Equal(2 - Math.Log(2), value, 14);
        Assert.Equal([0, 1], gradient);
    }

    // The mean leaves out the impossible term, as the density does.
    [Fact]
    public void PredictionsSimulationsAndPriorsAcceptAnImpossibleTerm()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var mean = LogAddExp(Log(0), x);
        model.Parameter("next", new Normal(mean, 1e-9));
        model.Observe("y", new Normal(mean, 1e-9), [0.0]);
        var draws = model.SamplePrior(20, 1, token);
        var expected = draws["x"].Draws();
        Assert.Equal(expected, model.PredictExpectedResponse(draws, token)["y"].Draws());
        var simulated = model.Simulate(draws, 2, token)["y"].Draws();
        var next = draws["next"].Draws();
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], simulated[i], 1e-7);
            Assert.Equal(expected[i], next[i], 1e-7);
        }

        // A mean of minus infinity is still an error.
        var impossible = new Model();
        var z = impossible.Parameter("z", new Normal(0, 1));
        impossible.Outcome("y", new Normal(LogAddExp(Log(0), LogOf(z - 1000)), 1), 1);
        var positions = impossible.SamplePrior(2, 1, token);
        Assert.Throws<ArithmeticException>(() => impossible.PredictExpectedResponse(positions, token));
        Assert.Throws<ArithmeticException>(() => impossible.Simulate(positions, 1, token));
    }

    // The spectral weights of a curve run as a whole step before the rows. An impossible term must change nothing, and a
    // variance below zero must reject the position even if only an impossible term uses the curve.
    [Theory]
    [InlineData(20, 1)]
    [InlineData(20_000, 1)]
    [InlineData(20_000, 4)]
    public void AnApproximateCurveFollowsTheSameRules(int rows, int workers)
    {
        var inputs = Enumerable.Range(0, rows).Select(i => i % 97 / 10.0).ToArray();
        var data = Expr.Constant([.. inputs.Select(Math.Sin)]);
        var with = Compile((curve, x) => LogAddExp(LogOf(curve - 1000), Error(curve + x)));
        var without = Compile((curve, x) => Error(curve + x));
        var position = Enumerable.Range(0, with.CoordinateCount).Select(i => 0.3 + (0.1 * (i % 5))).ToArray();
        var expected = new double[position.Length];
        var gradient = new double[position.Length];
        Assert.Equal(without.Evaluate(position, expected, workers, out _), with.Evaluate(position, gradient, workers, out _));
        Assert.Equal(expected, gradient);

        var hidden = Compile((curve, x) => LogAddExp(LogOf(curve - 1000), Error(x)));
        var direct = Compile((curve, x) => LogAddExp(curve, Error(x)));
        foreach (var target in new[] { hidden, direct })
        {
            position[0] = 0.3;
            Assert.True(double.IsFinite(target.Evaluate(position, gradient, workers, out _)));
            position[0] = -0.3;
            Assert.Equal(double.NegativeInfinity, target.Evaluate(position, gradient, workers, out _));
        }

        // The sum of the waves overflows, which is not a probability of zero.
        position[0] = 0.3;
        Array.Fill(position, -1e308, 2, position.Length - 2);
        Assert.Equal(double.NegativeInfinity, direct.Evaluate(position, gradient, workers, out _));

        CompiledModel Compile(Func<Expr, Expr, Expr> terms)
        {
            var model = new Model();
            var variance = model.FreeParameter("variance");
            var x = model.FreeParameter("x");
            var curve = model.ApproximateGaussianProcess("curve", inputs, new HilbertSpaceBasis(5, 12, 8), 2, variance);
            model.AddLogDensity(Sum(terms(curve.Values, x)));
            return model.Compile();
        }

        Expr Error(Expr mean) => -0.5 * ((data - mean) * (data - mean));
    }

    [Fact]
    public void APredictionLeavesOutAnImpossibleTermBesideACurve()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var scale = model.Parameter("scale", new Normal(1, 0.1));
        var curve = model.ApproximateGaussianProcess("curve", [0.0, 1, 2], new HilbertSpaceBasis(1, 5, 6), 1, scale * scale);
        model.Deterministic("values", curve.Values);
        model.Outcome("y", new Normal(LogAddExp(Log(0), curve.Values), 1), 3);
        var draws = model.SamplePrior(10, 3, token);
        var means = model.PredictExpectedResponse(draws, token)["y"];
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(draws["values"].Draws(i), means.Draws(i));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOverflowStopsOutputsPredictionsAndUpdates(bool isProduct)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Normal(-1, 0.01));
        model.Observe("y", new Normal(x, 1), [0.0]);
        var fit = model.Sample(new NutsOptions(1) { Chains = 1, Warmup = 50, Draws = 20 }, cancellationToken: token);

        var output = new Model();
        output.Deterministic("total", Overflow(output.Parameter("x", new Normal(-1, 0.01))));
        Assert.Throws<ArithmeticException>(() => output.SamplePrior(2, 1, token));

        var outcome = new Model();
        outcome.Outcome("next", new Normal(Overflow(outcome.Parameter("x", new Normal(-1, 0.01))), 1), 1);
        var draws = outcome.SamplePrior(2, 1, token);
        Assert.Throws<ArithmeticException>(() => outcome.PredictExpectedResponse(draws, token));

        var update = fit.BeginUpdate();
        update.AddLogLikelihood(Overflow(update.Retain("x")));
        Assert.Throws<ArithmeticException>(() => update.Update(cancellationToken: token));

        Expr Overflow(Expr value) => LogAddExp(isProduct ? 2 * (1e308 * value) : (1e308 * value) + (1e308 * value), 0);
    }

    // A log-sum leaves out minus infinity, so without a check these totals are finite and wrong.
    [Theory]
    [MemberData(nameof(Overflows))]
    public void AnOverflowBeforeALogSumStopsACalculation(string name)
    {
        Assert.Throws<ArithmeticException>(() => Calculate(s_overflows[name]));
        Assert.Throws<ArithmeticException>(() => Declare(s_overflows[name]));
    }

    [Theory]
    [MemberData(nameof(Distributions))]
    public void AnOverflowInADistributionStopsEveryRow(string name)
    {
        for (var row = 0; row < 4; row++)
        {
            Assert.Throws<ArithmeticException>(() => Calculate(x =>
                LogAddExp(s_distributions[name]((-2 * Large(x)) + Large(x) + Large(x))[row], 0)));
        }
    }

    [Fact]
    public void AnOverflowInOrderedAnswersStopsEveryRow()
    {
        var token = TestContext.Current.CancellationToken;
        string[] labels = ["low", "middle", "high"];
        var model = new Model();
        var x = model.Parameter("x", new Uniform(1, 1.0001));
        var thresholds = model.Thresholds("thresholds", labels, new Normal(0, 1), new HalfNormal(1));
        var draws = model.SamplePrior(2, 42, token);
        for (var row = 0; row < labels.Length; row++)
        {
            Assert.All(Total(x, row), total => Assert.InRange(total, 0, Math.Log(2)));
            Assert.Throws<ArithmeticException>(() => Total((-2 * Large(x)) + Large(x) + Large(x), row));
        }

        double[] Total(Expr predictor, int row)
        {
            var terms = new OrderedLogistic(predictor, thresholds).LogProbabilities(new OrderedAnswers(labels, labels));
            return model.Calculate(draws, "total", LogAddExp(terms[row], 0), cancellationToken: token).Draws();
        }
    }

    [Theory]
    [MemberData(nameof(Shared))]
    public void AnOverflowThatNoLogSumUsesLeavesTheOutputsAlone(string name)
    {
        var model = new Model();
        var (value, total) = s_shared[name](model.Parameter("x", new Uniform(1, 1.0001)));
        model.Deterministic("value", value);
        model.Deterministic("total", total);

        var draws = model.SamplePrior(2, 42, TestContext.Current.CancellationToken);

        Assert.All(draws["value"].Draws(), result => Assert.Equal(0, result));
        Assert.Equal(Declare(x => s_shared[name](x).Total), draws["total"].Draws());
    }

    // The first total is 0 to the last digit, but the check cannot tell. bayesian/Custom-models.md shows the limit.
    [Fact]
    public void ALimitBeforeAnExponentialAvoidsItsOverflow()
    {
        Assert.Throws<ArithmeticException>(() => Calculate(x => LogAddExp(-Exp(800 * x), 0)));
        Assert.Throws<ArithmeticException>(() => Calculate(x => LogAddExp(-Min(Exp(800 * x), 1e300), 0)));
        Assert.All(Calculate(x => LogAddExp(-Exp(Min(800 * x, 700)), 0)), total => Assert.Equal(0, total));
    }

    [Theory]
    [MemberData(nameof(Zeros))]
    public void ACalculationCanChangeTheLogOfZeroBeforeALogSum(string name)
    {
        Assert.All(Calculate(s_zeros[name]), total => Assert.Equal(0, total));
        Assert.All(Declare(s_zeros[name]), total => Assert.Equal(0, total));
    }

    // At −800 the exponential rounds to zero, so its logarithm is minus infinity.
    [Fact]
    public void AnImpossibleTermHasNoShare()
    {
        var (value, gradient) = Evaluate(x => LogSumExp(LogOf(Gather(x, [0, 1, 2]))), [-800, 0.5, -0.5]);
        Assert.Equal(Math.Log(Math.Exp(0.5) + Math.Exp(-0.5)) - Math.Log(2), value, 14);
        Assert.Equal(0, gradient[0]);
        CheckTotal(gradient);

        var (pair, slopes) = Evaluate(x => LogAddExp(LogOf(Gather(x, [0])), Gather(x, [1])), [-800, 0.5]);
        Assert.Equal(0.5, pair);
        Assert.Equal([0, 1], slopes);
    }

    [Fact]
    public void AnImpossibleTermPassesThroughSumsAndLookups()
    {
        // The first two rows make up one total and the third row the other.
        var (value, gradient) = Evaluate(x =>
        {
            var logs = LogOf(x);
            var first = Sum(Gather(logs, [0, 1])) + Gather(x, [2]) - 1;
            return LogAddExp(first, Gather(logs, [2]) - 4);
        }, [-800, 1, 2]);
        Assert.Equal(2 - Math.Log(2) - 4, value, 14);
        Assert.Equal([0, 0, 1], gradient);
    }

    [Fact]
    public void OnlyImpossibleTermsRejectThePositionUnlessAnotherSumTakesThem()
    {
        Assert.True(Rejects(x => LogSumExp(LogOf(x)), [-800, -900]));
        Assert.True(Rejects(x => Sum(LogAddExp(LogOf(x), LogOf(x - 1))), [-800, 0]));

        // The inner total is impossible, and the outer one leaves it out.
        var (value, gradient) = Evaluate(x => LogAddExp(LogSumExp(LogOf(Gather(x, [0, 1]))), Gather(x, [2])), [-800, -900, 3]);
        Assert.Equal(3, value);
        Assert.Equal([0, 0, 1], gradient);
    }

    [Fact]
    public void AnInfiniteValueWithAnotherUseRejectsThePosition()
    {
        // The product, the right side of a subtraction and the density itself cannot take a log of zero.
        Assert.True(Rejects(x => LogSumExp(2 * LogOf(x)), [-800, 1]));
        Assert.True(Rejects(x => LogSumExp(1 - LogOf(x)), [-800, 1]));
        Assert.True(Rejects(x =>
        {
            var logs = LogOf(x);
            return LogSumExp(logs) + Sum(logs);
        }, [-800, 1]));
        Assert.True(Rejects(x =>
        {
            var logs = LogOf(x);
            return Sum(LogAddExp(logs, x)) + Gather(logs, [1]) + Gather(logs, [0]);
        }, [-800, 1]));
        // Neither can plus infinity or NaN pass, here from an overflow and from the log of a negative number.
        Assert.True(Rejects(x => LogSumExp(Gather(Exp(x), [0, 1])), [800, 1]));
        Assert.True(Rejects(x => LogSumExp(Log(x)), [-1, 1]));
        Assert.False(Rejects(x => LogSumExp(Log(x)), [0, 1]));
        // This holds even where the rest of the calculation would hide them.
        Assert.True(Rejects(x => LogSumExp(1 - (x + x)), [1e308, 1]));
        Assert.True(Rejects(x => LogSumExp(Gather(Log(x), [1, 1])), [-1, 1]));
    }

    // bayesian/Custom-models.md shows both forms. The first loses its largest term without a warning.
    [Fact]
    public void AProbabilityThatRoundsToZeroIsLeftOutButItsLogarithmIsNot()
    {
        var (wrong, _) = Evaluate(x => LogAddExp(Log(0.5 * Exp(Gather(x, [0]))), Gather(x, [1])), [-800, -900]);
        var (right, _) = Evaluate(x => LogAddExp(Math.Log(0.5) + Gather(x, [0]), Gather(x, [1])), [-800, -900]);
        Assert.Equal(-900, wrong);
        Assert.Equal(-800 - Math.Log(2), right, 12);
    }

    // The fit accepts these positions, but an output has no way to store the logarithm of zero.
    [Fact]
    public void AnOutputTakesTheProbabilityOfAnImpossibleTermButNotItsLogarithm()
    {
        Assert.Contains(0, Sample(Exp)["output"].Draws());
        Assert.Throws<ArithmeticException>(() => Sample(term => term));

        static Posterior Sample(Func<Expr, Expr> output)
        {
            var model = new Model();
            var x = model.Parameter("x", new Normal(0, 1));
            // Half of the exponential rounds to zero where x is below about 0.
            var term = LogOf(x - 745);
            model.AddLogDensity(LogAddExp(term, -1));
            model.Deterministic("output", output(term));
            return model.Sample(new NutsOptions(1) { Chains = 1, Warmup = 50, Draws = 50 });
        }
    }

    // The slope of a square root is infinite at zero. The weight of zero must not hide it.
    [Fact]
    public void AnInfiniteSlopeAtAProbabilityOfZeroRejectsThePosition()
    {
        Assert.True(Rejects(x => LogAddExp(0.5 * Log(x), 0), [0]));
        Assert.True(Rejects(x => LogAddExp(Log(0.5 * Exp(0.5 * Log(x))), 0), [0]));
    }

    // One success in one trial has the probability x, so this is ln(1 + x). The slope 1 / x of the count overflows.
    [Fact]
    public void ACountWithATinyProbabilityKeepsItsSlope()
    {
        var one = Response.Binomial([1], 1);
        var (value, gradient) = Evaluate(
            x => Sum(LogAddExp(new Binomial(x).LogTerms(one), 0)), [1e-320]);
        Assert.Equal(1e-320, value, 1e-322);
        // A number this small has only about four digits.
        Assert.Equal(1, gradient[0], 0.01);
        var none = Response.Binomial([0], 1);
        (value, gradient) = Evaluate(
            x => Sum(LogAddExp(new Binomial(1 - x).LogTerms(none), 0)), [1e-300]);
        Assert.Equal(0, value);
        Assert.Equal(0, gradient[0]);
    }

    [Fact]
    public void AnImpossibleCountHasNoShare()
    {
        // With a probability of zero, only the last count is possible. The other part has a probability of 1/2.
        var counts = Response.Binomial([1, 2, 0], 2);
        var model = new Model();
        var x = model.FreeParameter("x");
        // Subtracting this gives a probability of exactly 0 that depends on the parameter.
        var zero = new Binomial(x - 0.25).LogTerms(counts);
        var zeroOfLog = new Binomial(Exp(-1000 - x)).LogTerms(counts);
        var half = new Binomial(2 * x).LogTerms(counts);
        model.AddLogDensity(Sum(LogAddExp(LogAddExp(zero, zeroOfLog), half)));
        var gradient = new double[1];
        var value = model.Compile().Evaluate([0.25], gradient);
        // The second operand is e^-1000 for the first count, and its double probability is 0.
        Assert.Equal(Math.Log(0.5) + Math.Log(0.25) + Math.Log(2.25), value, 14);
        // The possible terms are 4x(1 − 2x), 4x² and (1 − (x − 1/4))² + 1 + (1 − 2x)². The gradient leaves out the slope
        // of the impossible term 2(x − 1/4)(1 − (x − 1/4)), which would add 4.
        Assert.Equal(0 + (2 / 0.25) + ((-2 - 2) / 2.25), gradient[0], 12);
    }

    // The slope of the count is infinite, because 1 / 1e-320 overflows. A weight of zero removes it.
    [Fact]
    public void ACountWithoutWeightAddsNoSlope()
    {
        var counts = Response.Binomial([1], 2);
        var (value, gradient) = Evaluate(
            x => Sum(0 * new Binomial(x).LogTerms(counts)) + (3 * x), [1e-320]);
        Assert.Equal(3e-320, value);
        Assert.Equal([3], gradient);
        Assert.True(Rejects(x => Sum(new Binomial(x).LogTerms(counts)), [1e-320]));
    }

    [Fact]
    public void ATinyRateKeepsTheSlopeOfItsCount()
    {
        // One event has the probability x to within its square, so this is ln(1 + x). The slope 1 / x of the count overflows.
        var one = Response.Poisson([1]);
        var (value, gradient) = Evaluate(
            x => Sum(LogAddExp(new Poisson(x).LogTerms(one), 0)), [1e-320]);
        Assert.Equal(1e-320, value, 1e-322);
        // A number this small has only about four digits.
        Assert.Equal(1, gradient[0], 0.01);

        (value, gradient) = Evaluate(
            x => Sum(0 * new Poisson(x).LogTerms(one)) + (3 * x), [1e-320]);
        Assert.Equal(3e-320, value);
        Assert.Equal([3], gradient);
        Assert.True(Rejects(x => Sum(new Poisson(x).LogTerms(one)), [1e-320]));
    }

    [Fact]
    public void ARateOfZeroHasAShareOfOnlyACountOfZero()
    {
        // The first part has a rate of exactly 0 that depends on the parameter. The other has a rate of 1/2.
        var counts = Response.Poisson([1, 2, 0]);
        var (value, gradient) = Evaluate(x => Sum(LogAddExp(new Poisson(x - 0.25).LogTerms(counts),
            new Poisson(2 * x).LogTerms(counts))), [0.25]);
        var none = Math.Exp(-0.5);
        Assert.Equal(Math.Log(0.5 * none) + Math.Log(0.125 * none) + Math.Log(1 + none), value, 14);
        // The derivatives of the possible terms for x are 2 (1 / 0.5 − 1), 2 (2 / 0.5 − 1) and the shares of −1 and −2.
        Assert.Equal(2 + 6 - ((1 + (2 * none)) / (1 + none)), gradient[0], 14);

        Assert.True(Rejects(x => Sum(LogAddExp(new Poisson(x).LogTerms(counts), 0)), [-1e-9]));
        Assert.True(Rejects(x => LogAddExp(new Poisson(Exp(x) + 1).LogTerms(Response.Poisson([0])), 0), [800]));
    }

    // The outer logarithm has a slope of 1e320, which overflows. Infinity times a share of zero is NaN, not zero.
    [Fact]
    public void AnInfiniteSlopeAboveAnImpossibleTermRejectsThePosition() =>
        Assert.True(Rejects(x => Log(1e-320 + LogAddExp(Log(x), 0)), [0]));

    [Fact]
    public void AModelWithoutLogSumsStillRejectsTheLogOfZero() =>
        Assert.True(Rejects(x => Sum(LogOf(x)), [-800, 1]));

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ImpossibleRowsInBlocksMatchTheOtherOperand(int workers)
    {
        const int Rows = 20_000;
        var shifts = Expr.Constant([.. Enumerable.Range(0, Rows).Select(i => i % 3 == 0 ? -1000.0 : -1)]);
        var other = Expr.Constant([.. Enumerable.Range(0, Rows).Select(i => -(i % 5) / 4.0)]);
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(Sum(LogAddExp(LogOf(x + shifts), other)));
        var target = model.Compile();
        Assert.True(target.WorkspaceLength < Rows);
        Assert.True(target.RepaysWorkers);
        var gradient = new double[1];
        var value = target.Evaluate([0.3], gradient, workers, out _);
        double expected = 0, slope = 0;
        for (var i = 0; i < Rows; i++)
        {
            var first = i % 3 == 0 ? 0 : 0.5 * Math.Exp(0.3 - 1);
            var second = Math.Exp(-(i % 5) / 4.0);
            expected += Math.Log(first + second);
            slope += first / (first + second);
        }

        Assert.Equal(expected, value, 1e-9);
        Assert.Equal(slope, gradient[0], 1e-9);

        // A single row where both are impossible rejects the position.
        var values = Enumerable.Repeat(-1000.0, Rows).ToArray();
        values[0] = 0;
        var impossible = new Model();
        var y = impossible.FreeParameter("y");
        impossible.AddLogDensity(Sum(LogAddExp(LogOf(y + shifts), LogOf(y - Expr.Constant(values)))));
        Assert.Equal(double.NegativeInfinity, impossible.Compile().Evaluate([0], gradient, workers, out var rejection));
        Assert.False(rejection.FiniteDensity);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(5000)]
    public void AnEvaluationAllocatesNothing(int rows)
    {
        var model = new Model();
        var x = model.FreeParameter("x", new Dimension("row", rows));
        model.AddLogDensity(LogSumExp(x) + Sum(LogAddExp(x, 0.5)));
        var target = model.Compile();
        var position = Enumerable.Range(0, rows).Select(i => i * 0.01).ToArray();
        var gradient = new double[rows];
        var workspace = new double[target.WorkspaceLength];
        target.Evaluate(position, gradient, workspace);
        var before = AllocationCounter.Start();
        target.Evaluate(position, gradient, workspace);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static Expr Large(Expr x) => 1e308 * x;

    private static (Expr Value, Expr Total) Share(Expr rates, Func<Expr, Expr> total) => (1 / (1 + rates[0]), total(rates));

    // One row of counts, with the logarithm of each probability.
    private static Expr Count(int[] counts, params Expr[] logarithms) =>
        new Multinomial(Exp(Concat(logarithms))).LogProbabilities(Response.Multinomial([counts]));

    // Independent measurements with a variance of 1.
    private static Expr Densities(Expr mean, int rows, params double[] observed) =>
        MultivariateNormal.FromFactors(mean, [[0], [0]], 1).LogDensities(Matrix(rows, observed));

    private static ReadOnlyTensorSpan<double> Matrix(int rows, params double[] values) =>
        new(values, [rows, values.Length / rows]);

    private static double[] Calculate(Func<Expr, Expr> calculation)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Uniform(1, 1.0001));
        var draws = model.SamplePrior(2, 42, token);
        return model.Calculate(draws, "total", calculation(x), cancellationToken: token).Draws();
    }

    private static double[] Declare(Func<Expr, Expr> calculation)
    {
        var model = new Model();
        model.Deterministic("total", calculation(model.Parameter("x", new Uniform(1, 1.0001))));
        return model.SamplePrior(2, 42, TestContext.Current.CancellationToken)["total"].Draws();
    }

    // The logarithm of half of each exponential. The product keeps the graph from joining the two functions.
    private static Expr LogOf(Expr x) => Log(0.5 * Exp(x));

    private static CompiledModel Compile(Func<Expr, Expr> density, int count)
    {
        var model = new Model();
        model.AddLogDensity(density(model.FreeParameter("x", new Dimension("element", count))));
        return model.Compile();
    }

    private static (double Value, double[] Gradient) Evaluate(Func<Expr, Expr> density, double[] position)
    {
        var gradient = new double[position.Length];
        var value = Compile(density, position.Length).Evaluate(position, gradient);
        Assert.True(double.IsFinite(value));
        return (value, gradient);
    }

    private static bool Rejects(Func<Expr, Expr> density, double[] position)
    {
        var gradient = new double[position.Length];
        var value = Compile(density, position.Length).Evaluate(position, gradient);
        Assert.Equal(value == double.NegativeInfinity, Array.TrueForAll(gradient, double.IsNaN));
        return value == double.NegativeInfinity;
    }

    // Each share is rounded once or twice, and the rounding errors of a long sum add up.
    private static void CheckTotal(double[] gradient) =>
        Assert.True(Math.Abs(gradient.Sum() - 1) <= 4 * Math.ScaleB(1, -52) * (1 + Math.Sqrt(gradient.Length)),
            $"The shares add up to {gradient.Sum():R}.");

    private static void Check(JsonElement test, double value, ReadOnlySpan<double> gradient)
    {
        Near("value", test.GetProperty("value").GetDouble(), value, test.GetProperty("tolerance").GetDouble());
        var expected = ReferenceFile.Doubles(test.GetProperty("gradient"));
        var tolerance = ReferenceFile.Doubles(test.GetProperty("gradientTolerance"));
        Assert.Equal(expected.Length, gradient.Length);
        for (var i = 0; i < gradient.Length; i++)
        {
            Near($"derivative {i}", expected[i], gradient[i], tolerance[i]);
        }
    }

    // The smallest numbers have fewer digits, so allow one step between them.
    private static void Near(string what, double expected, double actual, double tolerance) =>
        Assert.True(Math.Abs(actual - expected) <= Math.Max(tolerance, double.Epsilon),
            $"The {what} is {actual:R}. Expected {expected:R} within {tolerance:R}.");
}
