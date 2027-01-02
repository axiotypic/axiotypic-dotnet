// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class NumberConversionTests
{
    public static TheoryData<double> NotFinite => [double.NaN, double.PositiveInfinity, double.NegativeInfinity];

    [Theory]
    [MemberData(nameof(NotFinite))]
    public void TheConversionSaysThatValueIsTheNumberBeingConverted(double bad)
    {
        var x = new Model().Parameter("x", new Normal(0, 1));
        Action[] calls =
        [
            () => _ = (Expr)bad,
            () =>
            {
                Expr start = bad;
            },
            () => Functions.Clip(x, bad, 1),
            () => Functions.Clip(x, 0, bad),
            () => Functions.Max(x, bad),
            () => Functions.Min(bad, x),
            () => Functions.Concat(x, bad),
        ];
        foreach (var call in calls)
        {
            // Clip has a valid argument called value, so the message must not seem to blame it.
            var error = Assert.Throws<ArgumentOutOfRangeException>("value", call);
            Assert.Equal(bad, error.ActualValue);
            Assert.Contains("'value' is that number, and not an argument", error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(NotFinite))]
    public void AnExplicitConstantRefusesTheSameNumbers(double bad)
    {
        Assert.Equal(bad, Assert.Throws<ArgumentOutOfRangeException>("value", () => Expr.Constant(bad)).ActualValue);
        Assert.Equal(bad, Assert.Throws<ArgumentOutOfRangeException>("value", () => Expr.FromDouble(bad)).ActualValue);
        Assert.Throws<ArgumentException>("values", () => Expr.Constant([1, bad]));
    }

    [Theory]
    [MemberData(nameof(NotFinite))]
    public void AnOperatorNamesTheNumberThatItRefuses(double bad)
    {
        var x = new Model().Parameter("x", new Normal(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("right", () => x + bad);
        Assert.Throws<ArgumentOutOfRangeException>("right", () => x - bad);
        Assert.Throws<ArgumentOutOfRangeException>("right", () => x * bad);
        Assert.Throws<ArgumentOutOfRangeException>("right", () => x / bad);
        Assert.Throws<ArgumentOutOfRangeException>("left", () => bad + x);
        Assert.Throws<ArgumentOutOfRangeException>("left", () => bad - x);
        Assert.Throws<ArgumentOutOfRangeException>("left", () => bad * x);
        Assert.Throws<ArgumentOutOfRangeException>("left", () => bad / x);
    }

    [Theory]
    [MemberData(nameof(NotFinite))]
    public void ARefusedNumberLeavesTheModelUnchanged(double bad)
    {
        static Model Build(double? refused)
        {
            var model = new Model();
            var x = model.Parameter("x", new Normal(0, 1));
            if (refused is double number)
            {
                Assert.Throws<ArgumentOutOfRangeException>("value", () => model.Deterministic("limit", number));
                Assert.Throws<ArgumentOutOfRangeException>("value", () => model.AddLogDensity(number));
                Assert.Throws<ArgumentOutOfRangeException>("value",
                    () => model.ObserveGaussianProcess("y", [0d, 1], [0d, 1], 1, 1, number));
                Assert.Throws<ArgumentOutOfRangeException>("value", () => model.GaussianProcess("curve", [0d, 1], number, 1));
            }

            // Each name is still free.
            model.Deterministic("limit", Functions.Clip(x, 0, 1));
            model.ObserveGaussianProcess("y", [0d, 1], [0d, 1], 1, 1, 0.5, mean: x);
            return model;
        }

        var (expected, expectedSlope) = Evaluate(Build(null));
        var (actual, slope) = Evaluate(Build(bad));
        Assert.True(double.IsFinite(expected));
        Assert.Equal(expected, actual);
        Assert.Equal(expectedSlope, slope);
    }

    [Fact]
    public void ALiteralAnExplicitConstantAndACalculatedNumberGiveTheSameModel()
    {
        static Model Build(Func<Expr, Expr> factor)
        {
            var model = new Model();
            model.AddLogDensity(factor(model.Parameter("x", new Normal(0, 1))));
            return model;
        }

        // At x = 0.3, the standard normal log density is -0.045 - ln(2 pi) / 2. The factor is max(0.3, 0) + 2 + 1 - 0.6.
        const double Value = -0.045 - 0.9189385332046727 + 2.7;
        var half = 0.5;
        foreach (var factor in new Func<Expr, Expr>[]
        {
            x => Functions.Clip(x, 0, 1) + 2 + (1 - (2 * x)),
            x => Functions.Clip(x, Expr.Constant(0), Expr.FromDouble(1)) + Expr.Constant(2) + (Expr.Constant(1) - (Expr.Constant(2) * x)),
            x => Functions.Clip(x, half - 0.5, half + half) + (4 * half) + ((2 * half) - (x / half)),
        })
        {
            var (density, slope) = Evaluate(Build(factor));
            Assert.Equal(Value, density, 1e-14);
            Assert.Equal(-0.3 + 1 - 2, slope, 1e-14);
        }
    }

    private static (double Density, double Slope) Evaluate(Model model)
    {
        var slope = new double[1];
        return (model.Compile().Evaluate([0.3], slope), slope[0]);
    }
}
