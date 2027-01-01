// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.TestNumbers;

namespace Axiotypic.Statistics.Bayesian;

public sealed class NumericInputTests
{
    [Fact]
    public void EveryNumberTypeGivesTheResultsOfTheConvertedValues()
    {
        Check<int>([-1, 0, 2, 7], [3, -2, 1, 5], [-3, 1, 7]);
        Check<float>([-1.1f, 0.1f, 2.3f, 7.7f], [0.1f, -2.7f, 1e-3f, 5], [0.1f, 3.3f, -9]);
        Check<decimal>([-1.1m, 0.1m, 2.3m, 7.7m], [0.1m, -2.7m, 0.001m, 5], [0.1m, 3.3m, -9]);
        Check<long>([-1, 0, (1L << 53) + 1, 7], [3, -2, 1, 5], [(1L << 53) + 1, 1]);
        Check<double>([-1.1, 0.1, 2.3, 7.7], [0.1, -2.7, 1e-3, 5], [0.1, 3.3, -9]);
        Check<Half>([(Half)(-1), (Half)0.1, (Half)2, (Half)7], [(Half)3, (Half)0.3, (Half)1, (Half)5], [(Half)0.1]);
    }

    private static void Check<T>(T[] inputs, T[] observed, T[] query) where T : struct, INumberBase<T>
    {
        var x = Array.ConvertAll(inputs, double.CreateChecked);
        var y = Array.ConvertAll(observed, double.CreateChecked);
        var q = Array.ConvertAll(query, double.CreateChecked);

        Assert.Equal(Expr.Constant(y).Data, Expr.Constant(observed).Data);
        AssertSameDensity(
            (model, prior) => model.Observe("y", prior, y),
            (model, prior) => model.Observe("y", prior, observed));
        AssertSameDensity(
            (model, prior) => model.Scope("part").Observe("y", prior, y),
            (model, prior) => model.Scope("part").Observe("y", prior, observed));

        var scale = new Model();
        var length = scale.Parameter("length", new HalfNormal(1));
        var converted = scale.GaussianProcess("converted", x, length, 1, GaussianProcessKernel.Matern32, 1e-6);
        var generic = scale.GaussianProcess("generic", inputs, length, 1, GaussianProcessKernel.Matern32, jitter: 1e-6);
        Assert.Equal(converted.Values.Left!.Process!.Inputs, generic.Values.Left!.Process!.Inputs);
        Assert.Equal(converted.Values.Indices, generic.Values.Indices);
        Assert.Equal(converted.At(x).Indices, generic.At(inputs).Indices);

        var fit = GaussianProcess.Condition(x, y, 1.5, 2, 0.1, mean: 0.5, kernel: GaussianProcessKernel.Matern52);
        var other = GaussianProcess.Condition(inputs, observed, 1.5, 2, 0.1, mean: 0.5, kernel: GaussianProcessKernel.Matern52);
        Assert.Equal(fit.LogMarginalLikelihood, other.LogMarginalLikelihood);
        Assert.Equal(fit.Predict(q), other.Predict(query));
        AssertSame(fit.PredictLatent(q), other.PredictLatent(query));
        AssertSame(fit.PredictObservations(q), other.PredictObservations(query));
        AssertSame(fit.PredictJointLatent(q), other.PredictJointLatent(query));
        AssertSame(fit.PredictJointObservations(q), other.PredictJointObservations(query));

        // The two argument types can differ.
        Assert.Equal(fit.LogMarginalLikelihood, GaussianProcess.Condition(inputs, y, 1.5, 2, 0.1, 0.5,
            GaussianProcessKernel.Matern52).LogMarginalLikelihood);

        var first = Marginal(model => model.ObserveGaussianProcess("y", x, y, 1.5,
            model.Parameter("v", new HalfNormal(1)), 0.1, jitter: 1e-9));
        var second = Marginal(model =>
            model.ObserveGaussianProcess("y", inputs, observed, 1.5, model.Parameter("v", new HalfNormal(1)), 0.1,
                jitter: 1e-9));
        Assert.Equal(Density(first), Density(second));
        var token = TestContext.Current.CancellationToken;
        var a = first.PredictGaussianProcess("y", first.SamplePrior(5, 3, token), q, seed: 8, cancellationToken: token);
        var b = second.PredictGaussianProcess("y", second.SamplePrior(5, 3, token), query, seed: 8, cancellationToken: token);
        string[] names = ["mean", "latentVariance", "observationVariance", "latent", "observed"];
        Assert.Equal(names.Order(), a.Variables.Select(variable => variable.Name).Order());
        Assert.All(a.Quantities, quantity =>
            Assert.Equal(quantity.Draws(), b.GetQuantity(quantity.Variable.Name, quantity.Element).Draws()));
    }

    [Fact]
    public void IntegerDaysAndFloatMeasurementsGiveTheSameJointDensityAsDoubles()
    {
        int[] days = [0, 1, 2, 3];
        float[] change = [1f, 0.2f, -0.7f, -0.4f];
        var trend = new Model();
        var length = trend.Parameter("length", new HalfNormal(1));
        trend.ObserveGaussianProcess("trend", days, change, length, variance: 1, noiseVariance: 0.1);

        var converted = new Model();
        var scale = converted.Parameter("length", new HalfNormal(1));
        converted.ObserveGaussianProcess("trend", [0d, 1, 2, 3], Array.ConvertAll(change, double.CreateChecked),
            scale, variance: 1, noiseVariance: 0.1);
        Assert.Equal(Density(converted), Density(trend));
    }

    [Fact]
    public void UpdatesGiveTheResultsOfTheConvertedValues()
    {
        Check<int>([1, 4]);
        Check<float>([0.1f, 1.7f]);
        Check<decimal>([0.1m, 1.7m]);

        static void Check<T>(T[] batch) where T : struct, INumberBase<T>
        {
            var model = new Model();
            var mean = model.Parameter("mean", new Normal(0, 1));
            model.Observe("y", new Normal(mean, 1), [1, 2.5]);
            var fit = model.Sample(new NutsOptions(3) { Chains = 1, Draws = 50, Warmup = 50 },
                cancellationToken: TestContext.Current.CancellationToken);
            var expected = fit.BeginUpdate();
            expected.RetainAll();
            expected.Observe("next", new Normal(expected.Fitted("mean"), 1), Array.ConvertAll(batch, double.CreateChecked));
            var actual = fit.BeginUpdate();
            actual.RetainAll();
            actual.Observe("next", new Normal(actual.Fitted("mean"), 1), batch);
            var token = TestContext.Current.CancellationToken;
            Assert.Equal(expected.Update(cancellationToken: token).Weights(), actual.Update(cancellationToken: token).Weights());
        }
    }

    [Fact]
    public void CollectionExpressionsMatchArraysOfOtherTypes()
    {
        Assert.Equal([1, 2], Expr.Constant([1, 2]).Data!);
        Assert.Equal([1, 2.5], Expr.Constant([1, 2.5]).Data!);
        Assert.Equal([0.1], Expr.Constant([0.1m]).Data!);
        Assert.Throws<ArgumentException>("values", () => Expr.Constant([]));
        Assert.Throws<ArgumentException>("values", () => Expr.Constant(Array.Empty<int>()));

        var density = Observed(new Normal(0, 1), (model, prior) => model.Observe("y", prior, [1, 2]));
        Assert.Equal(density, Observed(new Normal(0, 1), (model, prior) => model.Observe("y", prior, new[] { 1, 2 })));
        Assert.Equal(density, Observed(new Normal(0, 1), (model, prior) => model.Root.Observe("y", prior, [1, 2])));
        Assert.Equal(Observed(new Normal(0, 1), (model, prior) => model.Observe("y", prior, [1, 2.5])),
            Observed(new Normal(0, 1), (model, prior) => model.Observe("y", prior, [1f, 2.5f])));

        var fit = GaussianProcess.Condition([0, 1], [1, -1.5], 1, 1, 0.1);
        Assert.Equal(fit.LogMarginalLikelihood,
            GaussianProcess.Condition(new[] { 0, 1 }, new[] { 1m, -1.5m }, 1, 1, 0.1).LogMarginalLikelihood);
        Assert.Equal(fit.Predict(new[] { 1, 2 }), fit.Predict([1, 2]));
        AssertSame(fit.PredictLatent(new[] { 1, 2 }), fit.PredictLatent([1, 2]));
        AssertSame(fit.PredictObservations(new[] { 1, 2 }), fit.PredictObservations([1, 2]));
        AssertSame(fit.PredictJointLatent(new[] { 1, 2 }), fit.PredictJointLatent([1, 2]));
        AssertSame(fit.PredictJointObservations(new[] { 1, 2 }), fit.PredictJointObservations([1, 2]));
        Assert.Throws<ArgumentException>("query", () => fit.Predict([]));

        var model = new Model();
        var curve = model.GaussianProcess("curve", [0, 1], 1, 1);
        Assert.Equal(curve.At(new[] { 1 }).Indices, curve.At([1]).Indices);
        model.ObserveGaussianProcess("y", [0, 1], [1, 2.5], 1, 1, 0.1);
        var token = TestContext.Current.CancellationToken;
        var draws = model.SamplePrior(2, 1, token);
        Assert.Equal(model.PredictGaussianProcess("y", draws, new[] { 3 }, cancellationToken: token)["mean"].Draws(),
            model.PredictGaussianProcess("y", draws, [3], cancellationToken: token)["mean"].Draws());
    }

    [Fact]
    public void CollectionExpressionsChooseTheDoubleMethod()
    {
        // [0, float.NaN] fits both methods, and only the generic one reports an index.
        var model = new Model();
        var distribution = new Normal(model.Parameter("mean", new Normal(0, 1)), 1);
        var curve = model.GaussianProcess("curve", [0, 1], 1, 1);
        model.ObserveGaussianProcess("process", [0, 1], [1, 2.5], 1, 1, 0.1);
        var token = TestContext.Current.CancellationToken;
        var draws = model.SamplePrior(2, 1, token);
        var update = draws.BeginUpdate();
        var fit = GaussianProcess.Condition([0, 1], [1, 2.5], 1, 1, 0.1);
        CheckDouble(() => Expr.Constant([0, float.NaN]));
        CheckDouble(() => model.Observe("y", distribution, [0, float.NaN]));
        CheckDouble(() => model.Root.Observe("y", distribution, [0, float.NaN]));
        CheckDouble(() => update.Observe("y", new Normal(0, 1), [0, float.NaN]));
        CheckDouble(() => curve.At([0, float.NaN]));
        CheckDouble(() => model.GaussianProcess("y", [0, float.NaN], 1, 1));
        CheckDouble(() => model.ObserveGaussianProcess("y", [0, 1], [0, float.NaN], 1, 1, 0.1));
        CheckDouble(() => model.PredictGaussianProcess("process", draws, [0, float.NaN], cancellationToken: token));
        CheckDouble(() => GaussianProcess.Condition([0, float.NaN], [0, 1], 1, 1, 0.1));
        CheckDouble(() => fit.Predict([0, float.NaN]));
        CheckDouble(() => fit.PredictLatent([0, float.NaN]));
        CheckDouble(() => fit.PredictObservations([0, float.NaN]));
        CheckDouble(() => fit.PredictJointLatent([0, float.NaN]));
        CheckDouble(() => fit.PredictJointObservations([0, float.NaN]));

        static void CheckDouble(Action call) =>
            Assert.DoesNotContain("index", Assert.Throws<ArgumentException>(call).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ConversionRoundsLargeIntegersAndDecimals()
    {
        Assert.Equal([9007199254740992], Expr.Constant([(1L << 53) + 1]).Data!);
        Assert.Equal([0.1], Expr.Constant([0.1000000000000000055511151231m]).Data!);
    }

    [Fact]
    public void InvalidValuesNameTheArgumentAndChangeNothing()
    {
        Check(float.NaN);
        Check(float.PositiveInfinity);
        Check(float.NegativeInfinity);
        Check(Half.NaN);
        Check(double.NaN);
        Check(double.PositiveInfinity);
        Check(NaInt<int>.Na);
        Check(NaFloat<float>.Na);
        Check(BigInteger.Pow(10, 400));
        Check(-BigInteger.Pow(10, 400));
        // These two round to a finite double, but they are outside its range.
        Check(new BigInteger(double.MaxValue) + 1);
        Check(new BigInteger(double.MinValue) - 1);
        Check(new Complex(1, 1));
        // The conversion itself throws for this one.
        var error = Check(new UnconvertibleNumber(2));
        Assert.IsType<OverflowException>(error.InnerException);
        // This one declines, so double.CreateChecked reports that it has no conversion.
        Assert.IsType<NotSupportedException>(Check(new UnconvertibleNumber(3)).InnerException);

        static ArgumentException Check<T>(T bad) where T : struct, INumberBase<T>
        {
            T[] good = [T.Zero, T.One];
            T[] values = [T.Zero, bad];
            var model = new Model();
            var mean = model.Parameter("mean", new Normal(0, 1));
            var curve = model.GaussianProcess("curve", good, 1, 1);
            model.ObserveGaussianProcess("process", good, good, 1, 1, 0.1);
            var token = TestContext.Current.CancellationToken;
            var draws = model.SamplePrior(2, 1, token);
            var before = Density(model);
            var distribution = new Normal(mean, 1);

            // A name that a failed call used stays free.
            var error = Assert.Throws<ArgumentException>("observed", () => model.Observe("y", distribution, values));
            Assert.Contains("index 1", error.Message, StringComparison.Ordinal);
            Assert.Throws<ArgumentException>("observed", () => model.Root.Observe("y", distribution, values));
            Assert.Throws<ArgumentException>("inputs", () => model.GaussianProcess("y", values, 1, 1));
            Assert.Throws<ArgumentException>("inputs", () => model.ObserveGaussianProcess("y", values, good, 1, 1, 1));
            Assert.Throws<ArgumentException>("observed", () => model.ObserveGaussianProcess("y", good, values, 1, 1, 1));
            Assert.Throws<ArgumentException>("query", () => model.PredictGaussianProcess("process", draws, values,
                cancellationToken: token));
            Assert.Throws<ArgumentException>("inputs", () => curve.At(values));
            Assert.Equal(before, Density(model));
            model.Observe("y", distribution, good);
            Assert.NotEqual(before, Density(model));

            Assert.Throws<ArgumentException>("values", () => Expr.Constant(values));
            Assert.Throws<ArgumentException>("inputs", () => GaussianProcess.Condition(values, good, 1, 1, 1));
            Assert.Throws<ArgumentException>("observed", () => GaussianProcess.Condition(good, values, 1, 1, 1));
            var fit = GaussianProcess.Condition(good, good, 1, 1, 1);
            Assert.Throws<ArgumentException>("query", () => fit.Predict(values));
            Assert.Throws<ArgumentException>("query", () => fit.PredictLatent(values));
            Assert.Throws<ArgumentException>("query", () => fit.PredictObservations(values));
            Assert.Throws<ArgumentException>("query", () => fit.PredictJointLatent(values));
            Assert.Throws<ArgumentException>("query", () => fit.PredictJointObservations(values));

            var update = draws.BeginUpdate();
            update.Retain("mean");
            var evidence = new Normal(update.Fitted("mean"), 1);
            Assert.Throws<ArgumentException>("observed", () => update.Observe("next", evidence, values));
            update.Observe("next", evidence, good);
            var clean = draws.BeginUpdate();
            clean.Retain("mean");
            clean.Observe("next", new Normal(clean.Fitted("mean"), 1), good);
            Assert.Equal(clean.Update(cancellationToken: token).Weights(), update.Update(cancellationToken: token).Weights());
            return error;
        }
    }

    [Fact]
    public void DoublePredictionsAllocateOnlyTheirResultsAndScratch()
    {
        double[] x = [0, 1, 2, 3];
        var fit = GaussianProcess.Condition(x, x, 1, 1, 0.1);
        // One array holds the means and one the covariances with the training inputs. Optimized code can need less.
        var array = AllocationCounter.Allocated(() => new double[x.Length]);
        Assert.InRange(AllocationCounter.Allocated(() => fit.Predict(x)), 1, 2 * array);
    }

    [Fact]
    public void GenericCodeDoesNotCopyADoubleQuery()
    {
        double[] x = [0, 1, 2, 3];
        var fit = GaussianProcess.Condition(x, x, 1, 1, 0.1);
        var model = new Model();
        model.Parameter("mean", new Normal(0, 1));
        model.ObserveGaussianProcess("process", x, x, 1, 1, 0.1);
        var token = TestContext.Current.CancellationToken;
        var draws = model.SamplePrior(2, 1, token);
        var query = new double[400];
        AssertNoCopy(() => fit.Predict(query), () => Predict(query));
        AssertNoCopy(() => fit.PredictLatent(query), () => PredictLatent(query));
        AssertNoCopy(() => fit.PredictObservations(query), () => PredictObservations(query));
        AssertNoCopy(() => fit.PredictJointLatent(query), () => PredictJointLatent(query));
        AssertNoCopy(() => fit.PredictJointObservations(query), () => PredictJointObservations(query));
        AssertNoCopy(() => model.PredictGaussianProcess("process", draws, query, cancellationToken: token),
            () => PredictProcess(query));

        // Overload priority cannot reach these calls, because T is not known where they compile.
        object Predict<T>(T[] q) where T : struct, INumberBase<T> => fit.Predict(q);
        object PredictLatent<T>(T[] q) where T : struct, INumberBase<T> => fit.PredictLatent(q);
        object PredictObservations<T>(T[] q) where T : struct, INumberBase<T> => fit.PredictObservations(q);
        object PredictJointLatent<T>(T[] q) where T : struct, INumberBase<T> => fit.PredictJointLatent(q);
        object PredictJointObservations<T>(T[] q) where T : struct, INumberBase<T> => fit.PredictJointObservations(q);
        object PredictProcess<T>(T[] q) where T : struct, INumberBase<T> =>
            model.PredictGaussianProcess("process", draws, q, cancellationToken: token);

        // The runtime can compile a method again between two calls, and the new code can allocate a little less or more.
        // A copy of this query takes 3,200 bytes, far more than that.
        void AssertNoCopy(Func<object> direct, Func<object> generic) =>
            Assert.InRange(AllocationCounter.Allocated(generic) - AllocationCounter.Allocated(direct), long.MinValue,
                query.Length * sizeof(double) / 2);
    }

    [Fact]
    public void TheLargestDoublesAreInRangeAsIntegers()
    {
        BigInteger[] ends = [new(double.MaxValue), new(double.MinValue)];
        Assert.Equal([double.MaxValue, double.MinValue], Expr.Constant(ends).Data!);
    }

    private static void AssertSame(GaussianProcessPrediction expected, GaussianProcessPrediction actual)
    {
        Assert.Equal(expected.Mean, actual.Mean);
        Assert.Equal(expected.Variance, actual.Variance);
    }

    private static void AssertSameDensity(Action<Model, Normal> expected, Action<Model, Normal> actual) =>
        Assert.Equal(Observed(null, expected), Observed(null, actual));

    private static double[] Observed(Normal? likelihood, Action<Model, Normal> observe)
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        observe(model, likelihood ?? new Normal(mean, 1.5));
        return Density(model);
    }

    private static Model Marginal(Action<Model> observe)
    {
        var model = new Model();
        observe(model);
        return model;
    }

    // The log density and then its gradient, away from the origin.
    private static double[] Density(Model model)
    {
        var target = model.Compile();
        var position = new double[target.CoordinateCount];
        Array.Fill(position, 0.3);
        var gradient = new double[position.Length];
        return [target.Evaluate(position, gradient), .. gradient];
    }
}
