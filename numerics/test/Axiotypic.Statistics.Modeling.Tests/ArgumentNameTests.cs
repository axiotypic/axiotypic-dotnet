// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling.Formulas;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Modeling;

public sealed class ArgumentNameTests
{
    private static readonly Dictionary<string, (string Parameter, Action Call)> s_calls = new()
    {
        ["no values"] = ("values", () => new DesignMatrixBuilder().Continuous("x", ReadOnlySpan<double>.Empty)),
        ["too few values"] = ("values", () => new DesignMatrixBuilder(3).Continuous("x", [1.0, 2])),
        ["too few categorical values"] = ("values", () => new DesignMatrixBuilder(3).Categorical("g", new[] { 1, 2 }, [1, 2])),
        ["too short a series"] = ("series", () => new DesignMatrixBuilder(3).Continuous(Series.Create([1.0, 2], name: "x"))),
        ["too short a factor"] = ("series", () => new DesignMatrixBuilder(3).Categorical(Factor([1, 2]))),
        ["too many levels"] = ("levels", () => new DesignMatrixBuilder().Categorical(Factor([1, 2]), levels: [1, 2, 3])),
        ["another level"] = ("levels", () => new DesignMatrixBuilder().Categorical(Factor([1, 2]), levels: [1, 3])),
        ["a repeated level"] = ("levels",
            () => new DesignMatrixBuilder().Categorical(Series.Create([1, 2], name: "g"), levels: [1, 2, 2])),
        ["a repeated level of a span"] = ("levels",
            () => new DesignMatrixBuilder().Categorical("g", new[] { 1, 2 }, [1, 2, 2])),
        ["too many group levels"] = ("levels", () => GroupIndex.Create(Factor([1, 2]), [1, 2, 3])),
        ["no groups"] = ("series", () => GroupIndex.Create(Factor([]))),
        ["an unknown group"] = ("series", () => GroupIndex.Create(Series.Create([1, 3], name: "g"), [1, 2])),
        ["an unnamed group"] = ("series", () => GroupIndex.Create(Series.Create([1, 2]), [1, 2])),
        ["no mapped groups"] = ("values", () => GroupIndex.Create(Factor([1, 2])).Map([])),
        ["an unknown mapped group"] = ("values", () => GroupIndex.Create(Factor([1, 2])).Map([3])),
        ["no counts"] = ("counts", () => Response.Poisson([])),
        ["a negative count"] = ("counts", () => Response.Poisson([-1])),
        ["no outcomes"] = ("outcomes", () => Response.Bernoulli([])),
        ["a fractional outcome"] = ("outcomes", () => Response.Bernoulli(Series.Create([0.5]))),
        ["a nonbinary outcome"] = ("outcomes", () => Response.Bernoulli([0, 2])),
        ["a nonbinary series"] = ("outcomes", () => Response.Bernoulli(Series.Create([2d]))),
        ["a blank outcome name"] = ("outcomes", () => Formula.Bernoulli(" ")),
        ["a null outcome series"] = ("outcomes", () => SeriesFormula.Bernoulli<int>(null!)),
        ["no successes"] = ("successes", () => Response.Binomial([], 2)),
        ["a negative trial"] = ("trials", () => Response.Binomial([1], [-1])),
        ["no Gaussian values"] = ("values", () => Response.Gaussian([])),
        ["an infinite Gaussian value"] = ("values", () => Response.Gaussian([double.PositiveInfinity])),
        ["a series with no Gaussian values"] = ("series", () => Response.Gaussian(Series.Create<double>([]))),
        ["a series with an infinite value"] = ("series", () => Response.Gaussian(Series.Create([double.PositiveInfinity]))),
        ["an infinite value in a design"] = ("series",
            () => new DesignMatrixBuilder().Continuous(Series.Create([double.PositiveInfinity], name: "x"))),
        ["no exposures"] = ("exposure", () => Offset.LogExposure([])),
        ["an exposure of zero"] = ("exposure", () => Offset.LogExposure([0])),
        ["an infinite exposure"] = ("exposure", () => Offset.LogExposure([double.PositiveInfinity])),
        ["a series with an exposure of zero"] = ("exposure", () => Offset.LogExposure(Series.Create([0d], name: "hours"))),
        ["no offsets"] = ("values", () => Offset.Fixed([])),
        ["a series with no offsets"] = ("series", () => Offset.Fixed(Series.Create<double>([]))),
        ["a series with an infinite offset"] = ("series", () => Offset.Fixed(Series.Create([double.NegativeInfinity]))),
        ["an infinite value in new rows"] = ("data", () => new DesignMatrixBuilder().Continuous<double>("x", [1, 2]).Build().Schema
            .Transform(new DataFrame { Series.Create([double.PositiveInfinity], name: "x") })),
        ["an unnamed series"] = ("series", () => SeriesFormula.Continuous(Series.Create([1d]))),
        ["a series with a blank name"] = ("series", () => SeriesFormula.Continuous(Series.Create([1d], name: " "))),
        ["a varying group with no name"] = ("group",
            () => SeriesFormula.Varying(SeriesFormula.Intercept, Series.Create([1, 2]), levels: [1, 2])),
        ["a repeated name"] = ("name", () => new DesignMatrixBuilder().Continuous("x", [1.0, 2]).Continuous("x", X())),
        ["a repeated series"] = ("series", () => new DesignMatrixBuilder().Continuous(X()).Continuous(X())),
        ["a repeated factor"] = ("series", () => new DesignMatrixBuilder().Categorical(Factor([1, 2])).Categorical(Factor([1, 2]))),
        ["an unknown left input"] = ("left", () => new DesignMatrixBuilder().Continuous(X()).Interaction("z", "x")),
        ["an unknown right input"] = ("right", () => new DesignMatrixBuilder().Continuous(X()).Interaction("x", "z")),
        ["an unknown right series"] = ("right", () =>
        {
            var x = X();
            _ = new DesignMatrixBuilder().Continuous(x).Interaction(x, X());
        }
        ),
        ["an interaction of an input with itself"] = ("right",
            () => new DesignMatrixBuilder().Continuous(X()).Interaction("x", "x")),
        ["more successes than trials"] = ("successes", () => Response.Binomial([1, 3], [2, 2])),
        ["more successes than the common trials"] = ("successes", () => Response.Binomial([3], 2)),
        ["trials as the offset"] = ("offset", () => Formula.Binomial("y", "n").On(Formula.Intercept, offset: Formula.FixedOffset("n"))),
        ["a group that is the response"] = ("terms", () => Formula.Gaussian("y").On(
            Formula.Intercept + Formula.Varying(Formula.Intercept, Formula.Group("y", levels: [1, 2])))),
        ["two blocks with one intercept"] = ("terms", () => Formula.Gaussian("y").On(Formula.Intercept
            + Formula.Varying(Formula.Intercept, Formula.Group("g", levels: [1, 2]))
            + Formula.Varying(Formula.Intercept + Formula.Continuous<double>("x"), Formula.Group("g", levels: [1, 2])))),
        ["too few rows of groups"] = ("groups", () => Spec().WithVarying(GroupIndex.Create(Factor([1])), Line(2))),
        ["too few rows of a local design"] = ("design", () => Spec().WithVarying(GroupIndex.Create(Factor([1, 2])), Line(1))),
        ["a local factor"] = ("design", () => Spec().WithVarying(GroupIndex.Create(Factor([1, 2])),
            new DesignMatrixBuilder().Intercept().Categorical(Series.Create([1, 2], name: "h"), levels: [1, 2]).Build())),
        ["groups with the name of the response"] = ("groups",
            () => Spec().WithVarying(GroupIndex.Create(Series.Create([1, 2], name: "response"), [1, 2]), Line(2))),
        ["a local input with the name of the response"] = ("design", () => Spec().WithVarying(GroupIndex.Create(Factor([1, 2])),
            new DesignMatrixBuilder().Continuous("response", [1.0, 2]).Build())),
        ["other values of a shared input"] = ("design", () => Spec().WithVarying(GroupIndex.Create(Factor([1, 2])),
            new DesignMatrixBuilder().Continuous("x", [1.0, 3]).Build())),
        ["another transform of a shared input"] = ("design", () => Spec().WithVarying(GroupIndex.Create(Factor([1, 2])),
            new DesignMatrixBuilder().Continuous("x", [1.0, 2], Center.At(1)).Build())),
        ["another index of the same groups"] = ("groups", () => Spec().WithVarying(GroupIndex.Create(Factor([1, 2])), Line(2))
            .WithVarying(GroupIndex.Create(Factor([1, 2])), new DesignMatrixBuilder().Continuous(X()).Build())),
        ["a repeated local intercept"] = ("design", () =>
        {
            var groups = GroupIndex.Create(Factor([1, 2]));
            _ = Spec().WithVarying(groups, Line(2)).WithVarying(groups, Line(2));
        }
        ),
        ["trials with the name of the successes"] = ("trials", () => Formula.Binomial("n", "n")),
        ["a predictor that is the response"] = ("terms", () =>
        {
            var y = X();
            _ = SeriesFormula.Gaussian(y).On(SeriesFormula.Intercept + y);
        }
        ),
        ["a value that is not a level"] = ("series",
            () => new DesignMatrixBuilder().Categorical(Series.Create([1, 3], name: "g"), levels: [1, 2])),
        ["an unknown level in new rows"] = ("data", () => new DesignMatrixBuilder().Intercept().Categorical(Factor([1, 2])).Build()
            .Schema.Transform(new DataFrame { Series.Create([3], name: "g") })),
        ["no first row"] = ("first", () => Contrast.Difference(Line(2), 9, 0)),
        ["no second row"] = ("second", () => Contrast.Difference(Line(2), 0, 9)),
        ["groups of another type than the shared factor"] = ("design", () => new RegressionSpec(
            new DesignMatrixBuilder().Intercept().Categorical("g", new[] { "a", "b" }, ["a", "b"]).Build(),
            Response.Gaussian([1, 2]), Link.Identity).WithVarying(GroupIndex.Create(Factor([1, 2])), Line(2))),
        ["a new response with the name of a group"] = ("response",
            () => Spec().WithVarying(GroupIndex.Create(Factor([1, 2])), Line(2)).WithResponse(Response.Gaussian(Series.Create([1.0, 2], name: "g")))),
        ["another family"] = ("response", () => new RegressionSpec(new DesignMatrixBuilder(2).Intercept().Build(),
            Response.Gaussian([1, 2]), Link.Identity).WithResponse(Response.Poisson([1, 2]))),
    };

    public static TheoryData<string> Calls => [.. s_calls.Keys];

    [Theory]
    [MemberData(nameof(Calls))]
    public void ErrorsNameTheParameterOfTheCaller(string name)
    {
        var (parameter, call) = s_calls[name];
        Assert.Equal(parameter, Assert.ThrowsAny<ArgumentException>(call).ParamName);
    }

    [Fact]
    public void ErrorsInLevelsNameTheInput()
    {
        var error = Assert.Throws<ArgumentException>(() => GroupIndex.Create(Factor([1, 2]), [1, 3]));
        Assert.Contains("'g'", error.Message, StringComparison.Ordinal);
    }

    // Each call fails, and its message names a column, a group or an axis. That name can come from a data file.
    private static readonly Dictionary<string, Action<string>> s_named = new()
    {
        ["a column that the frame lacks"] = name =>
            Numbers(name).Transform(ReadOnlyDataFrame.Create(Series.Create([1d], name: "other"))),
        ["a column of another type"] = name =>
            Numbers(name).Transform(ReadOnlyDataFrame.Create(Series.Create(["a"], name: name))),
        ["a repeated column"] = name => Numbers(name).Transform(
            ReadOnlyDataFrame.Create(ReadOnlySeries.Create([1d], name: name), ReadOnlySeries.Create([1d], name: name))),
        ["an unknown category in a frame"] = name =>
            new DesignMatrixBuilder().Categorical(name, ["a", "b"], ["a", "b"], Coding.Treatment("a"))
            .Build().Schema.Transform(ReadOnlyDataFrame.Create(Series.Create(["c"], name: name))),
        ["an unknown category in a design"] = name =>
            new DesignMatrixBuilder().Categorical(name, ["c"], ["a", "b"], Coding.Treatment("a")),
        ["a repeated input"] = name => new DesignMatrixBuilder().Continuous(name, [1d]).Continuous(name, [1d]),
        ["an input that is not in the design"] = name =>
            new DesignMatrixBuilder().Continuous("x", [1d]).Interaction("x", name),
        ["a category with no chosen coding"] = name =>
            new DesignMatrixBuilder().Categorical(name, ["a", "b"], ["a", "b"]).Build(),
        ["a column that does not vary"] = name =>
            new DesignMatrixBuilder().Continuous(name, [1d, 1], scale: Scale.SampleStandardDeviation),
        ["a value that is not finite"] = name => new DesignMatrixBuilder().Continuous(name, [double.PositiveInfinity]),
        ["an unknown group"] = name => GroupIndex.Create(Series.Create([1, 3], name: name), [1, 2]),
        ["a negative count"] = name => Response.Poisson(Series.Create([-1], name: name)),
        ["a term without its main effects"] = name => Formula.Gaussian("y").On(Formula.Intercept +
            Formula.Interaction(Formula.Continuous<double>("x"), Formula.Continuous<double>(name))),
        ["keys that cannot be saved"] = name =>
            new DesignMatrixBuilder().Categorical(name, ['a', 'b'], ['a', 'b'], Coding.Treatment('a'))
            .Build().Schema.Save(Stream.Null),
        ["a repeated level of an axis"] = name => TableAxis.Create(name, [1, 1]),
        ["the levels of an axis as another type"] = name => TableAxis.Create(name, [1, 2]).Levels<string>(),
        ["an unknown key of an axis"] = name => CountTable.FromFrame(
            ReadOnlyDataFrame.Create(Series.Create([3], name: name)), [TableAxis.Create(name, [1, 2])]),
        ["an axis that the table lacks"] = name =>
            CountTable.Create([TableAxis.Create("a", [1, 2])], [1, 2]).Margin(TableAxis.Create(name, [1, 2])),
        ["counts of another type"] = name => CountTable.FromCells(
            ReadOnlyDataFrame.Create(Series.Create([1], name: "a"), Series.Create([1d], name: name)),
            [TableAxis.Create("a", [1, 2])], name),
        ["an axis with other keys"] = name => Generator.Of(TableAxis.Create(name, [1, 2]), TableAxis.Create(name, [1, 3])),
        ["an axis with other keys in another term"] = name => GeneratorSet.Maximal(
            Generator.Of(TableAxis.Create(name, [1, 2])), Generator.Of(TableAxis.Create(name, [1, 3]))),
        ["a term for an axis that the table lacks"] = name =>
            Model(GeneratorSet.Maximal(Generator.Of(TableAxis.Create(name, [1, 2])))),
        ["an unknown reference of an axis"] = name =>
            CodingOptions.Sum.With(TableAxis.Create(name, [1, 2]), Coding.Treatment(3)),
        ["a coding for an axis that the table lacks"] = name => Model(GeneratorSet.Maximal())
            .Compile(CodingOptions.Treatment.With(TableAxis.Create(name, [1, 2]), Coding.Sum())),
        ["a coding for an axis with other keys"] = name =>
            LogLinearSpec.Create(CountTable.Create([TableAxis.Create(name, [1, 2])], [1, 2]), GeneratorSet.Maximal(), SamplingPlan.Poisson)
            .Compile(CodingOptions.Treatment.With(TableAxis.Create(name, [1, 3]), Coding.Sum())),
    };

    public static TheoryData<string> NamedCalls => [.. s_named.Keys];

    [Theory]
    [MemberData(nameof(NamedCalls))]
    public void AnErrorShowsPartOfALongNameWithNoControlCharacters(string call)
    {
        // A log or a terminal can act on such a character, or show the text after it in another order.
        var error = Assert.ThrowsAny<Exception>(() => s_named[call]("a\u001b[2J\n\u202e" + new string('x', 10_000)));
        Assert.Contains("a\\u001b[2J\\u000a\\u202exxx", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(error.Message, character => char.IsControl(character) || character == '\u202e');

        // Advice about a coding is long, and it names the category three times.
        Assert.InRange(error.Message.Length, 1, 1_000);
    }

    [Theory]
    [MemberData(nameof(NamedCalls))]
    public void AnErrorShowsAnOrdinaryNameAsItIs(string call)
    {
        var error = Assert.ThrowsAny<Exception>(() => s_named[call]("Größe, 身長 (cm)"));
        Assert.Contains("Größe, 身長 (cm)'", error.Message, StringComparison.Ordinal);
    }

    private static LogLinearSpec Model(GeneratorSet terms) =>
        LogLinearSpec.Create(CountTable.Create([TableAxis.Create("a", [1, 2])], [1, 2]), terms, SamplingPlan.Poisson);

    private static DesignSchema Numbers(string name) => new DesignMatrixBuilder().Continuous(name, [1d]).Build().Schema;

    private static Series<double> X() => Series.Create([1.0, 2], name: "x");

    private static DesignMatrix Line(int rows) => new DesignMatrixBuilder(rows).Intercept().Build();

    private static RegressionSpec Spec() =>
        new(new DesignMatrixBuilder().Intercept().Continuous(X()).Build(), Response.Gaussian([1, 2]), Link.Identity);

    private static Series<int> Factor(int[] values) =>
        Series.Create(values, name: "g", categories: new CategorySet<int>([1, 2]));
}
