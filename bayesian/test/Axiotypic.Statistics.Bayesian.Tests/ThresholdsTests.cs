// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks the order, the names and the prior density of thresholds between ordered answers.</summary>
public sealed class ThresholdsTests
{
    private static readonly string[] s_labels = ["never", "sometimes", "often", "always"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GroupIndex<string> Questions(params string[] rows) =>
        GroupIndex.Create(Series.Create(rows, name: "question"), levels: ["sleep", "mood"]);

    [Fact]
    public void EveryPriorDrawIncreasesByTheGaps()
    {
        var model = new Model();
        model.Thresholds("cut", s_labels, new Normal(-1, 2), new HalfNormal(0.5));
        var draws = model.SamplePrior(500, 11, Token);
        var (first, gaps, cut) = (draws["cut.first"], draws["cut.gaps"], draws["cut"]);
        Assert.Equal((1, 2, 3), (first.Length, gaps.Length, cut.Length));
        Assert.Equal((false, false, true), (first.IsDeterministic, gaps.IsDeterministic, cut.IsDeterministic));
        for (var draw = 0; draw < 500; draw++)
        {
            Assert.Equal(first.Draws()[draw], cut.Draws(0)[draw]);
            for (var k = 1; k < 3; k++)
            {
                var (below, above) = (cut.Draws(k - 1)[draw], cut.Draws(k)[draw]);
                Assert.True(above > below);
                Assert.Equal(gaps.Draws(k - 1)[draw], above - below, 1e-14);
            }
        }
    }

    [Fact]
    public void NamesSayWhichAnswersEachThresholdSeparates()
    {
        var model = new Model();
        model.Thresholds("shared", s_labels, new Normal(0, 1), new Exponential(1));
        model.Thresholds("own", s_labels, new Normal(0, 1), new Exponential(1), Questions("mood", "sleep"));
        var draws = model.SamplePrior(2, 12, Token);
        Assert.Equal(["never|sometimes", "sometimes|often", "often|always"], draws["shared"].Dimension!.ElementNames!);
        Assert.Equal(["sometimes", "often"], draws["shared.gaps"].Dimension!.ElementNames!);
        Assert.Equal(["sleep, never|sometimes", "sleep, sometimes|often", "sleep, often|always",
            "mood, never|sometimes", "mood, sometimes|often", "mood, often|always"], draws["own"].Dimension!.ElementNames!);
        Assert.Equal(["sleep, sometimes", "sleep, often", "mood, sometimes", "mood, often"],
            draws["own.gaps"].Dimension!.ElementNames!);
        Assert.Equal("sleep", draws["own.first"].Dimension!.ElementLabel(0));

        // Without the backslash, both thresholds would be a|b|a.
        var marked = new Model();
        marked.Thresholds("cut", ["a|b", "a", "b|a"], new Normal(0, 1), new Exponential(1));
        Assert.Equal([@"a\|b|a", @"a|b\|a"], marked.SamplePrior(1, 13, Token)["cut"].Dimension!.ElementNames!);
    }

    // The threshold is a sum, so the density is that of the first threshold and of the gaps, with no other term.
    [Fact]
    public void TheDensityIsThatOfTheFirstThresholdAndTheGaps()
    {
        double[] position = [0.4, -1.2, -0.3, 0.7, 0.1, -2.1];
        var model = new Model();
        model.Thresholds("cut", s_labels, new Normal(-1, 2), new HalfNormal(0.5), Questions("mood", "sleep"));
        var separate = new Model();
        separate.Parameter("first", new Normal(-1, 2), new Dimension("question", 2));
        separate.Parameter("gaps", new HalfNormal(0.5), new Dimension("gap", 4));
        Assert.Equal(Density.Evaluate(separate, position), Density.Evaluate(model, position));
    }

    // Each gap moves every threshold after it in its own group, and no other.
    [Fact]
    public void SlopesReachTheFirstThresholdAndTheGapsOfTheSameGroup()
    {
        var model = new Model();
        var cut = model.Thresholds("cut", s_labels, new Normal(0, 1), new Exponential(1), Questions("mood", "sleep"));
        double[] weights = [1, 10, 100, 1000, 10_000, 100_000];
        model.AddLogDensity(Functions.Sum(cut.Values * Expr.Constant(weights)));
        var slopes = Density.Evaluate(model, [0, 0, 0, 0, 0, 0])[1..];

        // At the coordinate zero a gap is one. The slope of its own prior and of its logarithm is 1 - 1.
        Assert.Equal([111, 111_000, 110, 100, 110_000, 100_000], slopes);
    }

    [Fact]
    public void AGapTooSmallToMoveTheThresholdNeverReachesTheLikelihood()
    {
        var model = new Model();
        var cut = model.Thresholds("cut", ["no", "maybe", "yes"], new Normal(0, 10), new Exponential(1));
        model.Observe("y", new OrderedLogistic(0, cut), new OrderedAnswers(["no", "maybe", "yes"], ["yes", "no"]));

        // The answers are the lowest and the highest, so equal thresholds would give them a finite likelihood.
        Assert.True(double.IsFinite(Density.Evaluate(model, 1, Math.Log(1e-15))[0]));
        Assert.Equal(double.NegativeInfinity, Density.Evaluate(model, 1, Math.Log(1e-17))[0]);

        // The gap is above zero in every draw, and adding it to a threshold near 1000 never changes the threshold.
        var tiny = new Model();
        var same = tiny.Thresholds("cut", ["no", "maybe", "yes"], new Normal(1000, 1), new Exponential(1e20));
        tiny.Outcome("next", new OrderedLogistic(0, same), 1);
        Assert.Throws<ArithmeticException>(() => tiny.SamplePrior(5, 14, Token));
    }

    [Fact]
    public void EachGapCanHaveItsOwnPositiveRange()
    {
        var model = new Model();
        var normal = new Normal(0, 1);
        var invalid = Truncated.ByRow(normal, [0, -1], [1, 2]);
        Assert.Throws<ArgumentException>("gaps", () => model.Thresholds("cut", s_labels, normal, invalid));

        var valid = Truncated.ByRow(normal, [0, 1], [1, 2]);
        model.Thresholds("cut", s_labels, normal, valid);
        var gaps = model.SamplePrior(32, 13, Token)["cut.gaps"];
        Assert.All(gaps.Draws(0), value => Assert.InRange(value, 0, 1));
        Assert.All(gaps.Draws(1), value => Assert.InRange(value, 1, 2));
    }

    [Fact]
    public void TwoAnswersHaveOneThresholdAndNoGaps()
    {
        var model = new Model();
        var cut = model.Thresholds("cut", ["no", "yes"], new Normal(0, 1));
        Assert.Equal((1, 2), (cut.Values.Length, cut.Labels.Count));
        var draws = model.SamplePrior(3, 15, Token);
        Assert.Equal(["cut.first", "cut"], draws.Variables.Select(variable => variable.Name));
        Assert.Equal(draws["cut.first"].Draws(), draws["cut"].Draws());

        // A prior for gaps that do not exist is harmless, so code for any number of answers can always pass one.
        model.Thresholds("other", ["no", "yes"], new Normal(0, 1), new HalfNormal(1));
        Assert.DoesNotContain("other.gaps", model.SamplePrior(3, 15, Token).Variables.Select(variable => variable.Name));
    }

    [Fact]
    public void GroupsCanShareInformationAboutTheirFirstThreshold()
    {
        var questions = Questions("mood", "sleep");
        var model = new Model();
        var center = model.Parameter("center", new Normal(0, 1));
        var spread = model.Parameter("spread", new HalfNormal(1));
        var cut = model.Thresholds("cut", s_labels, new Normal(center, spread),
            new Gamma(2, Expr.Constant([1.0, 2, 3, 4])), questions);
        Assert.Equal(6, cut.Values.Length);
        Assert.Equal(6, cut[questions].Values.Length);
    }

    [Fact]
    public void APriorThatDoesNotFitIsAnErrorAndDeclaresNothing()
    {
        var model = new Model();
        var normal = new Normal(0, 1);
        var gaps = new HalfNormal(1);
        Assert.Throws<ArgumentNullException>("labels", () => model.Thresholds("cut", null!, normal, gaps));
        Assert.Throws<ArgumentNullException>("first", () => model.Thresholds("cut", s_labels, null!, gaps));
        Assert.Throws<ArgumentNullException>("gaps", () => model.Thresholds("cut", s_labels, normal));
        Assert.Throws<ArgumentException>("gaps", () => model.Thresholds("cut", s_labels, normal, normal));
        Assert.Throws<ArgumentException>("gaps", () => model.Thresholds("cut", ["no", "yes"], normal, normal));
        Assert.Throws<ArgumentException>("gaps", () => model.Thresholds("cut", s_labels, normal,
            new HalfNormal(Expr.Constant([1.0, 2, 3]))));
        Assert.Throws<ArgumentException>("first", () => model.Thresholds("cut", s_labels,
            new Normal(Expr.Constant([1.0, 2]), 1), gaps));
        Assert.Throws<ArgumentException>("labels", () => model.Thresholds("cut", ["a", "a"], normal, gaps));
        Assert.Throws<ArgumentException>("name", () => model.Thresholds(" ", s_labels, normal, gaps));

        // None of these left a name behind.
        model.Parameter("cut.gaps", normal);
        Assert.Throws<ArgumentException>("name", () => model.Thresholds("cut", s_labels, normal, gaps));
        model.Parameter("cut.first", normal);
        model.Parameter("cut", normal);
    }

    [Fact]
    public void ThresholdsNeedTheGroupingThatDeclaredThem()
    {
        var questions = Questions("mood", "sleep", "mood");
        var model = new Model();
        var shared = model.Thresholds("shared", s_labels, new Normal(0, 1), new HalfNormal(1));
        var own = model.Thresholds("own", s_labels, new Normal(0, 1), new HalfNormal(1), questions);
        Assert.Throws<ArgumentNullException>("groups", () => own[null!]);
        Assert.Throws<ArgumentException>("groups", () => own[Questions("mood", "sleep", "mood")]);
        Assert.Throws<ArgumentException>("groups", () => shared[questions]);

        // Without the lookup, nothing says which question a row answers.
        var error = Assert.Throws<ArgumentException>("thresholds", () => new OrderedLogistic(0, own));
        Assert.Contains("thresholds[groups]", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("next", new OrderedLogistic(0, own[questions]), 2));
        model.Outcome("next", new OrderedLogistic(0, own[questions.Map(["sleep", "sleep"])]), 2);
    }
}
