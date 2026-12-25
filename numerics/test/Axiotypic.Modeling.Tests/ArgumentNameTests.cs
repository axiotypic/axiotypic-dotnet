// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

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

    private static Series<int> Factor(int[] values) =>
        Series.Create(values, name: "g", categories: new CategorySet<int>([1, 2]));
}
