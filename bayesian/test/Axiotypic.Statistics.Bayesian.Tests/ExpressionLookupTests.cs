// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ExpressionLookupTests
{
    private static readonly double[] s_dose = [0, 1, 0, 1, 0, 1];
    private static readonly int[] s_codes = [0, 0, 1, 1, 2, 2];

    private static GroupIndex<string> Clinics() => GroupIndex.Create(
        Series.Create(["A", "A", "B", "B", "C", "C"], name: "clinic"), ["A", "B", "C"]);

    [Fact]
    public void TheShortFormsGiveTheSameDensityGradientAndDrawsAsTheExplicitOnes()
    {
        var clinic = Clinics();
        var model = new Model();
        var a = model.ParameterBy("a", new Normal(0, 1.5), clinic);
        var b = model.Parameter("b", new Normal(0, 1));
        Observe(model, a[clinic] + (b * s_dose));
        model.Deterministic("C less A", a[2] - a[0]);
        model.Deterministic("reversed", a[[2, 1, 0]]);

        var reference = new Model();
        var c = reference.Parameter("a", new Normal(0, 1.5), Dimension.ForGroups(clinic));
        var d = reference.Parameter("b", new Normal(0, 1));
        Observe(reference, ByRow(clinic, c) + (d * Expr.Constant(s_dose)));
        reference.Deterministic("C less A", Gather(c, [2]) - Gather(c, [0]));
        reference.Deterministic("reversed", Gather(c, [2, 1, 0]));

        double[] position = [0.4, -0.2, -1.1, 0.7];
        var gradient = new double[4];
        var expected = new double[4];
        Assert.Equal(reference.Compile().Evaluate(position, expected), model.Compile().Evaluate(position, gradient));
        Assert.Equal(expected, gradient);

        var token = TestContext.Current.CancellationToken;
        var options = new NutsOptions(12) { Chains = 2, Warmup = 100, Draws = 50 };
        var fit = model.Sample(options, cancellationToken: token);
        var explicitFit = reference.Sample(options, cancellationToken: token);
        Assert.Equal(explicitFit.Summary(cancellationToken: token).Select(row => (row.Name, row.Mean, row.Lower, row.Upper)),
            fit.Summary(cancellationToken: token).Select(row => (row.Name, row.Mean, row.Lower, row.Upper)));
        foreach (var variable in explicitFit.Variables)
        {
            for (var i = 0; i < variable.Length; i++)
            {
                Assert.Equal(variable.Draws(i), fit[variable.Name].Draws(i));
            }
        }

        static void Observe(Model model, Expr logOdds) =>
            model.Observe("improved", new Binomial(Logistic(logOdds)), Response.Binomial([3, 6, 4, 9, 2, 5], 12));
    }

    [Fact]
    public void EachLookupReadsTheElementsAtItsPositions()
    {
        var clinic = Clinics();
        var model = new Model();
        var a = model.ParameterBy("a", new Normal(0, 1), clinic);
        (string Name, Expr Value, int[] Elements)[] cases =
        [
            ("rows", a[clinic], s_codes),
            ("mapped", a[clinic.Map(["C", "A"])], [2, 0]),
            ("scaled", (2 * a)[clinic] / 2, s_codes),
            ("first", a[0], [0]),
            ("last", a[^1], [2]),
            ("codes", a[s_codes], s_codes),
            ("repeated", a[[1, 1, 0]], [1, 1, 0]),
        ];
        foreach (var (name, value, elements) in cases)
        {
            Assert.Equal(elements.Length, value.Length);
            model.Deterministic(name, value);
        }

        var draws = model.SamplePrior(20, 5, TestContext.Current.CancellationToken);
        foreach (var (name, _, elements) in cases)
        {
            for (var i = 0; i < elements.Length; i++)
            {
                Assert.Equal(draws["a"].Draws(elements[i]), draws[name].Draws(i));
            }
        }
    }

    [Fact]
    public void ALookupRefusesAnyGroupingButItsOwn()
    {
        var clinic = Clinics();
        var model = new Model();
        var a = model.ParameterBy("a", new Normal(0, 1), clinic);
        var block = GroupIndex.Create(Series.Create([1, 2, 3, 1, 2, 3], name: "block"), [1, 2, 3]);

        // The other groupings have as many levels, or even the same keys. The codes alone would be accepted.
        Assert.Equal(6, a[block.Codes].Length);
        Assert.Throws<ArgumentException>("groups", () => a[block]);
        Assert.Throws<ArgumentException>("groups", () => a[Clinics()]);

        // These values have three elements, but no grouping declared them.
        var plain = model.Parameter("plain", new Normal(0, 1), new Dimension("clinic", 3));
        Assert.Throws<ArgumentException>("groups", () => plain[clinic]);
        Assert.Throws<ArgumentException>("groups", () => a[clinic][clinic]);
        Assert.Throws<ArgumentNullException>("groups", () => a[(GroupIndex)null!]);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void AnIndexOutOfRangeNamesTheParameterOfTheIndexer(int position)
    {
        var a = new Model().ParameterBy("a", new Normal(0, 1), Clinics());
        Assert.Throws<ArgumentOutOfRangeException>("index", () => a[position]);
        Assert.Throws<ArgumentOutOfRangeException>("indices", () => a[[0, position]]);
        Assert.Throws<ArgumentOutOfRangeException>("indices", () => a[[]]);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => a[^4]);
    }

    [Fact]
    public void EachOperatorTakesAnArrayOnEitherSide()
    {
        double[] numbers = [2, -0.5, 8];
        double[] original = [.. numbers];
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1), new Dimension("item", 3));
        (string Name, Expr Value, Func<double, double, double> Expected)[] cases =
        [
            ("add", x + numbers, (value, number) => value + number),
            ("added", numbers + x, (value, number) => number + value),
            ("subtract", x - numbers, (value, number) => value - number),
            ("subtracted", numbers - x, (value, number) => number - value),
            ("multiply", x * numbers, (value, number) => value * number),
            ("multiplied", numbers * x, (value, number) => number * value),
            ("divide", x / numbers, (value, number) => value / number),
            ("divided", numbers / x, (value, number) => number / value),
        ];
        foreach (var (name, value, _) in cases)
        {
            model.Deterministic(name, value);
        }

        // One value on either side pairs with every element on the other.
        model.Deterministic("broadcast", x[0] * numbers);
        model.Deterministic("single", x * new double[] { 3 });

        // The expressions keep copies.
        Array.Clear(numbers);
        var draws = model.SamplePrior(20, 5, TestContext.Current.CancellationToken);
        for (var i = 0; i < 3; i++)
        {
            var values = draws["x"].Draws(i);
            foreach (var (name, _, expected) in cases)
            {
                Assert.Equal(values.Select(value => expected(value, original[i])), draws[name].Draws(i));
            }

            Assert.Equal(draws["x"].Draws(0).Select(value => value * original[i]), draws["broadcast"].Draws(i));
            Assert.Equal(values.Select(value => value * 3), draws["single"].Draws(i));
        }
    }

    [Fact]
    public void AnOperatorNamesTheArrayThatItRefuses()
    {
        var x = new Model().Parameter("x", new Normal(0, 1), new Dimension("item", 3));
        Assert.Throws<ArgumentNullException>("right", () => x + (double[])null!);
        Assert.Throws<ArgumentNullException>("right", () => x - (double[])null!);
        Assert.Throws<ArgumentNullException>("right", () => x * (double[])null!);
        Assert.Throws<ArgumentNullException>("right", () => x / (double[])null!);
        Assert.Throws<ArgumentNullException>("left", () => (double[])null! + x);
        Assert.Throws<ArgumentNullException>("left", () => (double[])null! - x);
        Assert.Throws<ArgumentNullException>("left", () => (double[])null! * x);
        Assert.Throws<ArgumentNullException>("left", () => (double[])null! / x);
        Assert.Throws<ArgumentNullException>("left", () => (Expr)null! + new double[] { 1 });
        foreach (var bad in new double[][] { [], [1, double.NaN, 3], [double.PositiveInfinity, 2, 3] })
        {
            Assert.Throws<ArgumentException>("right", () => x + bad);
            Assert.Throws<ArgumentException>("right", () => x - bad);
            Assert.Throws<ArgumentException>("right", () => x * bad);
            Assert.Throws<ArgumentException>("right", () => x / bad);
            Assert.Throws<ArgumentException>("left", () => bad + x);
            Assert.Throws<ArgumentException>("left", () => bad - x);
            Assert.Throws<ArgumentException>("left", () => bad * x);
            Assert.Throws<ArgumentException>("left", () => bad / x);
        }

        double[] wrong = [1, 2];
        Assert.Throws<ArgumentException>(() => x + wrong);
        Assert.Throws<ArgumentException>(() => wrong / x);
    }

    [Fact]
    public void ParameterByDeclaresOneValuePerGroupInAModelAScopeAndAnUpdate()
    {
        var token = TestContext.Current.CancellationToken;
        var clinic = Clinics();
        var model = new Model();
        model.ParameterBy("a", new Normal(0, 1), clinic);
        var scoped = model.Scope("site").ParameterBy("a", new HalfNormal(1), clinic);
        model.Deterministic("rows", scoped[clinic]);
        var reference = new Model();
        reference.Parameter("a", new Normal(0, 1), Dimension.ForGroups(clinic));
        reference.Scope("site").Parameter("a", new HalfNormal(1), Dimension.ForGroups(clinic));
        var draws = model.SamplePrior(50, 3, token);
        var expected = reference.SamplePrior(50, 3, token);
        Assert.Equal(["a[A]", "a[B]", "a[C]", "site.a[A]", "site.a[B]", "site.a[C]"],
            draws.Summary(cancellationToken: token).Select(row => row.Name).Take(6));
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(expected["a"].Draws(i), draws["a"].Draws(i));
            Assert.Equal(expected["site.a"].Draws(i), draws["site.a"].Draws(i));
        }

        // The new values have the old ones as their means. Each evidence row then reads the value of its clinic.
        double[] Weights(Func<UpdateModel, Expr, Expr> declare, Func<Expr, Expr> rows)
        {
            var update = draws.BeginUpdate();
            var next = declare(update, update.Retain("a"));
            update.Observe("y", new Normal(rows(next), 1), [0.5, 1, -1, 0, 2, 1]);
            return update.Update(seed: 4, cancellationToken: token).Weights();
        }

        var weights = Weights((update, a) => update.ParameterBy("next", new Normal(a, 0.5), clinic), next => next[clinic]);
        Assert.Equal(Weights((update, a) => update.Parameter("next", new Normal(a, 0.5), Dimension.ForGroups(clinic)),
            next => ByRow(clinic, next)), weights);
        Assert.True(weights.Distinct().Count() > 1);

        Assert.Throws<ArgumentNullException>("groups", () => model.ParameterBy("b", new Normal(0, 1), null!));
        Assert.Throws<ArgumentNullException>("groups", () => model.Root.ParameterBy("b", new Normal(0, 1), null!));
        Assert.Throws<ArgumentNullException>("groups", () => draws.BeginUpdate().ParameterBy("b", new Normal(0, 1), null!));
        Assert.Throws<ArgumentNullException>("prior", () => model.ParameterBy("b", null!, clinic));
        Assert.Throws<ArgumentException>("name", () => model.ParameterBy("a", new Normal(0, 1), clinic));

        // The failed calls leave the name free.
        model.ParameterBy("b", new Normal(0, 1), clinic);
    }

    [Fact]
    public void ZeroLeavesASumUnchangedInEveryModel()
    {
        Assert.Equal(1, Expr.Zero.Length);
        foreach (var scale in new[] { 1d, 2 })
        {
            var model = new Model();
            var x = model.ParameterBy("x", new Normal(0, scale), Clinics());
            model.Deterministic("sum", Expr.Zero + x);
            model.Deterministic("zero", Expr.Zero);
            var draws = model.SamplePrior(10, 5, TestContext.Current.CancellationToken);
            Assert.Equal(draws["x"].Draws(2), draws["sum"].Draws(2));
            Assert.All(draws["zero"].Draws(), value => Assert.Equal(0, value));
        }
    }
}
