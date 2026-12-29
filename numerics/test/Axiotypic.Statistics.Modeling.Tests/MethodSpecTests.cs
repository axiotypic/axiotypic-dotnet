// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;

namespace Axiotypic.Statistics.Modeling;

public sealed class MethodSpecTests
{
    [Fact]
    public void APlanKeepsItsMethodsInOrder()
    {
        var plan = Plan();
        Assert.Equal([Wald, Nuts], plan.Methods.Select(method => method.Id));
        var (wald, nuts) = (plan.Methods[0], plan.Methods[1]);
        Assert.Equal(("wald-logit", 1, false), (wald.Kind, wald.Version, wald.IsRandomized));
        Assert.Equal([Effect], wald.EstimandIds);
        Assert.Null(wald.FindStreams(4101));
        Assert.True(nuts.IsRandomized);
    }

    [Fact]
    public void ASeedGivesTheStreamsThatTheSamplerUses()
    {
        // The NUTS sampler has one child for each chain, in run 0 of this operation.
        var nuts = Plan().Methods[1];
        Assert.Equal(new PhiloxStreamRange(4101, RandomStreamOperation.BayesianFit, 4), nuts.FindStreams(4101));
        Assert.Null(nuts.FindStreams(4101)!.Intersect(nuts.FindStreams(9203)!));
        Assert.Equal(ulong.MaxValue, nuts.FindStreams(ulong.MaxValue)!.Seed);
    }

    [Fact]
    public void AMethodCanSayThatItsStreamsAreUnknown()
    {
        var method = MethodSpec.Create("m", "k", 1, "e").WithUnknownStreams();
        Assert.True(method.IsRandomized);
        Assert.Null(method.FindStreams(4101));

        // New settings keep that, and the last statement about the streams counts.
        Assert.True(method.WithSettings(MethodValues.Empty.With("n", 1)).IsRandomized);
        var known = method.WithStreams(RandomStreamOperation.BayesianFit, 4);
        Assert.Equal(new PhiloxStreamRange(1, RandomStreamOperation.BayesianFit, 4), known.FindStreams(1));
        Assert.Null(known.WithUnknownStreams().FindStreams(1));
    }

    [Fact]
    public void EachPartIsCopied()
    {
        string[] ids = ["a", "b"];
        var method = MethodSpec.Create("m", "k", 1, ids);
        ids[0] = "c";
        var changed = method.WithSettings(MethodValues.Empty.With("n", 1)).WithStreams(RandomStreamOperation.NumericsBootstrap, 9);
        Assert.Equal(["a", "b"], changed.EstimandIds);
        Assert.Empty(method.Settings.Names);
        Assert.False(method.IsRandomized);

        // The order of the two calls does not matter, and new settings replace the old ones.
        var again = method.WithStreams(RandomStreamOperation.NumericsBootstrap, 9).WithSettings(MethodValues.Empty.With("x", 2))
            .WithSettings(MethodValues.Empty.With("n", 1));
        Assert.Equal((changed.Settings.ToString(), changed.FindStreams(1)), (again.Settings.ToString(), again.FindStreams(1)));
    }

    [Fact]
    public void AMethodRefusesPartsThatNobodyCouldRun()
    {
        Assert.Throws<ArgumentException>("id", () => MethodSpec.Create(" ", "k", 1, "e"));
        Assert.Throws<ArgumentException>("kind", () => MethodSpec.Create("m", "\ud800", 1, "e"));
        Assert.Throws<ArgumentOutOfRangeException>("version", () => MethodSpec.Create("m", "k", 0, "e"));
        Assert.Throws<ArgumentException>("estimandIds", () => MethodSpec.Create("m", "k", 1));
        Assert.Throws<ArgumentException>("estimandIds", () => MethodSpec.Create("m", "k", 1, "e", "e"));
        Assert.Throws<ArgumentException>("estimandIds", () => MethodSpec.Create("m", "k", 1, "e", ""));
        var method = MethodSpec.Create("m", "k", 1, "e");
        Assert.Throws<ArgumentNullException>("settings", () => method.WithSettings(null!));
        Assert.Throws<ArgumentOutOfRangeException>("operation", () => method.WithStreams(RandomStreamOperation.None, 1));
        Assert.Throws<ArgumentOutOfRangeException>("operation", () => method.WithStreams((RandomStreamOperation)999, 1));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => method.WithStreams(RandomStreamOperation.BayesianFit, 0));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => method.WithStreams(RandomStreamOperation.BayesianFit, (1L << 32) + 1));
    }

    [Fact]
    public void APlanRefusesAMethodThatDoesNotSuitIt()
    {
        var plan = Plan();
        Assert.Equal("The plan has a method 'wald' already. (Parameter 'method')",
            Assert.Throws<ArgumentException>("method", () => plan.WithMethod(MethodSpec.Create(Wald, "k", 1, Effect))).Message);
        Assert.Equal("The plan has no estimand 'x'. Add it before the method. (Parameter 'method')",
            Assert.Throws<ArgumentException>("method", () => plan.WithMethod(MethodSpec.Create("m", "k", 1, Effect, "x"))).Message);

        // Names differ if their case differs.
        Assert.Equal(3, plan.WithMethod(MethodSpec.Create("Wald", "k", 1, Effect)).Methods.Count);
        Assert.Equal(2, plan.Methods.Count);
    }

    [Fact]
    public void AnotherPartKeepsTheMethods()
    {
        var plan = Plan().WithEstimand(Estimand.LogOddsRatio("C-A-at-12", At(12, "C"), At(12, "A")));
        Assert.Equal([Wald, Nuts], plan.Methods.Select(method => method.Id));
    }

    [Fact]
    public void ValuesKeepTheirTypes()
    {
        var values = MethodValues.Empty.With("n", 50).With("b", false).With("t", "x").With("n", 51);
        Assert.Equal(["b", "n", "t"], values.Names);
        Assert.True(values.TryGetNumber("n", out var number) && number == 51);
        Assert.True(values.TryGetBoolean("b", out var truth) && !truth);
        Assert.True(values.TryGetText("t", out var text) && text == "x");
        Assert.False(values.TryGetText("n", out _) || values.TryGetNumber("b", out _) || values.TryGetBoolean("t", out _) || values.TryGetNumber("N", out _));
        Assert.Empty(MethodValues.Empty.Names);
    }

    [Fact]
    public void ValuesHaveOneTextInEveryCulture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal("a = 0.5 and b = true and c = 'x\\u000A'", MethodValues.Empty.With("b", true).With("a", 0.5).With("c", "x\n").ToString());

            // A name can come from someone else's file too.
            Assert.Equal("a\\u001B[31m\\u000Ab = 1", MethodValues.Empty.With("a\u001b[31m\nb", 1).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ANumberThatIsNotFiniteIsRefused(double number) =>
        Assert.Throws<ArgumentOutOfRangeException>("value", () => MethodValues.Empty.With("a", number));

    [Fact]
    public void AValueNeedsANameAndText()
    {
        Assert.Throws<ArgumentException>("name", () => MethodValues.Empty.With("", 1));
        Assert.Throws<ArgumentException>("name", () => MethodValues.Empty.With("\udc00", true));
        Assert.Throws<ArgumentException>("value", () => MethodValues.Empty.With("a", " "));
        Assert.Throws<ArgumentException>("value", () => MethodValues.Empty.With("a", "\ud800"));
        Assert.Throws<ArgumentNullException>("value", () => MethodValues.Empty.With("a", null!));
    }
}
