// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class RowWeightTests
{
    // Repeated rows and integer weights are the same problem, so only rounding can differ.
    private const double Tolerance = 1e-12;

    private static readonly Dictionary<string, IRegressor<IRegressionModel>> s_plans = new()
    {
        ["mean"] = new Any<MeanRegressionModel>(Regressors.Mean()),
        ["least squares"] = new Any<OrdinaryLeastSquaresRegressionModel>(Regressors.OrdinaryLeastSquares()),
        ["ridge"] = new Any<RidgeRegressionModel>(Regressors.Ridge(0.75)),
        ["ridge with a penalized intercept"] = new Any<RidgeRegressionModel>(Regressors.Ridge(0.75, penalizeIntercept: true)),
        ["scaled least squares"] = new Any<FittedPipeline<OrdinaryLeastSquaresRegressionModel>>(
            Pipeline.Start(Transforms.Standardize()).Then(Regressors.OrdinaryLeastSquares())),
        ["scaled ridge"] = new Any<FittedPipeline<RidgeRegressionModel>>(
            Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(0.75))),
        ["two pipelines"] = new Any<FittedPipeline<FittedPipeline<RidgeRegressionModel>>>(
            Pipeline.Start(Transforms.Standardize()).Then(Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(0.75)))),
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Plans => [.. s_plans.Keys];

    [Theory]
    [MemberData(nameof(Plans))]
    public void AWeightActsAsThatManyCopiesOfTheRow(string name)
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var random = new Philox(seed);
            const int rows = 15;
            var data = Rows(random, rows, 3);
            var targets = Rows(random, rows, 1);
            var weights = new double[rows];
            for (var i = 0; i < rows; i++)
            {
                weights[i] = (i + (int)seed) % 4; // Some weights are 0.
            }

            int[] copies = [.. Enumerable.Range(0, rows).SelectMany(i => Enumerable.Repeat(i, (int)weights[i]))];
            var repeated = s_plans[name].Fit(Select(data, 3, copies), Take(targets, copies), cancellationToken: Token);
            var weighted = Weighted(name).FitWeighted(Matrix(3, data), targets, weights, cancellationToken: Token);
            AssertClose(Coefficients(repeated), Coefficients(weighted));
            AssertClose(repeated.Predict(Matrix(3, data)), weighted.Predict(Matrix(3, data)));
        }
    }

    [Theory]
    [MemberData(nameof(Plans))]
    public void ARowWithWeightZeroChangesNothing(string name)
    {
        var random = new Philox(3);
        var data = Rows(random, 12, 3);
        var targets = Rows(random, 12, 1);
        double[] weights = [0, 1.5, 0.25, -0.0, 3, 1, 0.5, 2, 0.125, 7, 0, 0.75];

        // Values this large would dominate the fit, or its scaling, if the fit used them at all.
        foreach (var row in (int[])[0, 3, 10])
        {
            data.AsSpan(3 * row, 3).Fill(1e300);
            targets[row] = -1e300;
        }

        int[] kept = [1, 2, 4, 5, 6, 7, 8, 9, 11];
        var expected = Weighted(name).FitWeighted(Select(data, 3, kept), Take(targets, kept), Take(weights, kept),
            cancellationToken: Token);
        var actual = Weighted(name).FitWeighted(Matrix(3, data), targets, weights, cancellationToken: Token);
        Assert.Equal(Coefficients(expected), Coefficients(actual));
    }

    [Theory]
    [MemberData(nameof(Plans))]
    public void WeightsOfOneAndZeroGiveTheBitsOfAFitWithoutWeights(string name)
    {
        var random = new Philox(4);
        var data = Rows(random, 10, 3);
        var targets = Rows(random, 10, 1);
        double[] weights = [1, 1, 0, 1, 1, 1, 0, 1, 1, 1];
        int[] kept = [0, 1, 3, 4, 5, 7, 8, 9];
        var expected = s_plans[name].Fit(Select(data, 3, kept), Take(targets, kept), cancellationToken: Token);
        var actual = Weighted(name).FitWeighted(Matrix(3, data), targets, weights, cancellationToken: Token);
        Assert.Equal(Coefficients(expected), Coefficients(actual));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DoublingEveryWeightHalvesThePenaltyOfRidge(bool penalizeIntercept)
    {
        var random = new Philox(5);
        var features = Matrix(3, Rows(random, 12, 3));
        var targets = Rows(random, 12, 1);
        var weights = Positive(random, 12);
        double[] doubled = [.. weights.Select(weight => 2 * weight)];
        var expected = Regressors.Ridge(1.5, penalizeIntercept).FitWeighted(features, targets, weights, cancellationToken: Token);
        var actual = Regressors.Ridge(3, penalizeIntercept).FitWeighted(features, targets, doubled, cancellationToken: Token);
        AssertClose(Coefficients(expected), Coefficients(actual));

        // The same penalty with heavier rows gives another model.
        var other = Regressors.Ridge(1.5, penalizeIntercept).FitWeighted(features, targets, doubled, cancellationToken: Token);
        Assert.True(Math.Abs(other.Slopes[0] - expected.Slopes[0]) > 1e-3);
    }

    [Theory]
    [InlineData("mean")]
    [InlineData("least squares")]
    [InlineData("scaled least squares")]
    public void TheSizeOfTheWeightsDoesNotMatterWithoutAPenalty(string name)
    {
        var random = new Philox(6);
        var features = Matrix(3, Rows(random, 12, 3));
        var targets = Rows(random, 12, 1);
        var weights = Positive(random, 12);
        var expected = Coefficients(Weighted(name).FitWeighted(features, targets, weights, cancellationToken: Token));
        foreach (var exponent in (int[])[-900, 1, 1000])
        {
            double[] scaled = [.. weights.Select(weight => Math.ScaleB(weight, 2 * (exponent / 2)))];
            Assert.Equal(expected, Coefficients(Weighted(name).FitWeighted(features, targets, scaled, cancellationToken: Token)));
        }

        double[] tripled = [.. weights.Select(weight => 3 * weight)];
        AssertClose(expected, Coefficients(Weighted(name).FitWeighted(features, targets, tripled, cancellationToken: Token)));
    }

    [Fact]
    public void FitsAndScalesAgreeWithExactValuesAndScikitLearn()
    {
        var reference = ReferenceFile.Load("weights.json");
        var features = Matrix(3, [.. reference.GetProperty("features").EnumerateArray().SelectMany(ReferenceFile.Doubles)]);
        var targets = ReferenceFile.Doubles(reference.GetProperty("targets"));
        var weights = ReferenceFile.Doubles(reference.GetProperty("weights"));
        var penalty = reference.GetProperty("penalty").GetDouble();
        var expected = reference.GetProperty("fits");
        AssertClose(Values("ordinary"), Coefficients(Regressors.OrdinaryLeastSquares()
            .FitWeighted(features, targets, weights, cancellationToken: Token)));
        AssertClose(Values("ridge"), Coefficients(Regressors.Ridge(penalty)
            .FitWeighted(features, targets, weights, cancellationToken: Token)));
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty))
            .FitWeighted(features, targets, weights, cancellationToken: Token);
        AssertClose(Values("means"), pipeline.Standardizer.Means);
        AssertClose(Values("scales"), pipeline.Standardizer.Scales);
        AssertClose(Values("scaled_ridge_predictions"), pipeline.Predict(features));

        double[] Values(string name) => ReferenceFile.Doubles(expected.GetProperty(name));
    }

    [Fact]
    public void RidgeKeepsTheExactSumsOfTheRepeatedRows()
    {
        // The third column is twice the first, and the fourth is constant.
        var random = new Philox(7);
        var data = new double[40];
        for (var i = 0; i < 10; i++)
        {
            data[4 * i] = random.NextDouble() - 0.5;
            data[4 * i + 1] = Math.ScaleB(random.NextDouble() - 0.5, 60 * (i % 3) - 60);
            data[4 * i + 2] = 2 * data[4 * i];
            data[4 * i + 3] = 7;
        }

        var targets = Rows(random, 10, 1);
        double[] weights = [1, 2, 3, 1, 5, 4, 1, 2, 9, 6];
        int[] copies = [.. Enumerable.Range(0, 10).SelectMany(i => Enumerable.Repeat(i, (int)weights[i]))];
        foreach (var penalizeIntercept in (bool[])[false, true])
        {
            var expected = Statistics(Select(data, 4, copies), Take(targets, copies), [], penalizeIntercept, 1);
            foreach (var workers in (int[])[1, 3])
            {
                var actual = Statistics(Matrix(4, data), targets, weights, penalizeIntercept, workers);
                Assert.Equal(2, actual.Groups.Count);
                Assert.Equal(expected.Weight.GetOddPart(), actual.Weight.GetOddPart());
                Assert.Equal(expected.Regularization.GetOddPart(), actual.Regularization.GetOddPart());
                Assert.Equal(expected.SumY.GetOddPart(), actual.SumY.GetOddPart());
                Assert.Equal(Parts(expected.Sums), Parts(actual.Sums));
                Assert.Equal(Parts(expected.Crosses), Parts(actual.Crosses));
                Assert.Equal(expected.Products.ToArray().Select(Parts), actual.Products.ToArray().Select(Parts));
                Assert.Equal(expected.Shifted, actual.Shifted);
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(40)]
    [InlineData(900)]
    [InlineData(1040)]
    public void EveryWeightedSumIsExact(int range)
    {
        // The products of weights and values with the widest ranges take another path.
        var random = new Philox((ulong)range + 1);
        const int rows = 33;
        double[][] columns = [Values(true), Values(false), Values(false), new double[rows]];
        columns[2][5] = 0;
        using var weighted = new WeightedColumns(columns[0], 3);
        for (var j = 0; j < 3; j++)
        {
            weighted.Set(j, columns[j + 1]);
        }

        for (var j = 0; j < 3; j++)
        {
            Assert.Equal(Naive([1.0, .. Enumerable.Repeat(1.0, rows - 1)], columns[j + 1]), weighted.Sum(j, Token).GetOddPart());
            var sums = new ExactProductSum[3];
            weighted.Multiply(j, 0, sums, Token);
            Assert.Equal(columns[1..].Select(column => Naive(columns[j + 1], column)), Parts(sums));
        }

        double[] Values(bool positive)
        {
            var values = new double[rows];
            for (var i = 0; i < rows; i++)
            {
                var value = random.NextDouble() + 0.5;
                values[i] = Math.ScaleB(positive || i % 3 == 0 ? value : -value, (int)((random.NextDouble() * 2 - 1) * range));
            }

            return values;
        }

        (BigInteger, int) Naive(double[] left, double[] right)
        {
            var sum = new ExactProductSum();
            for (var i = 0; i < rows; i++)
            {
                var term = new ExactProductSum();
                term.AddProduct(left[i], right[i]);
                term.Multiply(columns[0][i]);
                sum.Add(term);
            }

            return sum.GetOddPart();
        }
    }

    [Fact]
    public void WeightsWithVeryDifferentSizesKeepTheDigitsOfTheFit()
    {
        // One row counts 10^18 times as much as the others, so the line goes through it. The best slope of a line through
        // the origin is Σxy / Σx², which is 23 / 14 here.
        var features = Matrix(1, 5, 6, 7, 8);
        double[] targets = [10, 12, 13, 15];
        double[] weights = [1e18, 1, 1, 1];
        var model = Regressors.OrdinaryLeastSquares().FitWeighted(features, targets, weights, cancellationToken: Token);
        Assert.Equal(23.0 / 14, model.Slopes[0], 1e-14);
        Assert.Equal(10, model.Predict(Matrix(1, 5))[0], 1e-14);

        // The penalty adds 1 to 14.
        var ridge = Regressors.Ridge(1).FitWeighted(features, targets, weights, cancellationToken: Token);
        Assert.Equal(23.0 / 15, ridge.Slopes[0], 1e-14);
        Assert.Equal(10, ridge.Predict(Matrix(1, 5))[0], 1e-14);
    }

    [Theory]
    [InlineData(1e9, 1e-12, 8.333305533428574E-06, 2.4999916633611443E-09)]
    [InlineData(1e12, 1e-10, 8.333333333560833E-14, 2.4999999999965833E-12)]
    public void APenalizedInterceptBesideALargeOffsetKeepsItsDigits(double origin, double penalty, double intercept,
        double slope)
    {
        // The expected values come from solving the weighted normal equations with fractions.
        var model = Regressors.Ridge(penalty, penalizeIntercept: true)
            .FitWeighted(Matrix(1, origin, origin + 1, origin + 2), [1, 4, 2], [1, 2, 3], cancellationToken: Token);
        Assert.Equal(intercept, model.Intercept);
        Assert.Equal(slope, model.Slopes[0]);
    }

    [Theory]
    [InlineData(false, 1.4273643154747675, -52898.279381529195, 52898.9690274646)]
    [InlineData(true, 1.4273643154740836, -52898.279381715445, 52898.96902765084)]
    public void NearlyEqualColumnsKeepTheDigitsOfAWeightedRidgeFit(bool penalizeIntercept, double intercept, double first,
        double second)
    {
        // The expected values come from solving the weighted normal equations with fractions.
        var step = Math.ScaleB(1, -20);
        var features = Matrix(2, 0, 0, 1, 1 + step, 2, 2, 3, 3 - step, 4, 4);
        var model = Regressors.Ridge(1e-12, penalizeIntercept)
            .FitWeighted(features, [1, 3, 2, 5, 4], [1, 2, 3, 1, 2], cancellationToken: Token);
        Assert.Equal(intercept, model.Intercept);
        Assert.Equal<double>([first, second], model.Slopes);
    }

    [Theory]
    [InlineData(false, 20.0 / 7)]
    [InlineData(true, 0)]
    public void ALargePenaltyBesideSubnormalWeightsGivesZeroSlopes(bool penalizeIntercept, double intercept)
    {
        var model = Regressors.Ridge(double.MaxValue, penalizeIntercept).FitWeighted(Matrix(2, 1, 2, 2, 1, 3, 5, 4, 4),
            [1, 2, 4, 3], [1e-320, 2e-320, 3e-320, 1e-320], cancellationToken: Token);
        Assert.Equal(intercept, model.Intercept, 1e-15);
        Assert.Equal<double>([0, 0], model.Slopes);
    }

    [Fact]
    public void ALargePenaltyOnAnInterceptBesideConstantColumnsGivesZeroSlopes()
    {
        // The columns of ones share the penalty of the intercept, which makes its scaled root larger than the root of
        // the penalty.
        const int Constants = 40;
        double[] rows = [1, 2, 4, 3];
        var features = Matrix(Constants + 1, [.. rows.SelectMany(x => Enumerable.Repeat(1.0, Constants).Prepend(x))]);
        var model = Regressors.Ridge(double.MaxValue, penalizeIntercept: true)
            .FitWeighted(features, [1, 2, 4, 3], [1e-320, 2e-320, 3e-320, 1e-320], cancellationToken: Token);
        Assert.Equal(0, model.Intercept, 1e-15);
        Assert.All(model.Slopes.ToArray(), slope => Assert.Equal(0, slope));
    }

    [Fact]
    public void LargeOriginsKeepTheDigitsOfTheFit()
    {
        // With weights 1, 2 and 1, the line for values 0, 1, 2 and 0, 1, 4 has a slope of 2 and a mean of 3/2.
        const double origin = 1e9;
        var features = Matrix(1, origin, origin + 1, origin + 2);
        double[] targets = [-origin, 1 - origin, 4 - origin];
        var model = Regressors.OrdinaryLeastSquares().FitWeighted(features, targets, [1, 2, 1], cancellationToken: Token);
        Assert.Equal(2, model.Slopes[0], 1e-14);
        Assert.Equal([-0.5 - origin, 1.5 - origin, 3.5 - origin], model.Predict(features));

        // The weighted sum of squares about the mean is 2, so a penalty of 2 halves the slope.
        var ridge = Regressors.Ridge(2).FitWeighted(features, targets, [1, 2, 1], cancellationToken: Token);
        Assert.Equal(1, ridge.Slopes[0], 1e-14);
        Assert.Equal([0.5 - origin, 1.5 - origin, 2.5 - origin], ridge.Predict(features));
    }

    [Theory]
    [InlineData(1e308, 1e308)]
    [InlineData(1e-308, 1e-300)]
    [InlineData(1e300, 1e-300)]
    [InlineData(1e-300, 1e300)]
    public void ExtremeWeightsAndValuesStayInRange(double weight, double value)
    {
        // With weights 1 and 3, the mean of 0 and 4 is 3 and the scale is √3.
        var features = Matrix(1, 0, value);
        double[] weights = [weight / 3, weight];
        var scaler = Transforms.Standardize().FitWeighted(features, weights);
        Assert.Equal(0.75, scaler.Means[0] / value, 1e-15);
        Assert.Equal(Math.Sqrt(3) / 4, scaler.Scales[0] / value, 1e-15);
        Assert.Equal(0.75, Regressors.Mean().FitWeighted(features, [0, value], weights, cancellationToken: Token).Mean / value, 1e-15);
        var line = Regressors.OrdinaryLeastSquares().FitWeighted(features, [1, 3], weights, cancellationToken: Token);
        Assert.Equal([1, 3], line.Predict(features).Select(prediction => Math.Round(prediction, 13)));

        // The penalty is as large as Σw(x − m)² of the scaled column, which is Σw, so it halves the slope.
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(weight / 3 + weight));
        var halved = plan.FitWeighted(features, [1, 3], weights, cancellationToken: Token);
        Assert.Equal([1.75, 2.75], halved.Predict(features).Select(prediction => Math.Round(prediction, 13)));
    }

    [Fact]
    public void TheLargestWeightedStandardDeviationStaysFinite()
    {
        // With equal weights, the mean is zero and both distances from it are exactly the largest double.
        var features = Matrix(1, -double.MaxValue, double.MaxValue);
        var scaler = Transforms.Standardize().FitWeighted(features, [9, 9]);
        Assert.Equal(0, scaler.Means[0]);
        Assert.Equal(double.MaxValue, scaler.Scales[0]);
        Assert.Equal([-1, 1], scaler.Transform(features).ToArray());
    }

    [Fact]
    public void TheStandardizerWeighsItsMeansAndScales()
    {
        var features = Matrix(4,
            0, 5, 1e9, 1,
            4, 5, 1e9 + 1, double.Epsilon * 3,
            100, 6, -4, 0);
        var scaler = Transforms.Standardize().FitWeighted(features, [1, 3, 0]);
        Assert.Equal<double>([3, 5, 1e9 + 0.75, 0.25], scaler.Means);
        AssertClose([Math.Sqrt(3), 1, Math.Sqrt(3) / 4, Math.Sqrt(3) / 4], scaler.Scales);
        AssertClose([-Math.Sqrt(3), 0, -Math.Sqrt(3), Math.Sqrt(3)],
            scaler.Transform(Matrix(4, 0, 5, 1e9, 1)).ToArray());

        // Weights of 1 give the bits of a fit without weights, although the two round in different places.
        var random = new Philox(9);
        var values = Matrix(50, [.. Enumerable.Range(0, 50 * 7).Select(_ => random.NextDouble())]);
        double[] ones = [1, 1, 1, 1, 1, 1, 1];
        var plain = Transforms.Standardize().Fit(values);
        var weighted = Transforms.Standardize().FitWeighted(values, ones);
        Assert.Equal<double>(plain.Means, weighted.Means);
        Assert.Equal<double>(plain.Scales, weighted.Scales);

        // Subnormal values need a multiplier.
        const double tiny = 8 * double.Epsilon;
        var small = Transforms.Standardize().FitWeighted(Matrix(1, 0, tiny), [1, 3]);
        AssertClose([-Math.Sqrt(3), 1 / Math.Sqrt(3)], small.Transform(Matrix(1, 0, tiny)).ToArray());
    }

    [Fact]
    public void TheMeanKeepsWhatRoundingWouldLose()
    {
        // The exact mean of 1 and 1 + 2^-52 with weights 1 and 3 lies between two doubles.
        var next = Math.BitIncrement(1);
        var scaler = Transforms.Standardize().FitWeighted(Matrix(1, 1, next), [1, 3]);
        AssertClose([-Math.Sqrt(3), 1 / Math.Sqrt(3)], scaler.Transform(Matrix(1, 1, next)).ToArray());
    }

    [Fact]
    public void ALightOutlierDoesNotEraseTheCenterBetweenAdjacentValues()
    {
        // The two heavy rows have mean 1 + 2^-53 and variance 2^-106. The outlier changes each by less than 2^-199.
        var next = Math.BitIncrement(1);
        var scaler = Transforms.Standardize().FitWeighted(Matrix(1, 1, next, 0), [1, 1, Math.ScaleB(1, -200)]);
        Assert.Equal(1, scaler.Means[0]);
        Assert.Equal(Math.ScaleB(1, -53), scaler.Scales[0]);
        Assert.Equal([-1, 1], scaler.Transform(Matrix(1, 1, next)).ToArray());
    }

    public static TheoryData<double, string> BadWeights => new()
    {
        { -1, "The weight at row 2 must be finite and not negative." },
        { -double.Epsilon, "The weight at row 2 must be finite and not negative." },
        { double.NaN, "The weight at row 2 must be finite and not negative." },
        { double.PositiveInfinity, "The weight at row 2 must be finite and not negative." },
        { double.NegativeInfinity, "The weight at row 2 must be finite and not negative." },
    };

    [Theory]
    [MemberData(nameof(BadWeights))]
    public void AWeightThatIsNotValidIsNamed(double weight, string message)
    {
        var features = Matrix(1, 1, 2, 3);
        double[] weights = [1, 0, weight];
        foreach (var name in s_plans.Keys)
        {
            CheckError(() => Weighted(name).FitWeighted(features, [1, 2, 3], weights), message);
        }

        CheckError(() => Transforms.Standardize().FitWeighted(features, weights), message);
    }

    [Fact]
    public void TheNumberAndTotalOfTheWeightsAreChecked()
    {
        var features = Matrix(1, 1, 2, 3);
        foreach (var name in s_plans.Keys)
        {
            CheckError(() => Weighted(name).FitWeighted(features, [1, 2, 3], [0, 0, 0]), "At least one weight must be above 0.");
            CheckError(() => Weighted(name).FitWeighted(features, [1, 2, 3], [1, 1]), "Supply one weight for each row.");
            Assert.Throws<ArgumentNullException>("weights", () => Weighted(name).FitWeighted(features, [1, 2, 3], null!,
                cancellationToken: Token));
        }

        CheckError(() => Transforms.Standardize().FitWeighted(features, [0, 0, 0]), "At least one weight must be above 0.");
        CheckError(() => Transforms.Standardize().FitWeighted(features, [1, 1, 1, 1]), "Supply one weight for each row.");

        // A row with weight 0 must still be valid.
        Assert.Throws<ArgumentException>("targets", () => Regressors.Mean().FitWeighted(features, [1, 2, double.NaN],
            [1, 1, 0], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () => Regressors.Mean().FitWeighted(Matrix(1, 1, 2, double.NaN), [1, 2, 3],
            [1, 1, 0], cancellationToken: Token));
    }

    [Fact]
    public void ARegressorWithoutSupportRefusesWeights()
    {
        var plan = new Recorder(acceptsWeights: false);
        var inner = Pipeline.Start(Transforms.Standardize()).Then(plan);
        var outer = Pipeline.Start(Transforms.Standardize()).Then(inner);
        var foreign = Pipeline.Start(Transforms.Standardize()).Then(new Foreign());
        var features = Matrix(1, 1, 2, 3);

        // Weights that are not valid, or that are all 1, make no difference.
        foreach (var weights in (double[][])[[1, 2, 3], [1, 1, 1], [-1, 0, 0]])
        {
            Check(plan, nameof(Recorder), weights);
            Check(inner, nameof(Recorder), weights);
            Check(outer, nameof(Recorder), weights);
            Check(foreign, nameof(Foreign), weights);
        }

        Assert.Empty(plan.Fits);
        Assert.Equal(1, plan.Fit(features, [1, 2, 3], cancellationToken: Token).FeatureCount);

        void Check<TModel>(Regressor<TModel> regressor, string name, double[] weights) where TModel : IRegressionModel
        {
            Assert.False(regressor.AcceptsWeights);
            var error = Assert.Throws<NotSupportedException>(() => regressor.FitWeighted(features, [1, 2, 3], weights));
            Assert.Equal($"The regressor '{name}' does not support row weights.", error.Message);
        }
    }

    [Fact]
    public void ARegressorThatOnlyClaimsSupportFails()
    {
        var error = Assert.Throws<NotSupportedException>(() => new Claimant().FitWeighted(Matrix(1, 1, 2), [1, 2], [1, 2],
            cancellationToken: Token));
        Assert.Equal("The regressor 'Claimant' does not support row weights.", error.Message);
    }

    [Fact]
    public void APipelinePassesTheWeightsToTheLastStep()
    {
        var plan = new Recorder(acceptsWeights: true);
        _ = Pipeline.Start(Transforms.Standardize()).Then(plan)
            .FitWeighted(Matrix(1, 0, 9, 4), [1, 2, 3], [1, 0, 3], cancellationToken: Token);
        var (features, targets, weights) = Assert.Single(plan.Fits);
        AssertClose([-Math.Sqrt(3), 1 / Math.Sqrt(3)], features);
        Assert.Equal([1, 3], targets);
        Assert.Equal([1, 3], weights);
    }

    [Fact]
    public void AnInterfaceIsEnoughForSupport()
    {
        // The default of AcceptsWeights is true.
        IWeightedRegressor<MeanRegressionModel> plan = new Wrapped();
        Assert.True(plan.AcceptsWeights);
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(plan);
        Assert.True(pipeline.AcceptsWeights);
        Assert.Equal(2.5, pipeline.FitWeighted(Matrix(1, 1, 2, 4), [1, 3, 9], [1, 3, 0], cancellationToken: Token).Model.Mean);
    }

    [Fact]
    public void AFitWithWeightsReadsAView()
    {
        // Every second row and the last two columns of a larger matrix.
        var random = new Philox(9);
        var data = Rows(random, 20, 3);
        var targets = Rows(random, 10, 1);
        var weights = Positive(random, 10);
        int[] rows = [.. Enumerable.Range(0, 10)];
        double[] selected = [.. rows.SelectMany(row => new[] { data[6 * row + 1], data[6 * row + 2] })];
        var view = new ReadOnlyTensorSpan<double>(data.AsSpan(1), [10, 2], [6, 1]);
        foreach (var plan in new Regressor<RidgeRegressionModel>[] { Regressors.Ridge(1), Regressors.Ridge(1, penalizeIntercept: true) })
        {
            Assert.Equal(Coefficients(plan.FitWeighted(Matrix(2, selected), targets, weights, cancellationToken: Token)),
                Coefficients(plan.FitWeightedSpan(view, targets, weights, cancellationToken: Token)));
        }

        Assert.Equal(Coefficients(Regressors.OrdinaryLeastSquares().FitWeighted(Matrix(2, selected), targets, weights, cancellationToken: Token)),
            Coefficients(Regressors.OrdinaryLeastSquares().FitWeightedSpan(view, targets, weights, cancellationToken: Token)));
        Assert.Equal(Transforms.Standardize().FitWeighted(Matrix(2, selected), weights).Scales,
            Transforms.Standardize().FitWeightedSpan(view, weights).Scales);
    }

    [Fact]
    public void ACanceledFitStops()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        foreach (var name in s_plans.Keys)
        {
            _ = Assert.Throws<OperationCanceledException>(() =>
                Weighted(name).FitWeighted(Matrix(1, 1, 2), [1, 2], [1, 2], cancellationToken: source.Token));
        }
    }

    [Theory]
    [InlineData(700, 31)]
    [InlineData(1024, 11)]
    public void AWeightedFitHasTheSameBitsWithAnyNumberOfWorkers(int rows, int columns)
    {
        var random = new Philox(11);
        var features = Matrix(columns, Rows(random, rows, columns));
        var targets = Rows(random, rows, 1);
        var weights = Positive(random, rows);
        var plan = Regressors.Ridge(0.75);
        var serial = plan.FitWeighted(features, targets, weights, cancellationToken: Token);
        foreach (var workers in (int[])[2, 8])
        {
            var model = plan.FitWeighted(features, targets, weights, new FitOptions { MaxDegreeOfParallelism = workers }, Token);
            Assert.Equal(Coefficients(serial), Coefficients(model));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APredictionThatCancelsIsExact(bool penalizeIntercept)
    {
        // Large slopes cancel in these queries, so a rounded coefficient would leave only noise.
        const double large = 1e16;
        double[] data = [-1, 0, 1, 0, 0, -1, 0, 1, 0, 0, 0, 0];
        double[] targets = [-3 * large, 3 * large, -large, large, 1, 1];
        double[] weights = [2, 2, 2, 2, 1, 4];
        int[] copies = [.. Enumerable.Range(0, 6).SelectMany(i => Enumerable.Repeat(i, (int)weights[i]))];
        var queries = Matrix(2, 0.25, -0.75, 0, 0, -0.25, 0.75, 1, -3);
        var plan = Regressors.Ridge(4, penalizeIntercept);
        var expected = plan.Fit(Select(data, 2, copies), Take(targets, copies), cancellationToken: Token).Predict(queries);
        Assert.All(expected, prediction => Assert.InRange(prediction, 0.1, 1));
        Assert.Equal(expected, plan.FitWeighted(Matrix(2, data), targets, weights, cancellationToken: Token).Predict(queries));
    }

    [Fact]
    public void ConstantFeaturesLeaveTheWeightedMean()
    {
        var features = Matrix(2, 5, 0, 5, 0, 5, 0);
        var model = Regressors.Ridge(2).FitWeighted(features, [1, 2, 6], [3, 2, 1], cancellationToken: Token);
        Assert.Equal(13.0 / 6, model.Intercept);
        Assert.Equal([0, 0], model.Slopes);

        // The intercept b also has a penalty here. Column 1 is always 5, with slope s = 5b, so b = 13 / (6 · 26 + 2).
        var penalized = Regressors.Ridge(2, penalizeIntercept: true).FitWeighted(features, [1, 2, 6], [3, 2, 1],
            cancellationToken: Token);
        AssertClose([13.0 / 158, 65.0 / 158, 0], Coefficients(penalized));
    }

    private static void CheckError(Func<object?> action, string message)
    {
        var error = Assert.Throws<ArgumentException>("weights", action);
        Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
    }

    private static RidgeStatistics Statistics(Tensor<double> features, double[] targets, double[] weights,
        bool penalizeIntercept, int workers)
    {
        var span = features.AsReadOnlyTensorSpan();
        var groups = new RidgeColumns(span, penalizeIntercept, Token);
        return new(span, targets, weights, 0.75, penalizeIntercept, groups, workers, Token);
    }

    private static (BigInteger, int)[] Parts(ExactProductSum[] sums) => Array.ConvertAll(sums, sum => sum.GetOddPart());

    private static IWeightedRegressor<IRegressionModel> Weighted(string name) =>
        (IWeightedRegressor<IRegressionModel>)s_plans[name];

    private static double[] Coefficients(IRegressionModel model) => model switch
    {
        MeanRegressionModel mean => [mean.Mean],
        OrdinaryLeastSquaresRegressionModel line => [line.Intercept, .. line.Slopes],
        RidgeRegressionModel ridge => [ridge.Intercept, .. ridge.Slopes],
        FittedPipeline<OrdinaryLeastSquaresRegressionModel> pipeline => Scaled(pipeline),
        FittedPipeline<RidgeRegressionModel> pipeline => Scaled(pipeline),
        FittedPipeline<FittedPipeline<RidgeRegressionModel>> pipeline => Scaled(pipeline),
        _ => throw new ArgumentException("The model is unknown.", nameof(model)),
    };

    private static double[] Scaled<TModel>(FittedPipeline<TModel> pipeline) where TModel : IRegressionModel =>
        [.. pipeline.Standardizer.Means, .. pipeline.Standardizer.Scales, .. Coefficients(pipeline.Model)];

    private static void AssertClose(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], Tolerance * Math.Max(1, Math.Abs(expected[i])));
        }
    }

    private static double[] Rows(Philox random, int rows, int columns) =>
        [.. Enumerable.Range(0, rows * columns).Select(i => 4 * random.NextDouble() - 1 + i % columns)];

    private static double[] Positive(Philox random, int rows) =>
        [.. Enumerable.Range(0, rows).Select(_ => 3 * random.NextDouble() + 0.01)];

    private static double[] Take(double[] values, int[] rows) => [.. rows.Select(row => values[row])];

    private static Tensor<double> Select(double[] data, int columns, int[] rows) =>
        Matrix(columns, [.. rows.SelectMany(row => data[(columns * row)..(columns * (row + 1))])]);

    private static Tensor<double> Matrix(int columns, params double[] values) =>
        Tensor.Create(values, [values.Length / columns, columns]);

    // Lets one test cover plans with different models.
    private sealed class Any<TModel>(Regressor<TModel> plan) : IWeightedRegressor<IRegressionModel>
        where TModel : IRegressionModel
    {
        public IRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => plan.Fit(features, targets, options, cancellationToken);

        public IRegressionModel FitWeighted(Tensor<double> features, double[] targets, double[] weights,
            FitOptions? options = null, CancellationToken cancellationToken = default) =>
            plan.FitWeighted(features, targets, weights, options, cancellationToken);
    }

    private sealed class Recorder(bool acceptsWeights) : Regressor<MeanRegressionModel>
    {
        public List<(double[] Features, double[] Targets, double[] Weights)> Fits { get; } = [];

        public override bool AcceptsWeights => acceptsWeights;

        protected override MeanRegressionModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            FitOptions options, CancellationToken cancellationToken) => new((int)features.Lengths[1], 0);

        protected override MeanRegressionModel FitWeightedCore(in ReadOnlyTensorSpan<double> features,
            ReadOnlySpan<double> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
        {
            var data = new double[(int)features.FlattenedLength];
            features.FlattenTo(data);
            Fits.Add((data, targets.ToArray(), weights.ToArray()));
            return new((int)features.Lengths[1], 0);
        }
    }

    private sealed class Claimant : Regressor<MeanRegressionModel>
    {
        public override bool AcceptsWeights => true;

        protected override MeanRegressionModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            FitOptions options, CancellationToken cancellationToken) => new((int)features.Lengths[1], 0);
    }

    private sealed class Foreign : IRegressor<MeanRegressionModel>
    {
        public MeanRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => new((int)features.Lengths[1], 0);
    }

    private sealed class Wrapped : IWeightedRegressor<MeanRegressionModel>
    {
        public MeanRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => Regressors.Mean().Fit(features, targets, options, cancellationToken);

        public MeanRegressionModel FitWeighted(Tensor<double> features, double[] targets, double[] weights,
            FitOptions? options = null, CancellationToken cancellationToken = default) =>
            Regressors.Mean().FitWeighted(features, targets, weights, options, cancellationToken);
    }
}
