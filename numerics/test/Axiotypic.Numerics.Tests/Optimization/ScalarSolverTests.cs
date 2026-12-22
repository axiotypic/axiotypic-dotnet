// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

public sealed class ScalarSolverTests
{
    private delegate ScalarSolverResult Search(
        Func<double, double> function, double lowerBound, double upperBound, ScalarSolverOptions? options = null);

    private static readonly Search[] s_searches = [RootFinding.Brent, RootFinding.Bisection, ScalarMinimization.Brent];

    [Fact]
    public void DefaultResultDoesNotIndicateSuccess()
    {
        Assert.False(default(ScalarSolverResult).Converged);
    }

    [Theory]
    [InlineData(double.NaN, 1)]
    [InlineData(0, double.NaN)]
    [InlineData(double.NegativeInfinity, 1)]
    [InlineData(-1, double.PositiveInfinity)]
    [InlineData(1, 1)]
    [InlineData(1, -1)]
    public void RejectsInvalidBoundsBeforeCallingFunction(double lower, double upper)
    {
        foreach (var search in s_searches)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => search(UnexpectedCall, lower, upper));
        }
    }

    [Fact]
    public void RejectsInvalidOptionsBeforeCallingFunction()
    {
        ScalarSolverOptions[] invalid =
        [
            new() { AbsoluteTolerance = 0, RelativeTolerance = 0 },
            new() { AbsoluteTolerance = -1 },
            new() { RelativeTolerance = -1 },
            new() { AbsoluteTolerance = double.NaN },
            new() { RelativeTolerance = double.NaN },
            new() { AbsoluteTolerance = double.PositiveInfinity },
            new() { RelativeTolerance = double.PositiveInfinity },
            new() { MaxIterations = 0 },
            new() { MaxIterations = -1 },
            new() { MaxEvaluations = 0 },
            new() { MaxEvaluations = -1 },
        ];

        foreach (var search in s_searches)
        {
            Assert.Throws<ArgumentNullException>("function", () => search(null!, 0, 1));
            foreach (var options in invalid)
            {
                Assert.Throws<ArgumentOutOfRangeException>("options", () => search(UnexpectedCall, 0, 1, options));
            }
        }
    }

    private static double UnexpectedCall(double x) => throw new InvalidOperationException("Unexpected function evaluation.");
}
