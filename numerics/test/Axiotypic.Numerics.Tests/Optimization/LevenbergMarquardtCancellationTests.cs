// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

public sealed class LevenbergMarquardtCancellationTests
{
    [Fact]
    public void APreCanceledFitCallsNeitherCallback()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var calls = 0;
        var analytic = Assert.Throws<OperationCanceledException>(() =>
            LevenbergMarquardt.Minimize((_, _, _) => calls++, [1], 1, null, source.Token));
        var numerical = Assert.Throws<OperationCanceledException>(() =>
            LevenbergMarquardt.Minimize((_, _) => calls++, [1], 1, null, source.Token));

        Assert.Equal(source.Token, analytic.CancellationToken);
        Assert.Equal(source.Token, numerical.CancellationToken);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void InvalidInputsAreReportedBeforeCancellation()
    {
        var canceled = new CancellationToken(canceled: true);
        Assert.Throws<ArgumentNullException>("function", () =>
            LevenbergMarquardt.Minimize((ResidualJacobian)null!, [1], 1, null, canceled));
        Assert.Throws<ArgumentNullException>("function", () =>
            LevenbergMarquardt.Minimize((ResidualFunction)null!, [1], 1, null, canceled));
        Assert.Throws<ArgumentException>("initialPoint", () =>
            LevenbergMarquardt.Minimize((_, _, _) => { }, [], 1, null, canceled));
        Assert.Throws<ArgumentOutOfRangeException>("residualCount", () =>
            LevenbergMarquardt.Minimize((_, _) => { }, [1], 0, null, canceled));
        Assert.Throws<ArgumentOutOfRangeException>("options", () =>
            LevenbergMarquardt.Minimize((_, _) => { }, [1], 1, new() { MaxEvaluations = 0 }, canceled));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CancelingInAnyCallbackStopsBeforeTheNext(bool analytic)
    {
        // The last callback is the one after which the uninterrupted fit reports convergence.
        var uninterrupted = Fit(analytic, () => { }, TestContext.Current.CancellationToken);
        Assert.Equal(SolverStatus.Converged, uninterrupted.Status);
        Assert.InRange(uninterrupted.Evaluations, 4, 100);

        for (var stop = 1; stop <= uninterrupted.Evaluations; stop++)
        {
            using var source = new CancellationTokenSource();
            var calls = 0;
            var error = Assert.Throws<OperationCanceledException>(() => Fit(analytic, () =>
            {
                if (++calls == stop)
                {
                    source.Cancel();
                }
            }, source.Token));
            Assert.Equal(source.Token, error.CancellationToken);
            Assert.Equal(stop, calls);
        }

        static LevenbergMarquardtResult Fit(bool analytic, Action called, CancellationToken token) => analytic
            ? LevenbergMarquardt.Minimize((x, r, j) =>
            {
                called();
                Quadratic(x, r);
                j[0] = 2 * x[0];
            }, [4], 1, null, token)
            : LevenbergMarquardt.Minimize((x, r) =>
            {
                called();
                Quadratic(x, r);
            }, [4], 1, null, token);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(2, 2)] // The probe below the starting value.
    [InlineData(3, 3)] // The probe above it, after which the zero derivative would pass the gradient test.
    public void CancelingInADifferenceProbeDoesNotReportConvergence(int stop, int expected)
    {
        using var source = new CancellationTokenSource();
        var calls = 0;
        LevenbergMarquardtResult Fit() => LevenbergMarquardt.Minimize((_, r) =>
        {
            r[0] = 1;
            if (++calls == stop)
            {
                source.Cancel();
            }
        }, [1], 1, null, source.Token);

        if (stop == 0)
        {
            Assert.Equal(SolverStatus.Converged, Fit().Status);
        }
        else
        {
            var error = Assert.Throws<OperationCanceledException>(Fit);
            Assert.Equal(source.Token, error.CancellationToken);
        }

        Assert.Equal(expected, calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CancelingTakesPriorityOverANonFiniteResidual(bool analytic)
    {
        using var source = new CancellationTokenSource();
        Assert.Equal(SolverStatus.NonFiniteValue, Fit(() => { }).Status);

        var error = Assert.Throws<OperationCanceledException>(() => Fit(source.Cancel));
        Assert.Equal(source.Token, error.CancellationToken);

        LevenbergMarquardtResult Fit(Action called) => analytic
            ? LevenbergMarquardt.Minimize((_, r, j) =>
            {
                r[0] = double.NaN;
                j[0] = 1;
                called();
            }, [1], 1, null, source.Token)
            : LevenbergMarquardt.Minimize((_, r) =>
            {
                r[0] = double.NaN;
                called();
            }, [1], 1, null, source.Token);
    }

    [Fact]
    public void AnExceptionFromACallbackTakesPriorityOverCancellation()
    {
        var exception = new ArithmeticException();
        using var first = new CancellationTokenSource();
        Assert.Same(exception, Assert.Throws<ArithmeticException>(() =>
            LevenbergMarquardt.Minimize((_, _, _) => CancelAndThrow(first), [1], 1, null, first.Token)));
        using var second = new CancellationTokenSource();
        Assert.Same(exception, Assert.Throws<ArithmeticException>(() =>
            LevenbergMarquardt.Minimize((_, _) => CancelAndThrow(second), [1], 1, null, second.Token)));

        void CancelAndThrow(CancellationTokenSource source)
        {
            source.Cancel();
            throw exception;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShippedCallsGiveTheSameFitAsATokenThatIsNeverCanceled(bool analytic)
    {
        var calls = 0;
        var limited = new LevenbergMarquardtOptions { MaxIterations = 2 };
        double[] start = [4];
        using var source = new CancellationTokenSource();

#pragma warning disable xUnit1051 // The overloads that these calls choose are what the test checks.
        Func<LevenbergMarquardtResult>[] defaults = analytic
            ?
            [
                () => LevenbergMarquardt.Minimize(WithJacobian, start, 1),
                () => LevenbergMarquardt.Minimize(WithJacobian, start, 1, null),
                () => LevenbergMarquardt.Minimize(WithJacobian, start, 1, default),
                () => LevenbergMarquardt.Minimize(WithJacobian, start, 1, options: null),
                () => LevenbergMarquardt.Minimize(WithJacobian, start, 1, null, default),
                () => LevenbergMarquardt.Minimize(WithJacobian, start, 1, options: null, cancellationToken: source.Token),
            ]
            :
            [
                () => LevenbergMarquardt.Minimize(ResidualsOnly, start, 1),
                () => LevenbergMarquardt.Minimize(ResidualsOnly, start, 1, null),
                () => LevenbergMarquardt.Minimize(ResidualsOnly, start, 1, default),
                () => LevenbergMarquardt.Minimize(ResidualsOnly, start, 1, options: null),
                () => LevenbergMarquardt.Minimize(ResidualsOnly, start, 1, null, default),
                () => LevenbergMarquardt.Minimize(ResidualsOnly, start, 1, options: null, cancellationToken: source.Token),
            ];
        Func<LevenbergMarquardtResult>[] explicitOptions = analytic
            ?
            [
                () => LevenbergMarquardt.Minimize(WithJacobian, start, 1, limited),
                () => LevenbergMarquardt.Minimize(WithJacobian, start, 1, options: limited),
                () => LevenbergMarquardt.Minimize(WithJacobian, start, 1, limited, CancellationToken.None),
                () => LevenbergMarquardt.Minimize(WithJacobian, start, 1, limited, source.Token),
            ]
            :
            [
                () => LevenbergMarquardt.Minimize(ResidualsOnly, start, 1, limited),
                () => LevenbergMarquardt.Minimize(ResidualsOnly, start, 1, options: limited),
                () => LevenbergMarquardt.Minimize(ResidualsOnly, start, 1, limited, CancellationToken.None),
                () => LevenbergMarquardt.Minimize(ResidualsOnly, start, 1, limited, source.Token),
            ];
#pragma warning restore xUnit1051

        AssertSame(defaults, SolverStatus.Converged);
        AssertSame(explicitOptions, SolverStatus.IterationLimit);

        void WithJacobian(ReadOnlySpan<double> x, Span<double> r, Span<double> j)
        {
            ResidualsOnly(x, r);
            j[0] = 2 * x[0];
        }

        void ResidualsOnly(ReadOnlySpan<double> x, Span<double> r)
        {
            calls++;
            Quadratic(x, r);
        }

        void AssertSame(Func<LevenbergMarquardtResult>[] fits, SolverStatus status)
        {
            calls = 0;
            var expected = fits[0]();
            var expectedCalls = calls;
            Assert.Equal(status, expected.Status);
            Assert.Equal(expectedCalls, expected.Evaluations);
            foreach (var fit in fits[1..])
            {
                calls = 0;
                var actual = fit();
                Assert.Equal(expectedCalls, calls);
                Assert.Equal(expected.Status, actual.Status);
                Assert.Equal(expected.Iterations, actual.Iterations);
                Assert.Equal(expected.Evaluations, actual.Evaluations);
                Assert.Equal(expected.Point.ToArray(), actual.Point.ToArray());
                Assert.Equal(expected.Residuals.ToArray(), actual.Residuals.ToArray());
                Assert.Equal(expected.ResidualNorm, actual.ResidualNorm);
                Assert.Equal(expected.Cost, actual.Cost);
                Assert.True(actual.ActiveBounds.IsEmpty);
            }
        }
    }

    private static void Quadratic(ReadOnlySpan<double> x, Span<double> residuals) => residuals[0] = x[0] * x[0] - 4;
}
