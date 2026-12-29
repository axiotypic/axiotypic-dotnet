// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Reference;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

public sealed class GraphTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 2)]
    [InlineData(-1, 0.5)]
    [InlineData(2.25, 1)]
    public void CompiledRegressionMatchesTheIndependentGaussianTarget(double a, double b)
    {
        var design = Design();
        var target = Regression(design);
        var reference = new GaussianLinearDensity(design.AsTensorSpan(), GaussianExample.Y);
        var expected = new double[2];
        double[] gradient = [double.NaN, double.NaN];
        Assert.Equal(reference.Evaluate([a, b], expected), target.Evaluate([a, b], gradient), 12);
        Assert.Equal(expected[0], gradient[0], 12);
        Assert.Equal(expected[1], gradient[1], 12);
        var block = Assert.Single(target.Parameters);
        Assert.Equal("beta", block.Name);
        Assert.Equal(0, block.Offset);
        Assert.Equal(2, block.Length);
        Assert.Equal("coefficient", block.Dimension?.Name);
        Assert.Same(design.Schema, block.Schema);
        Assert.Equal(ParameterTransform.Identity, block.Transform);
    }

    [Fact]
    public void PositiveScaleIncludesTheJacobianExactlyOnce()
    {
        var model = new Model();
        var sigma = model.Parameter("sigma", new HalfNormal(2));
        model.Observe("y", new Normal(0, sigma), [1, -2]);
        var target = model.Compile();
        Assert.Equal(ParameterTransform.Log, Assert.Single(target.Parameters).Transform);
        foreach (var u in new[] { -1.0, 0, 0.7 })
        {
            var variance = Math.Exp(2 * u);
            var expected = (-1.5 * Math.Log(2 * Math.PI)) - (variance / 8) - u - (2.5 / variance);
            var gradient = new double[1];
            Assert.Equal(expected, target.Evaluate([u], gradient), 12);
            Assert.Equal((-variance / 4) - 1 + (5 / variance), gradient[0], 12);
        }
    }

    // The optimizers have a ParameterBlock, so this file compiles only if the type of a model's parameters has another name.
    [Fact]
    public void TheParametersOfAModelDivideTheVectorOfAnOptimizer()
    {
        var model = new Model();
        var effects = model.FreeParameter("effects", new Dimension("school", 2));
        var offset = model.FreeParameter("offset");
        model.AddLogDensity((-0.5 * Sum(effects * effects)) - (0.5 * offset * offset));
        var target = model.Compile();
        ParameterBlock[] blocks = [.. target.Parameters.Select(Block)];

        double[] start = [2, -4, 3];
        var gradient = new double[3];
        target.Evaluate(start, gradient);
        // The optimizer minimizes, so give it the gradient of the negative log density.
        TensorPrimitives.Negate(gradient, gradient);
        var state = Optimizers.Sgd(0.25).Start<double>(start, blocks);
        state.Step(gradient);

        // The derivative of x² / 2 is x, so the step keeps 3/4 of each effect. The offset is frozen.
        Assert.Equal([1.5, -3, 3], state.Parameters.ToArray());

        static ParameterBlock Block(ModelParameter parameter) => new(parameter.Length, parameter.Name == "offset");
    }

    [Fact]
    public void GatherAndBroadcastAccumulateEveryContribution()
    {
        var model = new Model();
        var scale = model.FreeParameter("scale");
        var z = model.FreeParameter("z", new Dimension("school", 3));
        int[] groups = [1, 0, 1, 0, 1];
        var effects = Gather(scale * z, groups);
        model.AddLogDensity(Sum(effects * effects) + Sum(effects));
        Array.Fill(groups, 2);
        var target = model.Compile();
        Assert.Equal(1, target.Parameters[1].Offset);
        var gradient = new double[4];

        // Two occurrences of 6 and three of -2. The third group has no observations.
        Assert.Equal(90, target.Evaluate([2, 3, -1, 4], gradient));
        Assert.Equal([87, 52, -18, 0], gradient);
    }

    [Fact]
    public void AnUnusedFreeElementAllowsEvaluationButPreventsSampling()
    {
        var token = TestContext.Current.CancellationToken;
        var options = new NutsOptions(17) { Chains = 1, Warmup = 10, Draws = 4 };
        var model = new Model();
        var z = model.FreeParameter("z", new Dimension("site", 2));
        model.Observe("y", new Normal(Gather(z, [0]), 1), [1d]);
        var target = model.Compile();
        var gradient = new double[2];
        Assert.Equal(target.Evaluate([0, 0], gradient), target.Evaluate([0, 20], gradient));
        Assert.Equal([1, 0], gradient);

        var error = Assert.Throws<InvalidOperationException>(() => target.Sample(options, cancellationToken: token));
        Assert.Contains("z[1]", error.Message, StringComparison.Ordinal);
        Assert.Equal(error.Message, Assert.Throws<InvalidOperationException>(() =>
            NutsSampler.Sample(target, options, cancellationToken: token)).Message);

        // An output can read the missing element without changing the density.
        var other = model.Deterministic("other", Gather(z, [1]));
        Assert.Equal(error.Message, Assert.Throws<InvalidOperationException>(() =>
            model.Sample(options, cancellationToken: token)).Message);

        // The new factor completes the model. The original snapshot still has a flat direction.
        model.Observe("next", new Normal(other, 1), [2d]);
        var fit = model.Sample(options, cancellationToken: token);
        Assert.Equal(fit["z"].Draws(1), fit["other"].Draws());
        Assert.Throws<InvalidOperationException>(() => target.Sample(options, cancellationToken: token));
    }

    [Fact]
    public void ABlockedFactorCanOmitAnElementEvenWhenItHasManyRows()
    {
        var model = new Model();
        model.Parameter("a", new Normal(0, 1));
        var z = model.FreeParameter("z", new Dimension("group", 3));
        var indices = new int[4096];
        indices[^1] = 2;
        var values = Gather(z, indices);
        model.AddLogDensity(Sum(-0.5 * values * values));
        var options = new NutsOptions(3) { Chains = 1, Warmup = 2, Draws = 2 };
        var error = Assert.Throws<InvalidOperationException>(() =>
            model.Sample(options, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("z[1]", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AllDensityUsesOfAFreeVectorCountTogether()
    {
        var token = TestContext.Current.CancellationToken;
        var options = new NutsOptions(18) { Chains = 1, Warmup = 10, Draws = 4 };
        var model = new Model();
        var site = new Dimension("site", 2);
        var z = model.FreeParameter("z", site);
        model.Observe("first", new Normal(Gather(z, [0, 0]), 1), [1d, 2d]);
        var other = Gather(z, [1]);
        model.AddLogDensity(-0.5 * other * other);
        Assert.Equal(options.Draws, model.Sample(options, cancellationToken: token).Draws);

        // A proper prior covers the second element even when only the first is observed.
        var varying = new Model();
        var effect = varying.Parameter("effect", new Normal(0, 1), site);
        varying.Observe("y", new Normal(Gather(effect, [0]), 1), [1d]);
        Assert.Equal(options.Draws, varying.Sample(options, cancellationToken: token).Draws);
    }

    [Fact]
    public void AWholeVectorUseCanHaveZeroGradientAtTheStartingPoint()
    {
        var model = new Model();
        var z = model.FreeParameter("z", new Dimension("site", 2));
        model.Observe("one", new Normal(Gather(z, [0]), 1), [0d]);
        model.Observe("both", new Normal(z, 1), [0d, 0d]);
        var options = new NutsOptions(19) { Chains = 1, Warmup = 10, Draws = 4 };
        var fit = model.Sample(options, [[0, 0]], TestContext.Current.CancellationToken);
        Assert.Equal(options.Draws, fit.Draws);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AWholeVectorUseAvoidsTrackingGatherIndicesInEitherOrder(bool wholeFirst)
    {
        const int Count = 100_000;
        var model = new Model();
        var z = model.FreeParameter("z", new Dimension("site", Count));
        var values = Gather(z, Enumerable.Range(0, Count).ToArray());
        var whole = Sum(-0.5 * z * z);
        var gathered = Sum(-0.5 * values * values);
        model.AddLogDensity(wholeFirst ? whole + gathered : gathered + whole);
        var target = model.Compile();

        // Allow room for the graph walk. A Boolean array for this vector would take at least Count bytes.
        var allocated = AllocationCounter.Allocated(() =>
        {
            target.CheckFreeVectors();
            return target;
        });
        Assert.InRange(allocated, 0, Count - 1);
    }

    [Fact]
    public void AWholeVectorUseLeavesOtherFreeVectorsToCheck()
    {
        var model = new Model();
        var sites = new Dimension("site", 2);
        var a = model.FreeParameter("a", sites);
        var z = model.FreeParameter("z", sites);
        model.AddLogDensity(Sum(-0.5 * a * a));
        // Log simplifies the mean to a direct gather. Only the prediction reads the other element.
        model.Observe("y", new Normal(Log(Gather(Exp(z), [0])), 1), [0d]);
        model.Outcome("future", new Normal(Gather(z, [1]), 1), 1);
        var options = new NutsOptions(3) { Chains = 1, Warmup = 2, Draws = 2 };
        var error = Assert.Throws<InvalidOperationException>(() =>
            model.Sample(options, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("z[1]", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NonCenteredHierarchyMatchesCentralDifferences()
    {
        var design = Design();
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 2));
        var sd = model.Parameter("sd", new HalfNormal(1));
        var z = model.Parameter("z", new Normal(0, 1), new Dimension("group", 2));
        var offsets = Gather(sd * z, [1, 0, 1]);
        var x = DesignColumn(design, design.Schema.Columns[1]);
        var eta = Dot(design, beta) + offsets + (x * offsets);
        model.Observe("score", new Normal(eta, sd), GaussianExample.Y);
        model.AddLogDensity(Sum(Log(Logistic(-eta)) - Exp(eta / 3)));
        var target = model.Compile();
        CheckGradient(target, [0.3, -0.2, -0.1, 0.5, 1]);
        CheckGradient(target, [-0.5, 0.7, 0.1, -0.9, 0.8]);
    }

    [Fact]
    public void DotGradientStaysFiniteWhenOnlyItsStandaloneSumOverflows()
    {
        // The matrix column sums to 2e308, which overflows on its own. Added one product at a time to the
        // adjoint that the other term has already left, -1e308, it stays finite.
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1), new Dimension("coefficient", 1));
        var matrix = new ReadOnlyTensorSpan<double>([1e308, 1e308], [2, 1]);
        model.AddLogDensity(Sum(Dot(matrix, x)) - (1e308 * x));
        var target = model.Compile();
        var gradient = new double[1];
        var value = target.Evaluate([1e-308], gradient);
        Assert.True(double.IsFinite(value));
        Assert.Equal(1e308, gradient[0]);
    }

    [Fact]
    public void TransposedMatrixAndObservedValuesAreSnapshots()
    {
        double[] data = [1, 1, 1, double.NaN, -1, 0, 1];
        var observations = GaussianExample.Y.ToArray();
        var model = new Model();
        var beta = model.Parameter("beta", new Normal(0, 1), new Dimension("coefficient", 2));
        var predictor = Dot(new ReadOnlyTensorSpan<double>(data, [3, 2], [1, 4]), beta);
        model.Observe("y", new Normal(predictor, 1), observations);
        Array.Clear(data);
        Array.Clear(observations);
        var first = model.Compile();
        model.AddLogDensity(Sum(beta));
        var second = model.Compile();
        var gradient = new double[2];
        var value = first.Evaluate([1, 2], gradient);
        Assert.Equal([5, -3], gradient);
        Assert.Equal(value + 3, second.Evaluate([1, 2], gradient), 12);
        Assert.Equal([6, -2], gradient);
    }

    [Fact]
    public void VectorWidthsSchemasAndGraphOwnershipAreChecked()
    {
        var design = Design();
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var foreign = new Model().FreeParameter("other");
        Assert.Throws<ArgumentException>(() => Dot(Design(), beta));
        Assert.Throws<ArgumentException>(() => DesignColumn(Design(), design.Schema.Columns[1]));
        Assert.Throws<ArgumentException>(() => model.AddLogDensity(beta.Values));
        Assert.Throws<ArgumentException>(() => model.AddLogDensity(foreign));
        Assert.Throws<ArgumentException>(() => beta.Values + foreign);
        Assert.Throws<ArgumentException>(() => beta.Values + Expr.Constant([1, 2, 3]));
        Assert.Throws<ArgumentException>(() => model.FreeParameter("beta"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Gather(beta.Values, [2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Normal(0, 0));
        Assert.Throws<ArgumentException>(() => model.Observe("y", new Normal(foreign, 1), [1]));
        Assert.Throws<ArgumentException>("observed", () => model.Observe("y", new Normal(0, 1), []));
        Assert.Throws<ArgumentException>("observed", () => model.Observe("y", new Normal(0, 1), [double.NaN]));
        var missing = new DesignMatrixBuilder().Continuous("age", new[] { double.NaN }).Build();
        var slope = model.Coefficients("slope", missing.Schema, new Normal(0, 1));
        var incomplete = new RegressionSpec(missing, Response.Gaussian([1d]), Link.Identity);
        Assert.Contains("'age' at row 0",
            Assert.Throws<ArgumentException>("spec", () => model.Observe("y", incomplete, slope, 1)).Message, StringComparison.Ordinal);
        var exception = Assert.Throws<ArgumentException>(() => Dot(missing, slope));
        Assert.Contains("'age' at row 0", exception.Message, StringComparison.Ordinal);
        Assert.Equal(exception.Message, Assert.Throws<ArgumentException>(() =>
            DesignColumn(missing, missing.Schema.Columns[0])).Message);
        model.FreeParameter("unused");
        Assert.Throws<InvalidOperationException>(() => model.Compile());
    }

    [Fact]
    public void WorkspaceIsReusableAndMustBeDisjoint()
    {
        var target = Regression(Design());
        var buffer = new double[target.WorkspaceLength + 4];
        Array.Fill(buffer, double.NaN);
        var gradient = new double[2];
        target.Evaluate([1, 2], gradient, buffer);
        Assert.Equal([5, -3], gradient);
        target.Evaluate([2.25, 1], gradient, buffer);
        Assert.Equal([0, 0], gradient);
        Assert.Throws<ArgumentException>(() => target.Evaluate([0], gradient));
        Assert.Throws<ArgumentException>(() => target.Evaluate([0, 0], new double[1]));
        Assert.Throws<ArgumentException>(() => target.Evaluate(gradient, gradient));
        Assert.Throws<ArgumentException>(() => target.Evaluate([0, 0], gradient, buffer.AsSpan(0, 1)));
        Assert.Throws<ArgumentException>(() => target.Evaluate([0, 0], buffer.AsSpan(0, 2), buffer));
        Assert.Throws<ArgumentException>(() => target.Evaluate(buffer.AsSpan(0, 2), gradient, buffer));
    }

    [Fact]
    public void InvalidPositionsAreRejectedAndDoNotContaminateTheNextEvaluation()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(Log(x));
        var target = model.Compile();
        var gradient = new double[1];
        foreach (var invalid in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Equal(double.NegativeInfinity, target.Evaluate([invalid], gradient));
            Assert.True(double.IsNaN(gradient[0]));
        }

        Assert.Equal(Math.Log(2), target.Evaluate([2], gradient));
        Assert.Equal(0.5, gradient[0]);
    }

    [Fact]
    public void SharedSubexpressionsAndDeepGraphsCompileOnceAndEvaluateConcurrently()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        var shared = x * x;
        Expr sum = shared;
        for (var i = 1; i < 10000; i++)
        {
            sum += shared;
        }

        model.AddLogDensity(sum);
        var target = model.Compile();
        Assert.Equal(2 * 10001, target.WorkspaceLength);
        Parallel.For(0, 16, i =>
        {
            var gradient = new double[1];
            Assert.Equal(10000.0 * i * i, target.Evaluate([i], gradient));
            Assert.Equal(20000.0 * i, gradient[0]);
        });
    }

    [Fact]
    public void LogisticDerivativeRetainsSmallPositiveTailValues()
    {
        var model = new Model();
        model.AddLogDensity(Logistic(model.FreeParameter("x")));
        var target = model.Compile();
        var gradient = new double[1];
        Assert.Equal(1, target.Evaluate([50], gradient));
        Assert.Equal(Math.Exp(-50), gradient[0]);
    }

    [Theory]
    [InlineData(-710)]
    [InlineData(-1000)]
    [InlineData(1000)]
    public void LogOfExpKeepsFiniteCoordinates(double point)
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(Log(Exp(x)));
        var gradient = new double[1];
        Assert.Equal(point, model.Compile().Evaluate([point], gradient));
        Assert.Equal(1, gradient[0]);
    }

    [Theory]
    [InlineData(-710)]
    [InlineData(-1000)]
    [InlineData(0)]
    [InlineData(37)]
    [InlineData(1000)]
    public void LogProbabilitiesRetainBothTails(double point)
    {
        var tail = Math.Exp(-Math.Abs(point));
        var logCorrection = point == 0 ? Math.Log(2) : tail;
        foreach (var success in new[] { true, false })
        {
            var model = new Model();
            var x = model.FreeParameter("x");
            var sign = success ? 1 : -1;
            var expected = Math.Min(0, sign * point) - logCorrection;
            var derivative = sign * (sign * point > 0 ? tail : 1) / (1 + tail);
            var fused = success ? LogLogistic(x) : Log1mLogistic(x);
            var composed = success ? Log(Logistic(x)) : Log(1 - Logistic(x));
            model.AddLogDensity(fused + composed);
            var gradient = new double[1];
            Assert.Equal(2 * expected, model.Compile().Evaluate([point], gradient));
            Assert.Equal(2 * derivative, gradient[0]);
        }
    }

    [Fact]
    public void LogProbabilitiesKeepBothTailsThroughLookups()
    {
        // The probabilities round to zero. Their logarithms and their slopes are still finite.
        foreach (var term in new Func<Expr, Expr>[]
        {
            x => Log(Gather(Exp(x), [1, 0, 1])),
            x => Log(Gather(Logistic(x), [1, 0, 1])),
            x => Log(1 - Gather(Logistic(-x), [1, 0, 1])),
            x => Log(Gather(1 - Gather(Logistic(-x), [1, 0]), [0, 1, 0])),
        })
        {
            var model = new Model();
            var x = model.FreeParameter("x", new Dimension("site", 2));
            model.AddLogDensity(Sum(term(x)));
            var gradient = new double[2];
            Assert.Equal(-2800, model.Compile().Evaluate([-800, -1000], gradient));
            Assert.Equal([1, 2], gradient);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4096)]
    public void AConstantDifferenceOrRatioLeavesOtherGradientsIntact(int count)
    {
        // The last term contributes one before the reverse pass reaches either cancellation.
        // Adding and subtracting the two large contributions separately would lose that one.
        var model = new Model();
        var x = model.FreeParameter("x", new Dimension("row", count));
        model.AddLogDensity(Sum((1e100 * (x - x)) + (x / x) + x));
        var target = model.Compile();
        var gradient = new double[count];
        var position = new double[count];
        Array.Fill(position, double.Epsilon);
        Assert.Equal(count, target.Evaluate(position, gradient));
        Assert.All(gradient, value => Assert.Equal(1, value));

        // The quotient still has to be defined in the forward pass.
        position[0] = 0;
        Assert.Equal(double.NegativeInfinity, target.Evaluate(position, gradient));
    }

    [Fact]
    public void DenominatorGradientSurvivesOverflowAndUnderflowInIntermediateRatios()
    {
        foreach (var x in new[] { 0d, double.Epsilon })
        {
            var model = new Model();
            var y = model.FreeParameter("y");
            model.AddLogDensity(Expr.Constant(x) / y);
            var gradient = new double[1];
            const double Denominator = 1e-309;
            var expected = x / Denominator;
            Assert.Equal(expected, model.Compile().Evaluate([Denominator], gradient));
            Assert.Equal(-expected / Denominator, gradient[0]);
        }

        var scaled = new Model();
        var denominator = scaled.FreeParameter("denominator");
        scaled.AddLogDensity(1e300 * (Expr.Constant(1e-300) / denominator));
        var partial = new double[1];
        Assert.Equal(0, scaled.Compile().Evaluate([1e100], partial));
        Assert.Equal(-1, partial[0] * 1e200, 12);
    }

    [Fact]
    public void ScalarLeftOperandsAccumulateAcrossBroadcasts()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        var y = model.FreeParameter("y", new Dimension("group", 2));
        model.AddLogDensity(Sum((x / y) - (x - y)));
        CheckGradient(model.Compile(), [2, 0.5, 3]);
    }

    [Fact]
    public void BothGaussianTargetsRejectAnInvalidPositionAndRecover()
    {
        var design = Design();
        ILogDensity[] targets = [Regression(design), new GaussianLinearDensity(design.AsTensorSpan(), GaussianExample.Y)];
        foreach (var target in targets)
        {
            var gradient = new double[2];
            foreach (var x in new[] { double.NaN, double.PositiveInfinity, double.MaxValue })
            {
                Assert.Equal(double.NegativeInfinity, target.Evaluate([0, x], gradient));
                Assert.All(gradient, g => Assert.True(double.IsNaN(g)));
                Assert.True(double.IsFinite(target.Evaluate([0, 0], gradient)));
                Assert.All(gradient, g => Assert.True(double.IsFinite(g)));
            }
        }
    }

    [Fact]
    public void ScaleErrorsIdentifyThePublicArgumentBeforeReservingAName()
    {
        var model = new Model();
        foreach (var scale in new[] { 0, -1, double.PositiveInfinity, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>("scale", () => model.Parameter("sd", new HalfNormal(scale)));
        }

        var design = Design();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var spec = new RegressionSpec(design, Response.Gaussian(GaussianExample.Y), Link.Identity);
        Assert.Throws<ArgumentOutOfRangeException>("standardDeviation", () => model.Observe("y", spec, beta, -1));
        model.Observe("y", spec, beta, model.Parameter("sd", new HalfNormal(1)));
    }

    [Fact]
    public void AGaussianRegressionWithoutAStandardDeviationSaysWhatIsMissing()
    {
        var design = Design();
        var spec = new RegressionSpec(design, Response.Gaussian(GaussianExample.Y), Link.Identity);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var update = model.SamplePrior(4, 1, TestContext.Current.CancellationToken).BeginUpdate();
        var fitted = update.FittedCoefficients("beta");
        Action[] calls =
        [
            () => model.Observe("y", spec, beta),
            () => model.Root.Observe("y", spec, beta),
            () => model.Outcome("y", spec, design, beta),
            () => update.Observe("y", spec, fitted),
            () => update.Outcome("y", spec, design, fitted),
        ];
        foreach (var call in calls)
        {
            var error = Assert.Throws<ArgumentNullException>("standardDeviation", call);
            Assert.Contains("Supply a standard deviation for a Gaussian response.", error.Message, StringComparison.Ordinal);
        }

        // A failed call leaves the name free.
        model.Observe("y", spec, beta, 1);
        update.Observe("y", spec, fitted, 1);
    }

    [Fact]
    public void EachOperatorTakesANumberOnEitherSide()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1), new Dimension("item", 2));
        (string Name, Expr Value, Func<double, double> Expected)[] cases =
        [
            ("add", x + 2.5, value => value + 2.5),
            ("added", 2.5 + x, value => 2.5 + value),
            ("subtract", x - 2.5, value => value - 2.5),
            ("subtracted", 2.5 - x, value => 2.5 - value),
            ("multiply", x * 2.5, value => value * 2.5),
            ("multiplied", 2.5 * x, value => 2.5 * value),
            ("divide", x / 2.5, value => value / 2.5),
            ("divided", 2.5 / x, value => 2.5 / value),
        ];
        foreach (var (name, value, _) in cases)
        {
            model.Deterministic(name, value);
        }

        var draws = model.SamplePrior(20, 5, TestContext.Current.CancellationToken);
        foreach (var (name, _, expected) in cases)
        {
            Assert.Equal(draws["x"].Draws(1).Select(expected), draws[name].Draws(1));
        }

        // The error names the operand that is not finite.
        Assert.Throws<ArgumentOutOfRangeException>("right", () => x + double.NaN);
        Assert.Throws<ArgumentOutOfRangeException>("right", () => x - double.NegativeInfinity);
        Assert.Throws<ArgumentOutOfRangeException>("right", () => x * double.NaN);
        Assert.Throws<ArgumentOutOfRangeException>("right", () => x / double.PositiveInfinity);
        Assert.Throws<ArgumentOutOfRangeException>("left", () => double.NaN + x);
        Assert.Throws<ArgumentOutOfRangeException>("left", () => double.PositiveInfinity - x);
        Assert.Throws<ArgumentOutOfRangeException>("left", () => double.NaN * x);
        Assert.Throws<ArgumentOutOfRangeException>("left", () => double.NegativeInfinity / x);
        Assert.Throws<ArgumentNullException>("left", () => (Expr)null! + 1.0);
    }

    private static DesignMatrix Design() =>
        new DesignMatrixBuilder().Intercept().Continuous("x", GaussianExample.X).Build();

    private static CompiledModel Regression(DesignMatrix design)
    {
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe("y", new RegressionSpec(design, Response.Gaussian(GaussianExample.Y), Link.Identity), beta,
            standardDeviation: 1);
        return model.Compile();
    }

    /// <summary>Compares each derivative with a central difference of the density.</summary>
    internal static void CheckGradient(CompiledModel target, double[] point, double tolerance = 1e-7)
    {
        const double Step = 1e-5;

        // NaN shows any value that an evaluation reads before it writes one.
        var workspace = Enumerable.Repeat(double.NaN, target.WorkspaceLength).ToArray();
        var gradient = new double[point.Length];
        var scratch = new double[point.Length];
        Assert.True(double.IsFinite(target.Evaluate(point, gradient, workspace)));
        for (var j = 0; j < point.Length; j++)
        {
            var x = point[j];
            point[j] = x + Step;
            var above = target.Evaluate(point, scratch, workspace);
            point[j] = x - Step;
            var below = target.Evaluate(point, scratch, workspace);
            point[j] = x;
            Assert.InRange(Math.Abs(((above - below) / (2 * Step)) - gradient[j]), 0, tolerance);
        }
    }
}
