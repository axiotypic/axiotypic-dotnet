// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

public sealed class CustomFunctionTests
{
    private static readonly double[] s_weights = [0.1, 0.4, 0.3, 0.2];
    private static readonly double[] s_offsets = [-1.5, 0.25, 0, 2];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Births: the intercept c that solves w[0] logistic(c + o[0]) + w[1] logistic(c + o[1]) + ... = rate, where the weights
    // sum to one. The rate and the offsets are inputs, and the weights are data.
    private static Expr Intercept(Expr rate, Expr offsets, DerivativeFunction? derivatives = null) =>
        Custom("intercept", [rate, offsets], 1, Solve,
            derivatives ?? ((_, _, slopes, own, terms) => AddDerivatives(slopes, own, terms)), workspaceLength: s_weights.Length);

    // The terms are the derivatives of the sum with respect to each offset. Their total is the one for the intercept.
    private static void Solve(FunctionInputs inputs, Span<double> result, Span<double> terms)
    {
        var rate = inputs[0][0];
        var offsets = inputs[1];

        // Every offset at the largest, or at the smallest, gives a limit for the intercept.
        var logOdds = Math.Log(rate / (1 - rate));
        var low = logOdds - TensorPrimitives.Max(offsets);
        var high = logOdds - TensorPrimitives.Min(offsets);
        var intercept = (low + high) / 2;
        for (var iteration = 0; iteration < 100; iteration++)
        {
            var excess = -rate;
            for (var i = 0; i < offsets.Length; i++)
            {
                var p = 1 / (1 + Math.Exp(-(intercept + offsets[i])));
                excess += s_weights[i] * p;
                terms[i] = s_weights[i] * p * (1 - p);
            }

            (low, high) = excess > 0 ? (low, intercept) : (intercept, high);
            var next = intercept - (excess / TensorPrimitives.Sum<double>(terms));
            next = next >= low && next <= high ? next : (low + high) / 2;
            if (Math.Abs(next - intercept) <= 1e-14 * Math.Max(1, Math.Abs(next)))
            {
                result[0] = next;
                return;
            }

            intercept = next;
        }

        result[0] = double.NaN;
    }

    private static void AddDerivatives(ReadOnlySpan<double> resultDerivatives, InputDerivatives inputDerivatives,
        ReadOnlySpan<double> terms)
    {
        var slope = resultDerivatives[0] / TensorPrimitives.Sum(terms);
        inputDerivatives[0][0] += slope;
        for (var i = 0; i < terms.Length; i++)
        {
            inputDerivatives[1][i] -= slope * terms[i];
        }
    }

    [Theory]
    [InlineData(0.0001)]
    [InlineData(0.02)]
    [InlineData(0.5)]
    [InlineData(0.9)]
    public void EqualOffsetsGiveTheExactInterceptAndDerivatives(double rate)
    {
        const double Offset = 0.75;
        var model = new Model();
        var t = model.FreeParameter("t");
        var offset = model.FreeParameter("offset");
        model.AddLogDensity(Intercept(t, offset + new double[4]));
        var target = model.Compile();
        var gradient = new double[2];

        // The density is the intercept itself.
        Assert.Equal(Math.Log(rate / (1 - rate)) - Offset, target.Evaluate([rate, Offset], gradient), 1e-10);
        var slope = 1 / (rate * (1 - rate));
        Assert.Equal(slope, gradient[0], 1e-10);
        Assert.Equal(-1, gradient[1], 1e-10);
    }

    [Theory]
    [InlineData(0.0001)]
    [InlineData(0.002)]
    [InlineData(0.05)]
    [InlineData(0.3)]
    [InlineData(0.9)]
    public void UnequalOffsetsGiveTheGradientOfFiniteDifferences(double rate)
    {
        var model = new Model();
        var logOdds = model.Parameter("log odds", new Normal(0, 5));
        var offsets = model.Parameter("offsets", new Normal(0, 1), new Dimension("group", 4));
        var intercept = Intercept(Logistic(logOdds), offsets);
        model.Observe("births", new Binomial(Logistic(intercept + offsets)), Response.Binomial([3, 1, 4, 1], [40, 30, 50, 10]));
        model.AddLogDensity(-0.5 * intercept * intercept);
        GraphTests.CheckGradient(model.Compile(), [Math.Log(rate / (1 - rate)), .. s_offsets], tolerance: 1e-6);

        // The solution gives the rate back.
        var solution = new Model();
        solution.AddLogDensity(Intercept(solution.FreeParameter("t"), Expr.Constant(s_offsets)));
        var solved = solution.Compile().Evaluate([rate], new double[1]);
        var total = 0.0;
        for (var i = 0; i < s_weights.Length; i++)
        {
            total += s_weights[i] / (1 + Math.Exp(-(solved + s_offsets[i])));
        }

        Assert.Equal(rate, total, 1e-14);
    }

    [Fact]
    public void TheCheckPassesTheDerivativesOfASolution()
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Beta(1, 4));
        var offsets = model.Parameter("offsets", new Normal(0, 1), new Dimension("group", 4));
        model.Deterministic("intercept", Intercept(rate, offsets));
        var check = model.CheckDerivatives(25, 1, Token);
        Assert.True(check.Passed, check.ToString());
        Assert.Equal(25, check.Positions);
        Assert.Equal([0, 1], check.Comparisons.Select(comparison => comparison.Input));
        Assert.All(check.Comparisons, comparison =>
        {
            Assert.Equal("intercept", comparison.Function);
            Assert.Equal(25, comparison.Positions);
            Assert.True(comparison.Difference <= 1e-4 * Math.Abs(comparison.Supplied), comparison.ToString());
        });
        Assert.Equal(check.ToString(), model.Compile().CheckDerivatives(25, 1, Token).ToString());
    }

    public static TheoryData<string, DerivativeFunction, int> Mistakes => new()
    {
        {
            "a wrong sign", (_, _, slopes, derivatives, terms) =>
            {
                AddDerivatives(slopes, derivatives, terms);
                TensorPrimitives.Negate(derivatives[1], derivatives[1]);
            }, 1
        },
        {
            "an input that is left out", (_, _, slopes, derivatives, terms) =>
            {
                AddDerivatives(slopes, derivatives, terms);
                derivatives[0].Clear();
            }, 0
        },
        {
            "one value that is left out", (_, _, slopes, derivatives, terms) =>
            {
                AddDerivatives(slopes, derivatives, terms);
                derivatives[1][2] = 0;
            }, 1
        },
        {
            "no use of the derivative of the density", (_, _, slopes, derivatives, terms) =>
            {
                AddDerivatives(slopes, derivatives, terms);
                derivatives[0][0] /= slopes[0];
            }, 0
        },
        {
            "a value that is not finite", (_, _, slopes, derivatives, terms) =>
            {
                AddDerivatives(slopes, derivatives, terms);
                derivatives[0][0] = double.NaN;
            }, 0
        },
    };

    [Theory]
    [MemberData(nameof(Mistakes))]
    public void TheCheckFindsAMistakeAndNamesTheInput(string mistake, DerivativeFunction derivatives, int input)
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Beta(1, 4));
        var offsets = model.Parameter("offsets", new Normal(0, 1), new Dimension("group", 4));
        model.Deterministic("intercept", Intercept(rate, offsets, derivatives));
        var check = model.CheckDerivatives(25, 1, Token);
        Assert.False(check.Passed, mistake);
        var wrong = Assert.Single(check.Comparisons, comparison => !comparison.Passed);
        Assert.Equal(input, wrong.Input);
        Assert.False(wrong.Difference <= 1e-4 * Math.Abs(wrong.Estimated), wrong.ToString());
        Assert.StartsWith($"intercept, input {input}: differs.", wrong.ToString(), StringComparison.Ordinal);
        Assert.Equal(mistake == "one value that is left out", wrong.InputElement == 2);
    }

    [Fact]
    public void TheCheckSkipsInputsThatDependOnNoParameter()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        model.Deterministic("product", Custom("product", [Expr.Constant([2, 3]), x], 2,
            (inputs, result, _) => TensorPrimitives.Multiply(inputs[0], inputs[1][0], result),
            (inputs, _, slopes, derivatives, _) => derivatives[1][0] += TensorPrimitives.Dot(inputs[0], slopes)));
        var comparison = Assert.Single(model.CheckDerivatives(5, 2, Token).Comparisons);
        Assert.Equal(1, comparison.Input);
        Assert.True(comparison.Passed);
    }

    // The value exists for x > 0 only, and half of the positions have none.
    [Fact]
    public void TheCheckCountsOnlyPositionsWhereTheFunctionHasAValue()
    {
        static DerivativeCheck Check(ValueFunction values)
        {
            var model = new Model();
            var x = model.Parameter("x", new Normal(0, 1));
            model.Deterministic("y", Custom("logarithm", [x], 1, values,
                (inputs, _, slopes, derivatives, _) => derivatives[0][0] += slopes[0] / inputs[0][0]));
            return model.CheckDerivatives(40, 3, Token);
        }

        var comparison = Assert.Single(Check((inputs, result, _) => result[0] = Math.Log(inputs[0][0])).Comparisons);
        Assert.True(comparison.Passed, comparison.ToString());
        Assert.InRange(comparison.Positions, 5, 35);

        // The input spreads over about 1e-6, and is not finite at some positions. The step must still follow that spread.
        var other = new Model();
        var small = 1e-6 * Log(other.Parameter("x", new Normal(1, 1)));
        other.Deterministic("wave", Custom("wave", [small], 1, (inputs, result, _) => result[0] = Math.Sin(1e6 * inputs[0][0]),
            (inputs, _, slopes, derivatives, _) => derivatives[0][0] += 1e6 * Math.Cos(1e6 * inputs[0][0]) * slopes[0]));
        comparison = Assert.Single(other.CheckDerivatives(40, 3, Token).Comparisons);
        Assert.True(comparison.Passed, comparison.ToString());
        Assert.InRange(comparison.Positions, 25, 39);

        var never = Check((_, result, _) => result[0] = double.NaN);
        Assert.False(never.Passed);
        comparison = Assert.Single(never.Comparisons);
        Assert.Equal(0, comparison.Positions);
        Assert.True(double.IsNaN(comparison.Difference));
        Assert.Equal("logarithm, input 0: no comparison was possible.", never.ToString());
    }

    // Each result alone gives the right derivative. The second term replaces the first when both results have one.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCheckAddsUpTheTermsOfSeveralResults(bool replaces)
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var z = model.Parameter("z", new Normal(0, 1));
        var pair = Custom("pair", [z, x], 2,
            (inputs, result, _) => (result[0], result[1]) = (inputs[1][0], (2 * inputs[1][0]) + inputs[0][0]),
            (_, _, slopes, derivatives, _) =>
            {
                derivatives[0][0] += slopes[1];
                derivatives[1][0] += slopes[0];
                if (slopes[1] != 0)
                {
                    derivatives[1][0] = (replaces ? 0 : derivatives[1][0]) + (2 * slopes[1]);
                }
            });
        model.AddLogDensity(pair[0] + pair[1]);
        var gradient = new double[2];
        model.Compile().Evaluate([0, 0], gradient);
        Assert.Equal(replaces ? 2 : 3, gradient[0]);

        var check = model.CheckDerivatives(20, 1, Token);
        Assert.Equal(!replaces, check.Passed);
        Assert.True(check.Comparisons[0].Passed);
        Assert.Equal(!replaces, check.Comparisons[1].TermsAddUp);
        Assert.Equal(20, check.Comparisons[1].Positions);
        Assert.Equal(replaces, check.ToString().Contains("pair, input 1: the terms of several results do not add up.",
            StringComparison.Ordinal));
    }

    // A large constant in the result must not hide a wrong derivative. Beside 10^10, rounding hides the slope only where x
    // is close to zero, because the steps are small there. Beside 10^17 it hides the slope everywhere.
    [Theory]
    [InlineData(0, 20, 20)]
    [InlineData(1e6, 20, 20)]
    [InlineData(-1e10, 15, 20)]
    [InlineData(1e10, 15, 20)]
    [InlineData(1e17, 0, 0)]
    public void TheCheckFindsAWrongSignBesideALargeConstant(double constant, int fewest, int most)
    {
        DerivativeComparison Check(double sign)
        {
            var model = new Model();
            var x = model.Parameter("x", new Normal(0, 1));
            model.Deterministic("y", Custom("shifted", [x], 1, (inputs, result, _) => result[0] = constant + inputs[0][0],
                (_, _, slopes, derivatives, _) => derivatives[0][0] += sign * slopes[0]));
            return Assert.Single(model.CheckDerivatives(20, 1, Token).Comparisons);
        }

        var right = Check(1);
        Assert.InRange(right.Positions, fewest, most);
        Assert.Equal(most > 0, right.Passed);
        var wrong = Check(-1);
        Assert.InRange(wrong.Positions, fewest, most);
        Assert.False(wrong.Passed);
        Assert.Contains(most > 0 ? ": differs. " : ": not every derivative was compared. ", wrong.ToString(),
            StringComparison.Ordinal);
    }

    // A solver can leave a small error that differs from one input to the next. The second result does not depend on the
    // first input, apart from such an error.
    [Fact]
    public void TheCheckPassesAFunctionThatIsLessAccurateThanRounding()
    {
        static double Inexact(double value) => value * (1 + (1e-12 * Math.Sin(1e9 * value)));

        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var y = model.Parameter("y", new Normal(50, 1));
        model.Deterministic("values", Custom("inexact", [x, y], 2,
            (inputs, result, _) =>
            {
                result[0] = Inexact(Math.Exp(inputs[0][0]) + inputs[1][0]);
                result[1] = inputs[1][0] + (1e-12 * Math.Sin(1e9 * inputs[0][0]));
            },
            (inputs, _, slopes, derivatives, _) =>
            {
                derivatives[0][0] += Math.Exp(inputs[0][0]) * slopes[0];
                derivatives[1][0] += slopes[0] + slopes[1];
            }));
        var check = model.CheckDerivatives(50, 4, Token);
        Assert.True(check.Passed, check.ToString());
    }

    [Fact]
    public void TheCheckNeedsAFunctionAndAPriorForEveryParameter()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        model.Deterministic("constant", Square(3));
        Assert.Contains("Functions.Custom", Assert.Throws<InvalidOperationException>(() =>
            model.CheckDerivatives(5, 1, Token)).Message, StringComparison.Ordinal);
        model.Deterministic("square", Square(x));
        Assert.Throws<ArgumentOutOfRangeException>(() => model.CheckDerivatives(0, 1, Token));
        Assert.Throws<OperationCanceledException>(() => model.CheckDerivatives(5, 1, new CancellationToken(true)));

        // A term of the density does not prevent the check, because it needs only the priors.
        model.AddLogDensity(-Square(x));
        Assert.Equal(2, model.CheckDerivatives(5, 1, Token).Comparisons.Count);
        var free = model.FreeParameter("free");
        model.AddLogDensity(-0.5 * free * free);
        Assert.Contains("'free'", Assert.Throws<InvalidOperationException>(() =>
            model.CheckDerivatives(5, 1, Token)).Message, StringComparison.Ordinal);
    }

    private static Expr Square(Expr x) => Custom("square", [x], x.Length,
        (inputs, result, _) => TensorPrimitives.Multiply(inputs[0], inputs[0], result),
        (inputs, _, slopes, derivatives, _) =>
        {
            for (var i = 0; i < slopes.Length; i++)
            {
                derivatives[0][i] += 2 * inputs[0][i] * slopes[i];
            }
        });

    // A share of a start value that remains after a time, written with expressions or as a function. The sampler enlarges a
    // difference in the last digit until the draws have nothing in common. The function therefore uses the arithmetic of
    // the expressions, and the draws must be equal.
    private static Model Decline(bool custom)
    {
        double[] times = [0.5, 1, 2, 3, 5, 8];
        var model = new Model();
        var start = model.Parameter("start", new Normal(10, 3));
        var loss = model.Parameter("loss", new Normal(0, 0.1));
        var noise = model.Parameter("noise", new HalfNormal(1));
        var level = custom
            ? Custom("decline", [start, loss], times.Length,
                (inputs, result, share) =>
                {
                    VectorKernels.Multiply(inputs[1], times, result);
                    VectorKernels.Subtract([1.0], result, share);
                    VectorKernels.Multiply(inputs[0], share, result);
                },
                (inputs, _, slopes, derivatives, share) =>
                {
                    VectorKernels.AccumulateProduct(derivatives[0], slopes, share);
                    TensorPrimitives.Multiply(slopes, -inputs[0][0], share);
                    VectorKernels.AccumulateProduct(derivatives[1], share, times);
                }, workspaceLength: times.Length)
            : start * (1 - (loss * Expr.Constant(times)));
        model.Deterministic("level", level);
        model.Observe("reading", new Normal(level, noise), [9.7, 9.1, 8.9, 7.6, 6.2, 3.8]);
        return model;
    }

    [Fact]
    public void AFunctionGivesTheResultsOfTheSameExpression()
    {
        var options = new NutsOptions(41) { Chains = 2, Warmup = 150, Draws = 100 };
        var results = Array.ConvertAll([false, true], custom =>
        {
            var model = Decline(custom);
            var fit = model.Sample(options, cancellationToken: Token);
            var sensitivity = model.Sensitivity(fit, cancellationToken: Token);
            var scores = model.LogLikelihood(fit, "reading", Token);
            return new double[][]
            {
                fit["start"].Draws(), fit["loss"].Draws(), fit["noise"].Draws(), fit["level"].Draws(3),
                model.PredictExpectedResponse(fit, Token)["reading"].Draws(2),
                model.Simulate(fit, 42, Token)["reading"].Draws(5),
                [scores.Loo(Token).Elpd],
                [.. sensitivity.Quantities.SelectMany(quantity => new[] { quantity.Prior, quantity.Likelihood })],
            };
        });

        // The sampler can keep its position, so some draws can repeat. The comparison still needs a chain that moves.
        Assert.InRange(results[0][0].Distinct().Count(), 150, 200);
        Assert.Equal(results[0], results[1]);
    }

    [Fact]
    public void TheNumberOfThreadsDoesNotChangeTheDraws()
    {
        var target = Decline(custom: true).Compile();
        var options = new NutsOptions(43) { Chains = 4, Warmup = 100, Draws = 50 };
        var one = target.Sample(options with { MaxDegreeOfParallelism = 1 }, cancellationToken: Token);
        var four = target.Sample(options with { MaxDegreeOfParallelism = 4 }, cancellationToken: Token);
        Assert.All(one.Quantities, quantity =>
            Assert.Equal(quantity.ByChain(), four.GetQuantity(quantity.Variable.Name, quantity.Element).ByChain()));
    }

    [Fact]
    public void ARepeatedEvaluationAllocatesNothing()
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Beta(1, 4));
        var offsets = model.Parameter("offsets", new Normal(0, 1), new Dimension("group", 4));
        model.Observe("births", new Binomial(Logistic(Intercept(rate, offsets) + offsets)),
            Response.Binomial([3, 1, 4, 1], [40, 30, 50, 10]));
        var target = model.Compile();
        double[] position = [-2, .. s_offsets];
        var gradient = new double[5];
        var workspace = new double[target.WorkspaceLength];
        var expected = target.Evaluate(position, gradient, workspace);
        var actual = 0.0;
        var before = AllocationCounter.Start();
        for (var i = 0; i < 20; i++)
        {
            actual = target.Evaluate(position, gradient, workspace);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void AValueOrDerivativeThatIsNotFiniteRejectsThePosition()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(Custom("root", [x], 1,
            (inputs, result, _) => result[0] = Math.Sqrt(inputs[0][0]),
            (_, result, slopes, derivatives, _) => derivatives[0][0] += slopes[0] / (2 * result[0])));
        var target = model.Compile();
        var gradient = new double[1];
        Assert.Equal(2, target.Evaluate([4], gradient));
        Assert.Equal(0.25, gradient[0]);

        // The root of -1 is NaN. The root of zero is finite, with an infinite derivative.
        foreach (var rejected in new[] { -1.0, 0 })
        {
            Assert.Equal(double.NegativeInfinity, target.Evaluate([rejected], gradient));
            Assert.True(double.IsNaN(gradient[0]));
        }
    }

    // The root of zero has an infinite derivative. For x < 0, Max passes it to the constant, so the gradient is finite.
    [Fact]
    public void ADerivativeThatIsNotFiniteRejectsThePositionWhenAnotherExpressionDropsIt()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        var root = Custom("root", [Max(x, 0), Expr.Constant([1, 2])], 1,
            (inputs, result, _) => result[0] = Math.Sqrt(inputs[0][0]),
            (_, result, slopes, derivatives, _) =>
            {
                derivatives[0][0] += slopes[0] / (2 * result[0]);

                // This input depends on no parameter, so the model never uses its derivative.
                derivatives[1][1] = double.NaN;
            });
        model.AddLogDensity(root - (x * x));
        var target = model.Compile();
        var gradient = new double[1];
        Assert.Equal(-14, target.Evaluate([4], gradient));
        Assert.Equal(-7.75, gradient[0]);
        Assert.Equal(double.NegativeInfinity, target.Evaluate([-1], gradient));
        Assert.True(double.IsNaN(gradient[0]));
    }

    [Fact]
    public void AnInputThatIsNotFiniteRejectsThePositionWithoutACall()
    {
        var calls = 0;
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(Custom("count", [Log(x)], 1,
            (inputs, result, _) =>
            {
                calls++;
                result[0] = inputs[0][0];
            },
            (_, _, slopes, derivatives, _) => derivatives[0][0] += slopes[0]));
        var target = model.Compile();
        var gradient = new double[1];
        Assert.Equal(double.NegativeInfinity, target.Evaluate([-1], gradient));
        Assert.Equal(0, calls);
        Assert.Equal(0, target.Evaluate([1], gradient));
        Assert.Equal(1, calls);
    }

    // A log-sum gives minus infinity no weight. The model cannot tell whether it comes from a log of zero or an overflow.
    [Theory]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void AResultThatIsNotFiniteIsNotLeftOutOfALogSum(double result)
    {
        var model = new Model();
        var x = model.Parameter("x", new Uniform(1, 2));
        var draws = model.SamplePrior(10, 1, Token);
        var term = Custom("term", [x], 1, (_, values, _) => values[0] = result, (_, _, _, _, _) => { });
        foreach (var total in new[] { LogAddExp(term, 0), LogSumExp(Concat(term, 0)), LogAddExp(-Exp(-term), 0) })
        {
            Assert.Throws<ArithmeticException>(() => model.Calculate(draws, "total", total, cancellationToken: Token));
        }

        model.AddLogDensity(LogAddExp(term, 0));
        Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([0], new double[1]));
    }

    [Fact]
    public void AFunctionThatSetsADerivativeKeepsTheOtherTerms()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        var doubled = Custom("double", [x], 1, (inputs, result, _) => result[0] = 2 * inputs[0][0],
            (_, _, slopes, derivatives, _) => derivatives[0][0] = 2 * slopes[0]);
        model.AddLogDensity((x * x) + doubled + (5 * x));
        var gradient = new double[1];
        Assert.Equal(30, model.Compile().Evaluate([3], gradient));
        Assert.Equal(13, gradient[0]);
    }

    [Fact]
    public void AFunctionStartsWithZerosAndKeepsItsWorkspaceForTheDerivatives()
    {
        var model = new Model();
        var x = model.FreeParameter("x", new Dimension("item", 3));
        var total = Custom("total", [x], 1,
            (inputs, result, space) =>
            {
                Assert.Equal(2, space.Length);
                space[1] += TensorPrimitives.Sum(inputs[0]);
                result[0] += space[1] * space[1];
            },
            (inputs, _, slopes, derivatives, space) => derivatives[0].Fill(2 * space[1] * slopes[0]),
            workspaceLength: 2);
        model.AddLogDensity(total);
        // This passes a workspace full of NaN.
        GraphTests.CheckGradient(model.Compile(), [1, -2, 0.5]);
    }

    [Fact]
    public void FunctionsCanUseEachOtherAndSeveralInputs()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1), new Dimension("item", 3));
        var y = model.Parameter("y", new Normal(0, 1));
        var inner = Square(x * y);
        var outer = Custom("weighted sum", [inner, y, x], 2,
            (inputs, result, _) =>
            {
                Assert.Equal(3, inputs.Count);
                result[0] = TensorPrimitives.Dot(inputs[0], inputs[2]);
                result[1] = TensorPrimitives.Sum(inputs[0]) * inputs[1][0];
            },
            (inputs, _, slopes, derivatives, _) =>
            {
                Assert.Equal(3, derivatives.Count);
                for (var i = 0; i < 3; i++)
                {
                    derivatives[0][i] += (slopes[0] * inputs[2][i]) + (slopes[1] * inputs[1][0]);
                    derivatives[2][i] += slopes[0] * inputs[0][i];
                }

                derivatives[1][0] += slopes[1] * TensorPrimitives.Sum(inputs[0]);
            });
        model.AddLogDensity(outer[0] - (0.5 * outer[1]));
        GraphTests.CheckGradient(model.Compile(), [0.4, -1.1, 0.7, 1.3]);
        Assert.True(model.CheckDerivatives(10, 5, Token).Passed);
    }

    [Fact]
    public void AnExceptionFromAFunctionReachesTheCaller()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        model.Observe("y", new Normal(Custom("fails", [x], 1, (_, _, _) => throw new NotSupportedException("mine"),
            (_, _, _, _, _) => { }), 1), [0.0]);
        var gradient = new double[1];
        Assert.Equal("mine", Assert.Throws<NotSupportedException>(() => model.Compile().Evaluate([0], gradient)).Message);
    }

    [Fact]
    public void InvalidArgumentsAreRefused()
    {
        static void values(FunctionInputs inputs, Span<double> result, Span<double> workspace) { }
        static void derivatives(FunctionInputs inputs, ReadOnlySpan<double> result, ReadOnlySpan<double> resultDerivatives,
            InputDerivatives inputDerivatives, Span<double> workspace)
        { }
        Assert.Throws<ArgumentException>(() => Custom(" ", [1], 1, values, derivatives));
        Assert.Throws<ArgumentException>(() => Custom("f", [], 1, values, derivatives));
        Assert.Throws<ArgumentException>(() => Custom("f", [null!], 1, values, derivatives));
        Assert.Throws<ArgumentException>(() => Custom("f", [new Model().FreeParameter("x"), new Model().FreeParameter("y")], 1,
            values, derivatives));
        Assert.Throws<ArgumentNullException>(() => Custom("f", null!, 1, values, derivatives));
        Assert.Throws<ArgumentNullException>(() => Custom("f", [1], 1, null!, derivatives));
        Assert.Throws<ArgumentNullException>(() => Custom("f", [1], 1, values, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => Custom("f", [1], 0, values, derivatives));
        Assert.Throws<ArgumentOutOfRangeException>(() => Custom("f", [1], 1, values, derivatives, -1));
    }

    [Fact]
    public void AWriteOutsideAnInputIsRefused()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        var y = model.FreeParameter("y");
        model.AddLogDensity(Custom("difference", [x, y], 1, (inputs, result, _) => result[0] = inputs[0][0] - inputs[1][0],
            (_, _, slopes, derivatives, _) => derivatives[0][1] -= slopes[0]));
        var gradient = new double[2];
        Assert.Throws<IndexOutOfRangeException>(() => model.Compile().Evaluate([1, 2], gradient));
    }

    [Fact]
    public void ReloadedDrawsAreComparedWithTheRecordedResults()
    {
        static Model Build(double factor, string name = "scaled", int length = 1)
        {
            var model = new Model();
            var x = model.Parameter("x", new Normal(0, 1));
            var scaled = Custom("scale", [x], length, (inputs, result, _) => result.Fill(factor * inputs[0][0]),
                (_, _, slopes, derivatives, _) => derivatives[0][0] += factor * TensorPrimitives.Sum(slopes));
            model.Deterministic(name, scaled);
            model.Outcome("next", new Normal(scaled, 1), length);
            return model;
        }

        var model = Build(2);
        var prior = model.SamplePrior(30, 7, Token);
        using var stream = new MemoryStream();
        prior.Save(stream);
        stream.Position = 0;
        var loaded = ParameterDraws.Load<PriorDraws>(stream);
        Assert.Equal(model.PredictExpectedResponse(prior, Token)["next"].Draws(),
            Build(2).PredictExpectedResponse(loaded, Token)["next"].Draws());

        var error = Assert.Throws<ArgumentException>(() => Build(2.001).Simulate(loaded, 8, Token));
        Assert.Contains("'scaled' depends on the function 'scale'", error.Message, StringComparison.Ordinal);

        // The file cannot show that these differ. The calculation has another name or length.
        Build(3, "other").Simulate(loaded, 8, Token);
        Build(3, length: 2).Simulate(loaded, 8, Token);
    }

    // The first value is far larger than the second, which the outcome uses.
    [Fact]
    public void ALargeValueDoesNotHideAChangeInAnotherValue()
    {
        static Model Build(double factor)
        {
            var model = new Model();
            var x = model.Parameter("x", new Normal(0, 1));
            var pair = Custom("pair", [x], 2, (inputs, result, _) => (result[0], result[1]) = (1e9, factor * inputs[0][0]),
                (_, _, slopes, derivatives, _) => derivatives[0][0] += factor * slopes[1]);
            model.Deterministic("pair", pair);
            model.Outcome("next", new Normal(pair[1], 1), 1);
            return model;
        }

        using var stream = new MemoryStream();
        Build(1).SamplePrior(30, 7, Token).Save(stream);
        stream.Position = 0;
        var loaded = ParameterDraws.Load<PriorDraws>(stream);
        Build(1).PredictExpectedResponse(loaded, Token);
        Assert.Throws<ArgumentException>(() => Build(1.001).PredictExpectedResponse(loaded, Token));
    }
}
