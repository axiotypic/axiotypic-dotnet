// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks predictors from the draws of a model against values worked out by hand and against the model.</summary>
public sealed class ToPredictorTests
{
    private static readonly PredictorOptions s_double = new() { UseDoublePrecision = true };

    // Rounding in the draws, whose scales are the exponentials of their logs.
    private const double Tolerance = 1e-14;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The new rows are x = 0.5 for b and x = -2 for a. The first two draws have the lines 0.5 + 2 x and -1 + x. The scales are 1
    // and 0.5 in the first draw, with a correlation of 0.6, and 2 and 1 in the second, with a correlation of -0.6. So T is
    // [1, 0; 0.3, 0.4] and then [2, 0; -0.6, 0.8]. The effects of a are (1, 0.5) in both draws, and those of b are (-1, 0.1) and
    // (2, -1.4). The third draw always has a weight of zero.
    [Theory]
    [InlineData("gaussian", false, GroupCoordinates.StandardNormal)]
    [InlineData("gaussian", true, GroupCoordinates.StandardNormal)]
    [InlineData("gaussian", true, GroupCoordinates.GroupMeans)]
    [InlineData("binomial", false, GroupCoordinates.StandardNormal)]
    [InlineData("binomial", true, GroupCoordinates.StandardNormal)]
    [InlineData("binomial", true, GroupCoordinates.GroupMeans)]
    [InlineData("poisson", false, GroupCoordinates.StandardNormal)]
    [InlineData("poisson", true, GroupCoordinates.StandardNormal)]
    [InlineData("poisson", true, GroupCoordinates.GroupMeans)]
    public void FixedDrawsGiveValuesWorkedOutByHand(string family, bool hasGroups, GroupCoordinates coordinates)
    {
        double[][] predictors = hasGroups ? [[0.55, 0.8], [-3.5, -3]] : [[1.5, -0.5], [-3.5, -3]];
        var (model, fit) = FixedDraws(family, hasGroups, coordinates);
        ReadOnlyDataFrame rows =
        [
            ReadOnlySeries.Create([0.5, -2], name: "x"), ReadOnlySeries.Create(["b", "a"], name: "g"),
            ReadOnlySeries.Create([4d, 1], name: "hours"), ReadOnlySeries.Create([1.5, -1], name: "shift"),
        ];
        foreach (var (first, second) in ((double, double)[])[(0.5, 0.5), (0.25, 0.75)])
        {
            var draws = fit.Reweight(draw => draw.Draw switch
            {
                0 => Math.Log(first),
                1 => Math.Log(second),
                _ => double.NegativeInfinity,
            }, smooth: false, Token);
            foreach (var options in (PredictorOptions?[])[null, s_double])
            {
                // One conversion to 4 bytes changes a number by at most a relative 6e-8, and no row has terms above 5.
                var tolerance = options is null ? 1e-6 : Tolerance;
                var predictor = model.Compile().ToPredictor(draws, "y", options, Token);
                Assert.Equal((PredictorSource.Posterior, 2, "score"), (predictor.Source, predictor.DrawCount, predictor.ResponseName));
                var means = predictor.Predict(rows);
                var inDraws = predictor.PredictDraws(rows);
                Assert.Equal([first, second], inDraws.Weights().Select(weight => Math.Round(weight, 12)));
                for (var row = 0; row < 2; row++)
                {
                    var expected = Array.ConvertAll(predictors[row], value => Mean(value, row));
                    Assert.Equal(expected[0], inDraws.Row(row)[0], tolerance * Math.Max(1, Math.Abs(expected[0])));
                    Assert.Equal(expected[1], inDraws.Row(row)[1], tolerance * Math.Max(1, Math.Abs(expected[1])));
                    var average = (first * expected[0]) + (second * expected[1]);
                    Assert.Equal(average, means[row], tolerance * Math.Max(1, Math.Abs(average)));
                }
            }
        }

        double Mean(double predictor, int row) => family switch
        {
            "gaussian" => predictor + (row == 0 ? 1.5 : -1),
            "binomial" => 1 / (1 + Math.Exp(-predictor)),
            _ => Math.Exp(predictor) * (row == 0 ? 4 : 1),
        };
    }

    [Fact]
    public void TheFileHoldsTheNumbersThatNewGroupsNeed()
    {
        foreach (var coordinates in Enum.GetValues<GroupCoordinates>())
        {
            var (model, fit) = FixedDraws("gaussian", hasGroups: true, coordinates);
            var predictor = model.Compile().ToPredictor(fit, "y", s_double, Token);
            var arrays = Parts(Save(predictor)).Arrays;
            Check([3, 2], [0.5, 2, -1, 1, 0, 0], arrays["coefficients"]);
            Check([3], [0.5, 2, 1], arrays["residualScale"]);
            Check([3, 3], [1, 0.3, 0.4, 2, -0.6, 0.8, 1, 0, 1], arrays["varying.0.factor"]);
            Check([3, 2, 2], [1, 0.5, -1, 0.1, 1, 0.5, 2, -1.4, 0, 0, 0, 0], arrays["varying.0.effects"]);
            Assert.Equal(4, arrays.Count);
        }

        static void Check(int[] shape, double[] expected, FileArray array)
        {
            Assert.Equal("F64", array.Type);
            Assert.Equal(shape, array.Shape);
            var actual = Doubles(array);
            Assert.Equal(expected.Length, actual.Length);
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i], actual[i], Tolerance);
            }
        }
    }

    // A limit in a prior changes how the sampler stores a value, and the predictor needs the value itself.
    [Theory]
    [InlineData("gaussian", false)]
    [InlineData("gaussian", true)]
    [InlineData("binomial", false)]
    [InlineData("binomial", true)]
    [InlineData("poisson", false)]
    [InlineData("poisson", true)]
    public void AFittedModelAndItsPredictorAgreeForNewRowsOfKnownGroups(string family, bool hasLimits)
    {
        double[] x = [0.37, -1.9, 2.6, 0];
        string[] keys = ["b", "a", "b", "a"];
        ReadOnlyDataFrame inputs = [ReadOnlySeries.Create(x, name: "x")];
        var spec = Spec(family, hasGroups: true);
        var (model, beta, effects, deviation) = Declare(spec, GroupCoordinates.StandardNormal, hasLimits);
        var rows = spec.Design.Schema.Transform(inputs);
        var block = spec.Varying[0];
        var groups = ((GroupIndex<string>)block.Groups).Map(keys);
        var mapped = effects!.ForRows(block.Design.Schema.Transform(inputs), groups);
        var hours = ReadOnlySeries.Create([1.5, 2, 0.25, 40], name: "hours");
        var shift = ReadOnlySeries.Create([1.5, -2, 0.25, 0], name: "shift");
        var offset = family switch
        {
            "gaussian" => Offset.Fixed(shift),
            "poisson" => Offset.LogExposure(hours),
            _ => null,
        };
        model.Outcome("next", spec, rows, beta, offset, trials: family == "binomial" ? [1, 1, 1, 1] : default,
            standardDeviation: deviation, varying: [mapped]);
        var fit = Fit(model);
        var expected = model.PredictExpectedResponse(fit, Token)["next"];

        var predictor = model.Compile().ToPredictor(fit, "y", s_double, Token);
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create(x, name: "x"), ReadOnlySeries.Create(keys, name: "g"), hours, shift];
        var draws = predictor.PredictDraws(frame);
        var means = predictor.Predict(frame);
        for (var row = 0; row < x.Length; row++)
        {
            var values = expected.Draws(row);
            Assert.Equal(40, values.Length);
            for (var i = 0; i < values.Length; i++)
            {
                Assert.Equal(values[i], draws.Row(row)[i], 1e-12 * Math.Max(1, Math.Abs(values[i])));
            }

            Assert.Equal(expected.Summary(row, 0.9, Token).Mean, means[row], 1e-12 * Math.Max(1, Math.Abs(means[row])));
        }
    }

    // With weights, one draw in ten has a weight of zero and the others differ.
    [Theory]
    [InlineData("gaussian", false)]
    [InlineData("gaussian", true)]
    [InlineData("binomial", false)]
    [InlineData("binomial", true)]
    [InlineData("poisson", false)]
    [InlineData("poisson", true)]
    public void IntervalsHaveTheBitsOfVariableDraws(string family, bool hasWeights)
    {
        var spec = Spec(family, hasGroups: true);
        var (model, _, _, _) = Declare(spec, GroupCoordinates.StandardNormal);
        var posterior = Fit(model);
        ParameterDraws fit = !hasWeights ? posterior : posterior.Reweight(
            draw => draw.Draw % 10 == 3 ? double.NegativeInfinity : Math.Sin(draw.Draw + (20 * draw.Chain)), smooth: false, Token);

        var predictor = model.Compile().ToPredictor(fit, "y", s_double, Token);
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create([0.37, double.NaN, 2.6, 0], name: "x"), ReadOnlySeries.Create(["b", "a", "b", "a"], name: "g"),
            ReadOnlySeries.Create([1.5, 2, 0.25, 40], name: "hours"), ReadOnlySeries.Create([1.5, -2, 0.25, 0], name: "shift"),
        ];
        foreach (var source in new[] { predictor, ReadBack(predictor) })
        {
            foreach (var scale in new[] { predictor.DefaultScale, PredictionScale.LinearPredictor })
            {
                var draws = source.PredictDraws(frame, scale);
                var means = source.Predict(frame, scale);
                foreach (var level in new[] { 0.9, 0.5, 0.01, 0.999 })
                {
                    var intervals = source.PredictIntervals(frame, level, new PredictionOptions { Scale = scale });
                    Assert.Equal((4, level, scale, IntervalKind.Credible),
                        (intervals.RowCount, intervals.Level, intervals.Scale, intervals.Kind));
                    for (var row = 0; row < 4; row++)
                    {
                        if (row == 1)
                        {
                            Assert.True(double.IsNaN(intervals.Means[row]) && double.IsNaN(intervals.Lower[row]) && double.IsNaN(intervals.Upper[row]));
                            continue;
                        }

                        var variable = Variable(draws.Row(row), hasWeights ? draws.Weights() : null);
                        var tail = (1 - level) / 2;
                        Assert.Equal(BitConverter.DoubleToInt64Bits(means[row]), BitConverter.DoubleToInt64Bits(intervals.Means[row]));
                        CheckBits(variable.Quantile(tail), intervals.Lower[row]);
                        CheckBits(variable.Quantile(1 - tail), intervals.Upper[row]);
                    }
                }
            }
        }

        static VariableDraws Variable(ReadOnlySpan<double> values, double[]? weights)
        {
            var draws = new VariableDraws(1, values.Length, "mean", 1, null, null, true);
            for (var draw = 0; draw < values.Length; draw++)
            {
                draws.Store(0, draw, values.Slice(draw, 1), ParameterTransform.Identity);
            }

            return draws.WithEstimation(weights, RowOrder.Steps);
        }
    }

    // At x = 0 the linear predictor is the intercept itself, so its quantiles come straight from the fit, zero weights included.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnInterceptHasTheQuantilesOfItsParameter(bool hasWeights)
    {
        var (model, posterior) = InterceptModel([0.3, -1.1, 2.7, 0.9, 1.4, -0.2, 0.1]);
        ParameterDraws fit = !hasWeights ? posterior
            : posterior.Reweight(draw => draw.Draw == 2 ? double.NegativeInfinity : 0.3 * draw.Draw, smooth: false, Token);

        ReadOnlyDataFrame row = [ReadOnlySeries.Create([0d], name: "x")];
        var intervals = model.Compile().ToPredictor(fit, "y", s_double, Token).PredictIntervals(row, 0.8);
        CheckBits(fit["beta"].Quantile((1 - 0.8) / 2, 0), intervals.Lower[0]);
        CheckBits(fit["beta"].Quantile(1 - ((1 - 0.8) / 2), 0), intervals.Upper[0]);
    }

    // Draws with weights follow another rule than draws without, even if the weights are equal. The predictor leaves out draws
    // with a weight of zero, so the rest can have equal weights too. The last case keeps one draw.
    [Theory]
    [InlineData(4, 0, 2)]
    [InlineData(3, 0, 2)]
    [InlineData(2, 0, 1)]
    [InlineData(1, 0, 0)]
    public void EqualWeightsFollowTheRuleForWeights(int kept, double lower, double upper)
    {
        var (model, fit) = InterceptModel([0, 1, 2, 3]);
        var equal = fit.Reweight(draw => draw.Draw < kept ? 0 : double.NegativeInfinity, smooth: false, Token);
        ReadOnlyDataFrame row = [ReadOnlySeries.Create([0d], name: "x")];
        var predictor = model.Compile().ToPredictor(equal, "y", s_double, Token);
        Assert.Equal(kept, predictor.DrawCount);
        foreach (var source in new[] { predictor, ReadBack(predictor) })
        {
            var intervals = source.PredictIntervals(row, 0.5);
            Assert.Equal((lower, upper), (intervals.Lower[0], intervals.Upper[0]));
            CheckBits(equal["beta"].Quantile(0.25, 0), intervals.Lower[0]);
            CheckBits(equal["beta"].Quantile(0.75, 0), intervals.Upper[0]);
            CheckBits(equal["beta"].Mean(0), intervals.Means[0]);
        }

        // Without weights, the limits lie between two draws.
        var plain = model.Compile().ToPredictor(fit, "y", s_double, Token).PredictIntervals(row, 0.5);
        Assert.Equal((0.75, 2.25), (plain.Lower[0], plain.Upper[0]));
    }

    private static void CheckBits(double expected, double actual) =>
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(actual));

    [Fact]
    public void SwappedRolesFailTheCheck()
    {
        // One block has the intercepts of the groups and the other has the slopes, so their effects have the same shape. So do the
        // two sets of coefficients.
        var x = Series.Create([0d, 1, 2, 3], name: "x");
        var keys = Keys("g", "a", "b", "a", "b");
        var spec = Gaussian(Series.Create([1d, 2, 4, 3], name: "score")).On(Intercept + x + Varying(Intercept, keys) + Varying(Effect(x), keys));
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var other = model.Coefficients("other", spec.Design.Schema, new Normal(0, 1));
        var intercepts = model.GroupEffects("intercepts", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        var slopes = model.GroupEffects("slopes", spec.Varying[1], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        model.Observe("y", spec, beta, 1, varying: [intercepts, slopes]);
        var fit = Fit(model);
        var right = model.LastObservation.Regression!;
        var compiled = model.Compile();
        foreach (var options in (PredictorOptions[])[new(), s_double])
        {
            Assert.Equal(40, compiled.ToPredictor(fit, right, options, Token).DrawCount);
            Fails("The linear predictor of training row ", Parts(other, [intercepts, slopes]));
            Fails("The linear predictor of training row ", Parts(beta, [Swap(intercepts, slopes, slopes), Swap(slopes, intercepts, intercepts)]));
            // Here the effects are right, and only the numbers for new groups are wrong.
            Fails("The effect of column 0 for group ", Parts(beta, [Swap(intercepts, intercepts, slopes), slopes]));

            void Fails(string expected, RegressionParts parts)
            {
                var error = Assert.Throws<InvalidOperationException>(() => compiled.ToPredictor(fit, parts, options, Token));
                Assert.StartsWith("The predictor does not agree with the model. " + expected, error.Message, StringComparison.Ordinal);
                Assert.Contains(options.UseDoublePrecision ? "a fault in the library" : "PredictorOptions.UseDoublePrecision", error.Message,
                    StringComparison.Ordinal);
            }
        }

        RegressionParts Parts(CoefficientExpr coefficients, GroupEffect[] varying) =>
            new(spec, coefficients, varying, 1, null, right.Predictor);

        // The rows of one block, the effects of a second and the scale of a third.
        static GroupEffect Swap(GroupEffect rows, GroupEffect effects, GroupEffect scale) =>
            new(rows.Block, rows.Design, rows.Groups, effects.Effects, effects.Standard.ToArray(), [scale.Factor(0, 0)!], null);
    }

    [Fact]
    public void AnUncenteredPredictorNeedsDoublePrecision()
    {
        // Near x = 2,000,000 the terms are about 2,000,000 and their sum is about 1. Four bytes keep steps of 0.125 there.
        var x = Series.Create([2e6, 2e6 + 1, 2e6 + 2], name: "x");
        var spec = Gaussian(Series.Create([1d, 2, 3], name: "score")).On(Intercept + x);
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        model.Observe("y", spec, beta, 1);
        var fit = Fit(model);
        for (var draw = 0; draw < 40; draw++)
        {
            var slope = 1 + (0.001 * draw);
            Set(fit, "beta", draw / 20, draw % 20, (0.01 * draw) - (2e6 * slope), slope);
        }

        var error = Assert.Throws<InvalidOperationException>(() => model.Compile().ToPredictor(fit, "y", cancellationToken: Token));
        Assert.Contains("Center each predictor", error.Message, StringComparison.Ordinal);
        Assert.Contains("PredictorOptions.UseDoublePrecision", error.Message, StringComparison.Ordinal);
        Assert.Equal(40, model.Compile().ToPredictor(fit, "y", s_double, Token).DrawCount);
    }

    // The values 0 and 2 with weights of 1 and 3 have a mean of 1.5 and a variance of (2.25 + 3 * 0.25) / 4 = 0.75. The square root
    // is 0.866025, so the limit is 0.000866025.
    [Theory]
    [InlineData(0, 2, 0.000866, true)]
    [InlineData(0, 2, 0.000867, false)]
    [InlineData(0, 2, double.NaN, false)]
    // The same value in both draws has no spread, so the limit is 0.000002. The size of the terms does not matter.
    [InlineData(2, 2, 0.0000019, true)]
    [InlineData(2, 2, 0.0000021, false)]
    public void TheLimitComesFromTheSpreadOrTheSizeOfTheValue(double first, double second, double difference, bool isAllowed)
    {
        var agreement = new DrawAgreement(1);
        agreement.Start(0, 1);
        Assert.False(agreement.Compare(0, first, first));
        agreement.Start(1, 3);
        Assert.True(agreement.Compare(0, second, second + difference));
        agreement.SetSize(0, 50);
        var failure = agreement.FindFailure();
        Assert.Equal(isAllowed, failure is null);
        Assert.Equal(isAllowed ? null : 1, failure?.Draw);
    }

    // Column 0 has the values 1 and 300 without a spread, and column 1 has 0.001 and 0.002. The limits are 3e-4 and 2e-9.
    [Theory]
    [InlineData(0, 0.00029, true)]
    [InlineData(0, 0.00031, false)]
    [InlineData(1, 1.9e-9, true)]
    [InlineData(1, 2.1e-9, false)]
    public void EachColumnHasALimitOfItsOwn(int index, double difference, bool isAllowed)
    {
        double[] values = [1, 0.001, 300, 0.002];
        var agreement = new DrawAgreement(values.Length, columns: 2);
        agreement.Start(0, 1);
        for (var i = 0; i < values.Length; i++)
        {
            Assert.Equal(i == index, agreement.Compare(i, values[i], i == index ? values[i] + difference : values[i]));
            agreement.SetSize(i, values[i]);
        }

        Assert.Equal(isAllowed ? null : index, agreement.FindFailure()?.Index);
    }

    // The value 10 has the weight e^-50 and the value 0.1 has the rest. The standard deviation is 9.9 e^-25 = 1.3749e-10.
    [Theory]
    [InlineData(1.3e-13, true)]
    [InlineData(1.5e-13, false)]
    public void ADrawWithATinyWeightAddsToTheSpreadInAnyOrder(double difference, bool isAllowed)
    {
        (double Value, double Weight)[] draws = [(10, Math.Exp(-50)), (0.1, 1)];
        foreach (var order in ((double Value, double Weight)[][])[draws, [draws[1], draws[0]]])
        {
            var agreement = new DrawAgreement(1);
            for (var draw = 0; draw < order.Length; draw++)
            {
                var (value, weight) = order[draw];
                agreement.Start(draw, weight);
                if (agreement.Compare(0, value, value == 0.1 ? value + difference : value))
                {
                    agreement.SetSize(0, value);
                }
            }

            Assert.Equal(isAllowed, agreement.FindFailure() is null);
        }
    }

    [Theory]
    [InlineData(new[] { 10, 0.1, 0 }, new[] { -50, 0, double.NegativeInfinity })]
    [InlineData(new[] { 0.1, 10, 0 }, new[] { 0, -50, double.NegativeInfinity })]
    public void OneDrawCanCarryMostOfTheWeight(double[] intercepts, double[] logWeights)
    {
        ArgumentNullException.ThrowIfNull(intercepts);
        var (model, fit) = InterceptModel(intercepts);
        var draws = fit.Reweight(draw => logWeights[draw.Draw], smooth: false, Token);
        var predictor = model.Compile().ToPredictor(draws, "y", s_double, Token);
        ReadOnlyDataFrame row = [ReadOnlySeries.Create([0d], name: "x")];
        Assert.Equal(intercepts[..2], predictor.PredictDraws(row).Row(0).ToArray());
    }

    // The log odds of the first row are about 1, but its two terms are 100 million each. Numbers of 4 bytes give 0.
    [Theory]
    [InlineData(0.0001)]
    [InlineData(0)]
    public void TermsThatCancelNeedDoublePrecisionEvenWithLittleSpread(double step)
    {
        var x = Series.Create([1e8, 1e8 + 1, 1e8 + 2, 1e8 + 3], name: "x");
        var spec = Binomial(Series.Create([1, 2, 4, 3], name: "score"), 5).On(Intercept + x);
        var (model, fit) = CoefficientModel(spec, [.. Enumerable.Range(0, 3).Select(d => new[] { 1e8 + 1 + (d * step), -1 })]);
        var error = Assert.Throws<InvalidOperationException>(() => model.Compile().ToPredictor(fit, "y", cancellationToken: Token));
        Assert.Contains("PredictorOptions.UseDoublePrecision", error.Message, StringComparison.Ordinal);
        var predictor = model.Compile().ToPredictor(fit, "y", s_double, Token);
        ReadOnlyDataFrame row = [ReadOnlySeries.Create([1e8], name: "x")];
        Assert.Equal(1 / (1 + Math.Exp(-1)), predictor.PredictDraws(row).Row(0)[0], 1e-12);
    }

    // After a reload, the library cannot see that the standard deviation has another formula.
    [Fact]
    public void AStandardDeviationMustBePositiveInEveryDraw()
    {
        var spec = Gaussian(Series.Create([1d, 2, 4, 3], name: "score")).On(Intercept + Series.Create([0d, 1, 2, 3], name: "x"));
        var draws = Reload(Fit(Declare(sigma => sigma)));
        Assert.Equal(40, Declare(sigma => sigma).Compile().ToPredictor(draws, "y", cancellationToken: Token).DrawCount);
        foreach (var change in (Func<Expr, Expr>[])[sigma => -sigma, sigma => 0 * sigma])
        {
            var error = Assert.Throws<ArithmeticException>(() =>
                Declare(change).Compile().ToPredictor(draws, "y", cancellationToken: Token));
            Assert.StartsWith("The standard deviation is not positive at chain 0, draw 0.", error.Message, StringComparison.Ordinal);
        }

        Model Declare(Func<Expr, Expr> deviation)
        {
            var model = new Model();
            var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
            model.Observe("y", spec, beta, deviation(model.Parameter("sigma", new HalfNormal(1))));
            return model;
        }
    }

    [Fact]
    public void OneDrawHasNoSpreadButMakesAFile()
    {
        // Four bytes cannot hold 0.3 or 0.1 exactly, so the two calculations differ.
        var (model, fit) = FixedDraws("gaussian", hasGroups: true, GroupCoordinates.StandardNormal);
        var draws = fit.Reweight(draw => draw.Draw == 0 ? 0 : double.NegativeInfinity, smooth: false, Token);
        var predictor = model.Compile().ToPredictor(draws, "y", cancellationToken: Token);
        Assert.Equal(1, predictor.DrawCount);
        ReadOnlyDataFrame row =
        [
            ReadOnlySeries.Create([0.5], name: "x"), ReadOnlySeries.Create(["b"], name: "g"), ReadOnlySeries.Create([0d], name: "shift"),
        ];
        Assert.Equal(0.55, Assert.Single(predictor.Predict(row)), 1e-7);
        Assert.Equal([1], predictor.PredictDraws(row).Weights());
    }

    [Fact]
    public void TheCheckReachesTheLastOfManyRows()
    {
        // Only the last of 2,501 rows has x = 1, so only that row shows the slope.
        var x = new double[2501];
        x[^1] = 1;
        var spec = Gaussian(Series.Create(new double[x.Length], name: "score")).On(Intercept + Series.Create(x, name: "x"));
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var other = model.Coefficients("other", spec.Design.Schema, new Normal(0, 1));
        model.Observe("y", spec, beta, 1);
        var fit = Fit(model);
        for (var draw = 0; draw < 40; draw++)
        {
            Set(fit, "other", draw / 20, draw % 20, fit["beta"].Draws(0)[draw], 2);
        }

        var right = model.LastObservation.Regression!;
        Assert.Equal(40, model.Compile().ToPredictor(fit, right, new(), Token).DrawCount);
        var swapped = new RegressionParts(spec, other, [], 1, null, right.Predictor);
        var error = Assert.Throws<InvalidOperationException>(() => model.Compile().ToPredictor(fit, swapped, new(), Token));
        Assert.Contains("training row 2500 ", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ResponsesThatAPredictorCannotHoldAreRefused()
    {
        var spec = Spec("gaussian", hasGroups: false);
        Refuses("The Gaussian standard deviation can differ between rows.",
            (model, beta) => model.Observe("y", spec, beta, model.Parameter("sigma", new HalfNormal(1), new Dimension("row", 4))));
        Refuses("The response has an additional predictor.",
            (model, beta) => model.Observe("y", spec, beta, 1, additionalPredictor: model.Parameter("extra", new Normal(0, 1))));
        Refuses("The response 'y' has a distribution or log likelihoods of its own.",
            (model, beta) => model.Observe("y", new Normal(Functions.Dot(spec.Design, beta), 1), [1d, 2, 4, 3]));
        Refuses("The response 'y' has a distribution or log likelihoods of its own.", (model, beta) =>
            model.ObserveLogLikelihoods("y", -Functions.Dot(spec.Design, beta) * Functions.Dot(spec.Design, beta), LikelihoodKind.Density, [1d, 2, 4, 3]));
        Refuses("The response 'y' has a distribution or log likelihoods of its own.",
            (model, beta) => model.Observe("y", new Normal(Functions.Dot(spec.Design, beta), 1),
                [ValueRange.Exactly(1), ValueRange.Below(2), ValueRange.Above(4), new ValueRange(2, 3)]));
        Refuses("The response 'y' has a distribution or log likelihoods of its own.",
            (model, beta) => model.Observe("y", new Truncated(new Normal(Functions.Dot(spec.Design, beta), 1), lower: 0), [1d, 2, 4, 3]));

        void Refuses(string expected, Action<Model, CoefficientExpr> observe)
        {
            var model = new Model();
            observe(model, model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1)));
            var fit = Fit(model);
            var error = Assert.Throws<NotSupportedException>(() => model.Compile().ToPredictor(fit, "y", cancellationToken: Token));
            Assert.StartsWith(expected, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DrawsThatDidNotComeFromAFitAreRefused()
    {
        var (model, _) = FixedDraws("binomial", hasGroups: true, GroupCoordinates.StandardNormal);
        var prior = model.SamplePrior(10, 3, Token);
        Refuses("The draws come from the prior.", prior);
        Refuses("The draws come from the prior.", Reload(prior));
        Refuses("The draws began as draws from the prior,", prior.Reweight(draw => 0.1 * draw.Draw, cancellationToken: Token));
        Refuses("The draws are imported from another program.", NetMCImportTests.Import("original"));
        Refuses("The draws are imported from another program.",
            NetMCImportTests.Import("original").Reweight(draw => 0.1 * draw.Draw, cancellationToken: Token));

        void Refuses(string expected, ParameterDraws draws)
        {
            var error = Assert.Throws<NotSupportedException>(() => model.Compile().ToPredictor(draws, "y", cancellationToken: Token));
            Assert.StartsWith(expected, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void WrongArgumentsAreRefused()
    {
        var (model, fit) = FixedDraws("poisson", hasGroups: true, GroupCoordinates.StandardNormal);
        Assert.Throws<ArgumentNullException>("draws", () => model.Compile().ToPredictor(null!, "y", cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("response", () => model.Compile().ToPredictor(fit, null!, cancellationToken: Token));
        Refuses("No observed response named 'score'.", fit, "score");
        Refuses("The draws omit 'g.slope.z'.", fit.Keep("beta", "g.intercept.z", "g.intercept.scale", "g.slope.scale", "g.correlation.logits"));

        // Another model of the same form, and this one with more evidence.
        Refuses("Use draws of 'beta' from this model.", FixedDraws("poisson", hasGroups: true, GroupCoordinates.StandardNormal).Fit);
        RefusesOptions("The model has no offset", FixedDraws("binomial", false, default), new() { OffsetColumn = Col.Named<double>("hours") });
        RefusesOptions("Only a binomial model has trials.", (model, fit), new() { TrialsColumn = Col.Named<int>("n") });
        RefusesOptions("OffsetColumn needs a numeric type, and not String.", (model, fit), new() { OffsetColumn = Col.Named<string>("hours") });
        RefusesOptions("Duplicate input 'x'.", (model, fit), new() { ResponseName = "x" });
        RefusesOptions("The value cannot be an empty string", (model, fit), new() { ResponseName = " " });
        model.Observe("more", new Normal(model.Parameter("later", new Normal(0, 1)), 1), [0.5]);
        Refuses("Use draws of 'later' from this model.", fit);

        void Refuses(string expected, ParameterDraws draws, string response = "y") =>
            AssertRefuses(expected, () => model.Compile().ToPredictor(draws, response, cancellationToken: Token));

        static void AssertRefuses(string expected, Func<object> make) =>
            Assert.StartsWith(expected, Assert.ThrowsAny<ArgumentException>(make).Message, StringComparison.Ordinal);

        static void RefusesOptions(string expected, (Model Model, Posterior Fit) source, PredictorOptions options) =>
            AssertRefuses(expected, () => source.Model.Compile().ToPredictor(source.Fit, "y", options, Token));
    }

    [Fact]
    public void OptionsNameColumnsAndLabelTheFile()
    {
        var (model, fit) = FixedDraws("poisson", hasGroups: false, default);
        var label = new PredictorLabel { Name = "visit rate" };
        var predictor = model.Compile().ToPredictor(fit, "y", new() { OffsetColumn = Col.Named<int>("minutes"), ResponseName = "visits", Label = label },
            Token);
        Assert.Equal([("x", typeof(double)), ("minutes", typeof(int))], predictor.Inputs.Select(input => (input.Name, input.ItemType)));
        Assert.Equal(("visits", "visit rate"), (predictor.ResponseName, predictor.Label?.Name));
        Assert.Equal([("x", PredictorInputRoles.Predictor), ("hours", PredictorInputRoles.Exposure)],
            model.Compile().ToPredictor(fit, "y", cancellationToken: Token).Inputs.Select(input => (input.Name, input.Roles)));

        // Trials keep the name and type of their column.
        var binomial = FixedDraws("binomial", hasGroups: false, default);
        Assert.Contains(binomial.Model.Compile().ToPredictor(binomial.Fit, "y", cancellationToken: Token).Inputs,
            input => (input.Name, input.ItemType, input.Roles) == ("trials", typeof(int), PredictorInputRoles.Trials));
    }

    [Fact]
    public void TheChecksDescribeTheSamplingOfTheNumbersInTheFile()
    {
        var spec = Spec("gaussian", hasGroups: false);
        var (model, _, _, _) = Declare(spec, default);
        model.Parameter("elsewhere", new Normal(0, 1));
        var fit = Fit(model);
        var rows = fit.Summary(Token)
            .Where(row => row.Name == "sigma" || row.Name.StartsWith("beta", StringComparison.Ordinal)).ToArray();
        Assert.Equal(3, rows.Length);
        var checks = Checks(fit);
        Assert.Equal(rows.Max(row => row.RankNormalizedRHat), checks.RankNormalizedRHat);
        Assert.Equal(rows.Min(row => row.BulkEffectiveSampleSize), checks.BulkEffectiveSampleSize);
        Assert.Equal(rows.Min(row => row.TailEffectiveSampleSize), checks.TailEffectiveSampleSize);
        Assert.Equal((fit.Sampler!.Divergences, true), (checks.Divergences, checks.IsModelProved));

        // Weights leave no diagnostic of the chains. A selection across chains leaves none either.
        var weighted = fit.Reweight(draw => 0.1 * draw.Draw, cancellationToken: Token);
        foreach (var draws in (ParameterDraws[])[weighted, weighted.Resample(cancellationToken: Token)])
        {
            checks = Checks(draws);
            Assert.Equal((null, null, null, true), (checks.RankNormalizedRHat, checks.BulkEffectiveSampleSize, checks.TailEffectiveSampleSize,
                checks.IsModelProved));
        }

        PosteriorChecks Checks(ParameterDraws draws) =>
            ReadBack(model.Compile().ToPredictor(draws, "y", cancellationToken: Token)).PosteriorChecks!;
    }

    [Fact]
    public void ReloadedDrawsGiveTheSamePredictorButDoNotProveTheModel()
    {
        var model = Hierarchical().Model;
        var fit = Fit(model);
        var weighted = fit.Reweight(draw => 0.1 * draw.Draw, cancellationToken: Token);
        ReadOnlyDataFrame rows = [ReadOnlySeries.Create([0.5, -2], name: "age"), ReadOnlySeries.Create(["B", "C"], name: "school")];
        foreach (var draws in (ParameterDraws[])[fit, weighted, weighted.Resample(cancellationToken: Token)])
        {
            var original = model.Compile().ToPredictor(draws, "successes", cancellationToken: Token);
            var again = Hierarchical().Model.Compile().ToPredictor(Reload(draws), "successes", cancellationToken: Token);
            Assert.Equal((true, false), (original.PosteriorChecks!.IsModelProved, again.PosteriorChecks!.IsModelProved));
            Assert.Equal(original.Predict(rows), again.Predict(rows));
            Assert.Equal(original.Predict(rows), ReadBack(original).Predict(rows));
            Assert.Equal(original.PosteriorChecks.RankNormalizedRHat, again.PosteriorChecks.RankNormalizedRHat);
        }
    }

    [Fact]
    public void ADiagonalBlockAndASecondGroupingMakeAFile()
    {
        var x = Series.Create([0d, 1, 2, 3, 4, 5], name: "x");
        var g = Keys("g", "a", "b", "c", "a", "b", "c");
        var h = Keys("h", 7, 8, 7, 8, 7, 8);
        var spec = Gaussian(Series.Create([1d, 2, 4, 3, 5, 9], name: "score")).On(Intercept + x + (Intercept | h));
        spec = spec.WithVarying(GroupIndex.Create(g), new DesignMatrixBuilder().Intercept().Continuous(x).Build(), Covariance.Diagonal);
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var byH = model.GroupEffects("h", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        var byG = model.GroupEffects("g", spec.Varying[1], GaussianGroupPrior.Diagonal(new HalfNormal(1), new HalfNormal(1)), beta,
            GroupCoordinates.GroupMeans);
        model.Observe("y", spec, beta, model.Parameter("sigma", new HalfNormal(1)), varying: [byH, byG]);
        var fit = Fit(model);
        var predictor = ReadBack(model.Compile().ToPredictor(fit, "y", s_double, Token));
        ReadOnlyDataFrame rows =
        [
            ReadOnlySeries.Create([1.5], name: "x"), ReadOnlySeries.Create(["c"], name: "g"), ReadOnlySeries.Create([8], name: "h"),
        ];
        var draws = predictor.PredictDraws(rows).Row(0).ToArray();
        for (var i = 0; i < draws.Length; i++)
        {
            var intercept = fit["beta"].Draws(0)[i] + fit["h.intercept.effect"].Draws(1)[i] + fit["g.intercept.effect"].Draws(2)[i];
            var slope = fit["beta"].Draws(1)[i] + fit["g.slope.effect"].Draws(2)[i];
            Assert.Equal(intercept + (1.5 * slope), draws[i], 1e-13);
        }

        // The lower triangle of each draw has three numbers, and the one in the middle is off the diagonal.
        var factor = Doubles(Parts(Save(predictor)).Arrays["varying.1.factor"]);
        Assert.Equal(120, factor.Length);
        for (var draw = 0; draw < 40; draw++)
        {
            Assert.True(factor[3 * draw] > 0 && factor[(3 * draw) + 1] == 0 && factor[(3 * draw) + 2] > 0);
        }
    }

    [Fact]
    public void TheFileHasNoTrainingValue()
    {
        // Each value has digits that no other number in the file has by chance.
        double[] x = [0.7318281828, -1.4142135623, 2.2360679774, 1.6180339887];
        double[] y = [3.1415926535, 2.7182818284, 4.6692016091, 1.2020569031];
        var key = Keys("g", "first key", "second key", "first key", "second key");
        var spec = Gaussian(Series.Create(y, name: "score")).On(Intercept + Series.Create(x, name: "x") + (Intercept | key));
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var effects = model.GroupEffects("g", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        model.Observe("y", spec, beta, model.Parameter("sigma", new HalfNormal(1)), varying: [effects]);
        var fit = Fit(model);
        foreach (var options in (PredictorOptions[])[new(), s_double])
        {
            var bytes = Save(model.Compile().ToPredictor(fit, "y", options, Token));
            using var stream = new MemoryStream(bytes);
            Assert.Equal(SavedTrainingData.None, SavedFileInfo.Read(stream).TrainingData);
            foreach (var value in (double[])[.. x, .. y])
            {
                Assert.Equal(-1, bytes.AsSpan().IndexOf(BitConverter.GetBytes(value)));
                Assert.Equal(-1, bytes.AsSpan().IndexOf(BitConverter.GetBytes((float)value)));
            }

            // The names and the keys of the groups are there, as the guide says.
            var text = Encoding.UTF8.GetString(bytes);
            Assert.Contains("\"first key\"", text, StringComparison.Ordinal);
            Assert.Contains("\"score\"", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnExportCanStop()
    {
        var (model, fit) = FixedDraws("gaussian", hasGroups: true, default);
        Assert.ThrowsAny<OperationCanceledException>(() => model.Compile().ToPredictor(fit, "y", cancellationToken: new(canceled: true)));
    }

    private static Series<T> Keys<T>(string name, params T[] keys) where T : IEquatable<T> =>
        Series.Create(keys, name: name, categories: new CategorySet<T>(keys.Distinct()));

    private static RegressionSpec Spec(string family, bool hasGroups)
    {
        var x = Series.Create([0d, 1, 2, 3], name: "x");
        var g = Keys("g", "a", "b", "a", "b");
        var line = Intercept + x;
        var terms = hasGroups ? line + (line | g) : line;
        return family switch
        {
            "gaussian" => Gaussian(Series.Create([1d, 2, 4, 3], name: "score"))
                .On(terms, offset: Offset.Fixed(Series.Create([0.5, 0, 1, 2], name: "shift"))),
            "binomial" => Binomial(Series.Create([1, 2, 4, 3], name: "score"), Series.Create([5, 5, 6, 7], name: "trials")).On(terms),
            _ => Poisson(Series.Create([1, 2, 4, 3], name: "score"))
                .On(terms, offset: Offset.LogExposure(Series.Create([1d, 2, 1, 3], name: "hours"))),
        };
    }

    private static (Model Model, CoefficientExpr Beta, GroupEffect? Effects, Expr? Deviation) Declare(RegressionSpec spec,
        GroupCoordinates coordinates, bool hasLimits = false)
    {
        // The limits are above, below and on both sides, because the sampler stores each of these in its own way.
        var standard = new Normal(0, 1);
        RealDistribution line = hasLimits ? new Truncated(standard, upper: 1.5) : standard;
        RealDistribution residual = hasLimits ? new Truncated(standard, lower: 0.3) : new HalfNormal(1);
        RealDistribution[] scales = hasLimits ? [new Truncated(standard, lower: 0.1), new Truncated(standard, 0.1, 2)]
            : [new HalfNormal(1), new HalfNormal(0.5)];
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, line);
        var deviation = spec.Response is GaussianResponse ? model.Parameter("sigma", residual) : null;
        var effects = spec.Varying.Count == 0 ? null : model.GroupEffects("g", spec.Varying[0],
            GaussianGroupPrior.Correlated(scales, CorrelationPrior.Lkj(2)), beta, coordinates);
        model.Observe("y", spec, beta, deviation, varying: effects is null ? null : [effects]);
        return (model, beta, effects, deviation);
    }

    // One chain with a draw for each intercept. The slope is zero.
    private static (Model Model, Posterior Fit) InterceptModel(double[] intercepts) => CoefficientModel(
        Gaussian(Series.Create([1d, 2, 4, 3], name: "score")).On(Intercept + Series.Create([0d, 1, 2, 3], name: "x")),
        Array.ConvertAll(intercepts, intercept => new[] { intercept, 0 }));

    private static (Model Model, Posterior Fit) CoefficientModel(RegressionSpec spec, double[][] coefficients)
    {
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        model.Observe("y", spec, beta, spec.Response is GaussianResponse ? 1 : null);
        var fit = model.Sample(new NutsOptions(7) { Chains = 1, Warmup = 30, Draws = coefficients.Length }, cancellationToken: Token);
        for (var draw = 0; draw < coefficients.Length; draw++)
        {
            Set(fit, "beta", 0, draw, coefficients[draw]);
        }

        return (model, fit);
    }

    // Replaces the three draws of one chain. The last one has zero effects.
    private static (Model Model, Posterior Fit) FixedDraws(string family, bool hasGroups, GroupCoordinates coordinates)
    {
        var (model, _, _, _) = Declare(Spec(family, hasGroups), coordinates);
        var fit = model.Sample(new NutsOptions(7) { Chains = 1, Warmup = 30, Draws = 3 }, cancellationToken: Token);
        double[][] lines = [[0.5, 2], [-1, 1], [0, 0]];
        for (var draw = 0; draw < 3; draw++)
        {
            Set(fit, "beta", 0, draw, lines[draw]);
            if (family == "gaussian")
            {
                Set(fit, "sigma", 0, draw, Math.Log(draw == 0 ? 0.5 : 3 - draw));
            }

            if (hasGroups)
            {
                Set(fit, "g.intercept.scale", 0, draw, Math.Log(draw == 1 ? 2 : 1));
                Set(fit, "g.slope.scale", 0, draw, Math.Log(draw == 0 ? 0.5 : 1));

                // The correlation is the hyperbolic tangent of half of this.
                Set(fit, "g.correlation.logits", 0, draw, draw switch { 0 => Math.Log(4), 1 => -Math.Log(4), _ => 0 });
                if (coordinates == GroupCoordinates.StandardNormal)
                {
                    Set(fit, "g.intercept.z", 0, draw, draw switch { 0 => [1, -1], 1 => [0.5, 1], _ => [0, 0] });
                    Set(fit, "g.slope.z", 0, draw, draw switch { 0 => [0.5, 1], 1 => [1, -1], _ => [0, 0] });
                }
                else
                {
                    Set(fit, "g.intercept.mean", 0, draw, draw switch { 0 => [1.5, -0.5], 1 => [0, 1], _ => [0, 0] });
                    Set(fit, "g.slope.mean", 0, draw, draw switch { 0 => [2.5, 2.1], 1 => [1.5, -0.4], _ => [0, 0] });
                }
            }
        }

        return (model, fit);
    }

    // The values are coordinates of the sampler, such as the log of a scale.
    private static void Set(Posterior fit, string name, int chain, int draw, params double[] coordinates)
    {
        var block = fit.Parameters.Single(parameter => parameter.Name == name);
        fit[name].Store(chain, draw, coordinates, block.Transform, block.Bounds);
    }

    private static RegressionPredictor ReadBack(RegressionPredictor predictor)
    {
        using var stream = new MemoryStream(Save(predictor));
        return RegressionPredictor.Load(stream);
    }

    private static double[] Doubles(FileArray array) =>
        [.. array.Bytes.Chunk(sizeof(double)).Select(bytes => BitConverter.ToDouble(bytes))];

    private static byte[] Save(RegressionPredictor predictor)
    {
        using var stream = new MemoryStream();
        predictor.Save(stream);
        return stream.ToArray();
    }
}
