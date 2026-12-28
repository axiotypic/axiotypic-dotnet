// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling.Formulas;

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

    private static Series<double> X() => Series.Create([1.0, 2], name: "x");

    private static DesignMatrix Line(int rows) => new DesignMatrixBuilder(rows).Intercept().Build();

    private static RegressionSpec Spec() =>
        new(new DesignMatrixBuilder().Intercept().Continuous(X()).Build(), Response.Gaussian([1, 2]), Link.Identity);

    private static Series<int> Factor(int[] values) =>
        Series.Create(values, name: "g", categories: new CategorySet<int>([1, 2]));
}
