// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks that a distribution never pairs two elements with different names from the same list.</summary>
public sealed class ElementOrderTests
{
    private static readonly string[] s_names = ["a", "b", "c"];
    private static readonly string[] s_reversed = ["c", "b", "a"];
    private static readonly int[] s_reverse = [2, 1, 0];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Each input of each prior, with whether the input and the new parameter have group keys.</summary>
    public static TheoryData<string, bool, bool> Inputs()
    {
        var data = new TheoryData<string, bool, bool>();
        foreach (var input in new[] { "mean", "standardDeviation", "scale", "logMean", "logStandardDeviation", "alpha", "beta" })
        {
            data.Add(input, false, false);
            data.Add(input, true, false);
            data.Add(input, false, true);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Inputs))]
    public void APriorRefusesAnInputInAnotherOrder(string input, bool inputHasKeys, bool parameterHasKeys)
    {
        var model = new Model();
        var x = model.Parameter("x", new LogNormal(0, 1), Create(s_names, inputHasKeys));
        var batch = model.SamplePrior(4, 1, Token).BeginUpdate();
        var retained = batch.Retain("x");
        var same = Create(s_names, parameterHasKeys);
        var other = Create(s_reversed, parameterHasKeys);
        Func<string, Expr, Dimension, Expr>[] places =
        [
            (name, value, dimension) => model.Parameter(name, Prior(input, value), dimension),
            (name, value, dimension) => model.Scope("part").Parameter(name, Prior(input, value), dimension),
            (name, value, dimension) => batch.Parameter(name, Prior(input, value), dimension),
        ];
        foreach (var (declare, value) in places.Zip([x, x, retained]))
        {
            // A calculation keeps the names of the parameter in it.
            foreach (var wrong in new[] { value, Functions.Exp(0.5 * value) })
            {
                var error = Assert.Throws<ArgumentException>("prior", () => declare("y", wrong, other));
                Assert.Contains($"'{input}'", error.Message, StringComparison.Ordinal);
                Assert.Contains("Functions.Gather", error.Message, StringComparison.Ordinal);
            }

            // The failed name is still free. Gather gives the order of the new parameter.
            declare("y", Functions.Gather(value, s_reverse), other);
            declare("same", value, same);
        }

        Assert.Equal(["x", "y", "same", "part.y", "part.same"], model.Compile().Parameters.Select(p => p.Name));
        Assert.Equal(["x", "y", "same"], batch.Update(seed: 2, cancellationToken: Token).Variables.Select(v => v.Name));
    }

    [Fact]
    public void AFailedDeclarationLeavesTheDensityUnchanged()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1), new Dimension("site", s_names));
        double[] point = [0.3, -0.4, 1.2];
        var expected = model.Compile().Evaluate(point, new double[3]);
        Assert.Throws<ArgumentException>("prior", () => model.Parameter("y", new Normal(x, 1), new Dimension("site", s_reversed)));
        var after = model.Compile();
        Assert.Equal(3, after.CoordinateCount);
        Assert.Equal(expected, after.Evaluate(point, new double[3]));
    }

    [Fact]
    public void OnlyTheSameNamesInAnotherOrderAreRefused()
    {
        var model = new Model();
        var x = model.Parameter("x", new HalfNormal(1), new Dimension("site", s_names));
        var plain = model.Parameter("plain", new HalfNormal(1), new Dimension("site", 3));
        var groups = GroupIndex.Create(Series.Create(s_names, name: "site"), s_names);
        var effect = model.Parameter("effect", new HalfNormal(1), Dimension.ForGroups(groups));
        var different = new Dimension("item", ["d", "e", "f"]);
        var overlap = new Dimension("item", ["c", "b", "d"]);
        var capitals = new Dimension("item", ["C", "B", "A"]);
        var unnamed = new Dimension("item", 3);
        var i = 0;
        foreach (var dimension in new[] { different, overlap, capitals, unnamed })
        {
            foreach (var input in new[] { x, plain })
            {
                model.Parameter($"p{i++}", new Normal(input, input), dimension);
            }

            model.Parameter($"p{i++}", new Normal(effect, 1), dimension);
        }

        // One value applies to every element, whatever names it was calculated from.
        var reversed = new Dimension("site", s_reversed);
        model.Parameter("total", new Normal(Functions.Sum(x), 1), reversed);
        model.Parameter("first", new Normal(Functions.Gather(x, [0]), 1), reversed);
        model.Parameter("fixed", new Normal(Expr.Constant([1, 2, 3]), 1), reversed);
        model.Parameter("free", new Normal(plain, 1), reversed);
        model.Parameter("group", new Normal(effect, effect), Dimension.ForGroups(groups));
        Assert.Equal(20, model.Compile().Parameters.Count);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TwoInputsOfOneDistributionNeedOneOrder(bool firstHasKeys, bool secondHasKeys)
    {
        var model = new Model();
        var first = model.Parameter("first", new HalfNormal(1), Create(s_names, firstHasKeys));
        var second = model.Parameter("second", new HalfNormal(1), Create(s_reversed, secondHasKeys));
        var batch = model.SamplePrior(4, 1, Token).BeginUpdate();
        var (oldFirst, oldSecond) = (batch.Fitted("first"), batch.Fitted("second"));
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 2, 3]), Link.Identity);
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var counts = Response.Binomial([1, 2, 3], 5);
        double[] y = [1, 2, 3];
        double[] shares = [0.2, 0.3, 0.4];

        foreach (var (parameter, inputs, declare) in new (string, string, Action<Expr, Expr>)[]
        {
            ("distribution", "'mean' and 'standardDeviation'", (a, b) => model.Observe("y", new Normal(a, b), y)),
            ("distribution", "'mean' and 'standardDeviation'", (a, b) => model.Scope("part").Observe("y", new Normal(a, b), y)),
            ("distribution", "'logMean' and 'logStandardDeviation'", (a, b) => model.Observe("amounts", new LogNormal(a, b), y)),
            ("distribution", "'alpha' and 'beta'", (a, b) => model.Observe("shares", new Beta(a, b), shares)),
            ("distribution", "'alpha' and 'beta'", (a, b) => model.Scope("part").Observe("shares", new Beta(a, b), shares)),
            ("distribution", "'alpha' and 'beta'", (a, b) => model.Observe("counts", new BetaBinomial(a, b), counts)),
            ("distribution", "'mean' and 'standardDeviation'", (a, b) => model.Outcome("next", new Normal(a, b), 3)),
            ("distribution", "'logMean' and 'logStandardDeviation'", (a, b) => model.Outcome("next amounts", new LogNormal(a, b), 3)),
            ("distribution", "'alpha' and 'beta'", (a, b) => model.Outcome("next shares", new Beta(a, b), 3)),
            ("distribution", "'alpha' and 'beta'", (a, b) => model.Outcome("more", new BetaBinomial(a, b), [5, 5, 5])),
            ("standardDeviation", "'mean' and 'standardDeviation'",
                (a, b) => model.Observe("rows", spec, beta, standardDeviation: b, additionalPredictor: a)),
            ("prior", "'mean' and 'standardDeviation'", (a, b) => model.Parameter("z", new Normal(a, b), new Dimension("item", 3))),
        })
        {
            Check(parameter, inputs, declare, first, second);
        }

        Check("distribution", "'mean' and 'standardDeviation'", (a, b) => batch.Observe("y", new Normal(a, b), y), oldFirst, oldSecond);
        Check("distribution", "'alpha' and 'beta'", (a, b) => batch.Observe("shares", new Beta(a, b), shares), oldFirst, oldSecond);
        Check("distribution", "'logMean' and 'logStandardDeviation'", (a, b) => batch.Outcome("amounts", new LogNormal(a, b), 3), oldFirst, oldSecond);

        // Arithmetic pairs by position, and no distribution compares the parts of one input.
        model.Observe("sum", new Normal(first + second, 1), y);
        Assert.NotNull(model.Compile());

        static void Check(string parameter, string inputs, Action<Expr, Expr> declare, Expr a, Expr b)
        {
            var error = Assert.Throws<ArgumentException>(parameter, () => declare(a, b));
            Assert.Contains(inputs, error.Message, StringComparison.Ordinal);
            declare(a, Functions.Gather(b, s_reverse));
        }
    }

    [Fact]
    public void ANamedCalculationKeepsItsNamesAsAnInput()
    {
        var site = new Dimension("site", s_names);
        var reversed = new Dimension("site", s_reversed);
        var model = new Model();
        var original = model.Parameter("x", new Normal(0, 1), new Dimension("site", 3)) + 1;
        var named = model.Deterministic("named", original, site);
        var inScope = model.Scope("part").Deterministic("named", original, site);
        var positive = model.Deterministic("positive", Functions.Exp(original), site);
        var share = model.Deterministic("share", Functions.Logistic(original), site);
        var renamed = model.Deterministic("renamed", named, new Dimension("other", ["p", "q", "r"]));
        Expr[] inputs =
        [
            // The logarithm of an exponential or an inverse logit is simplified, and must keep the names.
            named, inScope, 2 * named, renamed, Functions.Log(positive), Functions.Log(share), Functions.Log(1 - share),
        ];
        foreach (var input in inputs)
        {
            Assert.Throws<ArgumentException>("prior", () => model.Parameter("y", new Normal(input, 1), reversed));
            Assert.Throws<ArgumentException>("dimension", () => model.Deterministic("y", input, reversed));
        }

        var second = model.Parameter("second", new HalfNormal(1), reversed);
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("y", new Normal(named, second), [1d, 2, 3]));
        Assert.Throws<ArgumentException>("distribution", () =>
            model.Outcome("events", new NegativeBinomial(1 - share, second), 3));

        // The same order fits, Gather removes the names, and the expression that was passed never had any.
        model.Parameter("same", new Normal(named, 1), site);
        model.Parameter("gathered", new Normal(Functions.Gather(named, s_reverse), 1), reversed);
        model.Parameter("original", new Normal(original, 1), reversed);

        // An update reads the names from the draws, and gives them to its own calculations.
        var batch = model.SamplePrior(4, 1, Token).BeginUpdate();
        var fitted = batch.Fitted("named");
        var next = batch.Deterministic("next", batch.Fitted("x") + 1, site);
        foreach (var input in new[] { fitted, next })
        {
            Assert.Throws<ArgumentException>("prior", () => batch.Parameter("y", new Normal(input, 1), reversed));
        }
    }

    [Fact]
    public void TheLogOfALookupKeepsTheModelAndTheNamesOfTheNewRows()
    {
        var model = new Model();
        var groups = Create(s_names, keys: true);
        var x = model.Parameter("x", new Normal(0, 1), groups);
        var reversed = new Dimension("site", s_reversed);
        var probabilities = Functions.Gather(Functions.Logistic(x), [1, 2, 0]);
        var rows = Functions.Gather(1 - probabilities, [1, 0, 2]);
        var logged = Functions.Log(model.Deterministic("rows", rows, reversed));

        Assert.Throws<ArgumentException>("value", () => new Model().Deterministic("other", logged));
        Assert.Throws<ArgumentException>("effect", () => Functions.ByRow(groups.Groups!, logged));
        Assert.Throws<ArgumentException>("prior",
            () => model.Parameter("y", new Normal(logged, 1), new Dimension("site", s_names)));
        model.Parameter("y", new Normal(logged, 1), reversed);
    }

    [Fact]
    public void ALogOfASumKeepsNamesOnlyWhereItPairsElements()
    {
        var reversed = new Dimension("site", s_reversed);
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1), new Dimension("site", s_names));
        var plain = model.Parameter("plain", new Normal(0, 1), new Dimension("site", 3));
        foreach (var input in new[]
        {
            // LogAddExp gives one value for each pair, and a single value pairs with every element.
            Functions.LogAddExp(x, plain), Functions.LogAddExp(plain, x), Functions.LogAddExp(x, 0),
            Functions.LogAddExp(Functions.LogSumExp(plain), x),
            model.Deterministic("named", Functions.LogAddExp(plain, 0), new Dimension("site", s_names)),
        })
        {
            Assert.Throws<ArgumentException>("prior", () => model.Parameter("y", new Normal(input, 1), reversed));
            Assert.Throws<ArgumentException>("dimension", () => model.Deterministic("y", input, reversed));
        }

        // LogSumExp gives one value for all elements, so their order does not matter.
        model.Parameter("total", new Normal(Functions.LogSumExp(x), 1), reversed);
        model.Parameter("shifted", new Normal(Functions.LogAddExp(plain, Functions.LogSumExp(x)), 1), reversed);

        var second = model.Parameter("second", new Normal(0, 1), reversed);
        model.Observe("both", new Normal(Functions.LogAddExp(x, second), Functions.Exp(second)), [1d, 2, 3]);
        Assert.Throws<ArgumentException>("distribution",
            () => model.Observe("z", new Normal(Functions.LogAddExp(x, plain), Functions.Exp(second)), [1d, 2, 3]));
    }

    [Fact]
    public void NamesOnACalculationDoNotChangeTheDensityOrTheDraws()
    {
        var site = new Dimension("site", s_names);
        var (named, namedDraws) = Fit(true);
        var (plain, plainDraws) = Fit(false);
        Assert.Equal(plain, named);
        Assert.Equal(plainDraws, namedDraws);

        // The density reads the calculation through both expressions, so a second node would change the gradient's sums.
        (double[], double[]) Fit(bool useNames)
        {
            var model = new Model();
            var x = model.Parameter("x", new Normal(0.1, 0.7), new Dimension("site", 3));
            var original = Functions.Exp(x / 3);
            var returned = model.Deterministic("d", original, site);
            var value = useNames ? returned : original;
            model.Parameter("y", new Normal(value, original), site);
            model.Observe("z", new Normal(x * value, Functions.Exp(Functions.Log(value))), [0.3, -1.1, 2.7]);
            var total = model.Deterministic("total", Functions.Sum(value), new Dimension("all", ["sum"]));
            model.AddLogDensity(useNames ? -0.1 * total : -0.1 * Functions.Sum(value));
            var compiled = model.Compile();
            var gradient = new double[6];
            var density = compiled.Evaluate([0.3, -0.4, 1.2, 0.7, 0.1, -2.3], gradient);
            var options = new NutsOptions(5) { Chains = 1, Warmup = 50, Draws = 20 };
            var fit = model.Sample(options, cancellationToken: Token);
            return ([density, compiled.WorkspaceLength, .. gradient],
                [.. fit.Variables.SelectMany(v => Enumerable.Range(0, v.Length).SelectMany(v.Draws))]);
        }
    }

    [Fact]
    public void AnInputThatCombinesTwoOrdersHasNoneToCompare()
    {
        var model = new Model();
        var site = new Dimension("site", s_names);
        var a = model.Parameter("a", new HalfNormal(1), site);
        var b = model.Parameter("b", new HalfNormal(1), Create(s_reversed, keys: true));
        var sum = a + b;
        double[] y = [1, 2, 3];
        model.Observe("same", new Normal(sum, sum), y);
        model.Observe("function", new Normal(sum, Functions.Exp(sum)), y);
        model.Observe("rebuilt", new Normal(a + b, Functions.Exp(a + b)), y);
        model.Parameter("free", new Normal(sum, sum), new Dimension("item", 3));

        // The names of a new parameter still have to match every part.
        foreach (var names in new[] { s_names, s_reversed })
        {
            Assert.Throws<ArgumentException>("prior",
                () => model.Parameter("z", new Normal(sum, sum), new Dimension("site", names)));
        }

        // Another list of names in the same calculation still has one order.
        var c = model.Parameter("c", new HalfNormal(1), new Dimension("item", ["p", "q", "r"]));
        var d = model.Parameter("d", new HalfNormal(1), new Dimension("item", ["r", "q", "p"]));
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("z", new Normal(sum + c, d), y));
    }

    [Fact]
    public void TheCostOfTheCheckFollowsTheSizeOfTheInputs()
    {
        const int Terms = 256;
        var model = new Model();
        Expr left = 0, right = 0;
        for (var i = 0; i < Terms; i++)
        {
            left += model.Parameter($"m{i}", new Normal(0, 1), new Dimension("site", [$"m{i}", "other"]));
            right += model.Parameter($"s{i}", new Normal(0, 1), new Dimension("site", [$"s{i}", "other"]));
        }

        var distribution = new Normal(left, Functions.Exp(right));
        var start = GC.GetAllocatedBytesForCurrentThread();
        model.Outcome("future", distribution, 2);

        // One search for each input needs about 0.25 MB. One for each pair of names needs 35 MB.
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - start, 0, 2_000_000);
    }

    [Fact]
    public void AReloadedFitKeepsTheOrder()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1), new Dimension("site", s_names));
        model.Parameter("effect", new Normal(0, 1), Create(s_names, keys: true));
        var batch = SavedPosteriorFiles.Reload(model.SamplePrior(4, 1, Token)).BeginUpdate();
        foreach (var name in new[] { "x", "effect" })
        {
            var input = batch.Fitted(name);
            Assert.Throws<ArgumentException>("prior",
                () => batch.Parameter($"{name}.next", new Normal(input, 1), new Dimension("site", s_reversed)));
            batch.Parameter($"{name}.next", new Normal(input, 1), new Dimension("site", s_names));
        }

        Assert.Equal(["x.next", "effect.next"],
            batch.Update(seed: 2, cancellationToken: Token).Variables.Select(v => v.Name));
    }

    private static Dimension Create(string[] names, bool keys) => keys
        ? Dimension.ForGroups(GroupIndex.Create(Series.Create(names, name: "site"), names))
        : new Dimension("site", names);

    private static RealDistribution Prior(string input, Expr value) => input switch
    {
        "mean" => new Normal(value, 1),
        "standardDeviation" => new Normal(0, value),
        "scale" => new HalfNormal(value),
        "logMean" => new LogNormal(value, 1),
        "logStandardDeviation" => new LogNormal(0, value),
        "alpha" => new Beta(value, 2),
        _ => new Beta(2, value),
    };
}
