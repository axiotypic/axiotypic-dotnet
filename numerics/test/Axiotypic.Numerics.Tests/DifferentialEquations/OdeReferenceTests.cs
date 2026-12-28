// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.DifferentialEquations;

public sealed class OdeReferenceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly JsonElement s_data = ReferenceFile.Load("ode.json");

    public static TheoryData<string> Trajectories => ReferenceFile.Names(s_data.GetProperty("trajectories"));

    public static TheoryData<string> DenseSteps => ReferenceFile.Names(s_data.GetProperty("dense_steps"));

    public static TheoryData<string> FixedSteps => ReferenceFile.Names(s_data.GetProperty("fixed"));

    public static TheoryData<string> Events => ReferenceFile.Names(s_data.GetProperty("events"));

    [Theory]
    [MemberData(nameof(Trajectories))]
    public void BothAdaptiveMethodsTrackIndependentDop853Solutions(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("trajectories"), name);
        var times = ReferenceFile.Doubles(row.GetProperty("times"));
        var initial = ReferenceFile.Doubles(row.GetProperty("initial"));
        var expected = ReferenceFile.Doubles(row.GetProperty("states"));
        foreach (var method in new[] { OdeMethod.RK23, OdeMethod.RK45 })
        {
            var options = new OdeOptions { Method = method, RelativeTolerance = 1e-10, AbsoluteTolerance = 1e-12 };
            var solution = Ode.Solve(SystemFor(name), times[0], initial, times[^1], options, Token);
            Assert.Equal(OdeStatus.Converged, solution.Status);
            Assert.Equal(times[^1], solution.FinalTime);
            var actual = new double[expected.Length];
            solution.Evaluate(times, actual);
            Check(expected, actual, name == "lorenz" ? 2e-8 : 3e-9);
            Assert.Equal(solution.AcceptedSteps + 1, solution.StepTimes.Length);
            Assert.InRange(solution.LastErrorNorm!.Value, 0, 1);
        }
    }

    [Theory]
    [MemberData(nameof(DenseSteps))]
    public void SingleStepMatchesSciPyContinuousExtensionAndWork(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("dense_steps"), name);
        var times = ReferenceFile.Doubles(row.GetProperty("times"));
        var start = row.GetProperty("start").GetDouble();
        var options = new OdeOptions
        {
            Method = Enum.Parse<OdeMethod>(row.GetProperty("method").GetString()!),
            InitialStep = Math.Abs(times[^1] - start),
            AbsoluteTolerance = 0.1,
            RelativeTolerance = 0.1,
        };
        var solution = Ode.Solve(SystemFor(row.GetProperty("system").GetString()!), start,
            ReferenceFile.Doubles(row.GetProperty("initial")), times[^1], options, Token);
        Assert.Equal(OdeStatus.Converged, solution.Status);
        Assert.Equal(1, solution.AcceptedSteps);
        Assert.Equal(row.GetProperty("evaluations").GetInt32(), solution.Evaluations);
        var expected = ReferenceFile.Doubles(row.GetProperty("states"));
        var actual = new double[expected.Length];
        solution.Evaluate(times, actual);
        Check(expected, actual, 3e-14);
    }

    [Theory]
    [MemberData(nameof(FixedSteps))]
    public void FixedStepsMatchIndependentNumPyMatrixPowers(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("fixed"), name);
        var matrix = ReferenceFile.Doubles(row.GetProperty("matrix"));
        var initial = ReferenceFile.Doubles(row.GetProperty("initial"));
        var h = row.GetProperty("h").GetDouble();
        var options = new OdeOptions
        {
            Method = Enum.Parse<OdeMethod>(row.GetProperty("method").GetString()!),
            InitialStep = Math.Abs(h),
        };
        var result = Ode.Solve(Multiply, 0, initial, 16 * h, options, Token);
        Assert.Equal(OdeStatus.Converged, result.Status);
        Assert.Equal(16, result.AcceptedSteps);
        Check(ReferenceFile.Doubles(row.GetProperty("final")), result.FinalState, 3e-14);

        void Multiply(double time, ReadOnlySpan<double> y, Span<double> dy)
        {
            for (var i = 0; i < y.Length; i++)
            {
                var sum = 0.0;
                for (var j = 0; j < y.Length; j++)
                {
                    sum += matrix[i * y.Length + j] * y[j];
                }

                dy[i] = sum;
            }
        }
    }

    [Theory]
    [MemberData(nameof(Events))]
    public void ProjectileApexAndImpactMatchSciPy(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("events"), name);
        var drag = row.GetProperty("drag").GetDouble();
        var times = ReferenceFile.Doubles(row.GetProperty("times"));
        var states = ReferenceFile.Doubles(row.GetProperty("states"));
        foreach (var method in new[] { OdeMethod.RK23, OdeMethod.RK45 })
        {
            var options = new OdeOptions
            {
                Method = method,
                RelativeTolerance = 1e-10,
                AbsoluteTolerance = 1e-12,
                Events =
                [
                    new OdeEvent(static (_, y) => y[1], OdeEventDirection.Falling),
                    new OdeEvent(static (_, y) => y[0], OdeEventDirection.Falling, IsTerminal: true),
                ],
            };
            var solution = Ode.Solve((_, y, dy) =>
            {
                dy[0] = y[1];
                dy[1] = -9.81 - drag * y[1];
            }, 0, [2, 18], 12, options, Token);
            Assert.Equal(OdeStatus.TerminalEvent, solution.Status);
            Assert.Equal(2, solution.Events.Count);
            for (var i = 0; i < 2; i++)
            {
                var hit = solution.Events[i];
                Assert.Equal(i, hit.EventIndex);
                Assert.Equal(times[i], hit.Time, 2e-9);
                Check(states.AsSpan(2 * i, 2), hit.State, 2e-9);
            }

            Assert.Equal(solution.Events[1].Time, solution.FinalTime);
            Assert.True(solution.FinalState.SequenceEqual(solution.Events[1].State));
        }
    }

    private static OdeFunction SystemFor(string name) => name switch
    {
        "growth" => static (_, y, dy) => dy[0] = 0.75 * y[0],
        "decay" => static (_, y, dy) => dy[0] = -2 * y[0],
        "logistic" => static (_, y, dy) => dy[0] = y[0] * (1 - y[0] / 5),
        "backward" => static (t, y, dy) => dy[0] = t * y[0],
        "forced" => static (t, y, dy) => dy[0] = Math.Cos(t) + Math.Sin(t) - y[0],
        "oscillator" or "reverse-oscillator" => static (_, y, dy) => (dy[0], dy[1]) = (y[1], -y[0]),
        "damped" => static (_, y, dy) => (dy[0], dy[1]) = (y[1], -2 * y[1] - 5 * y[0]),
        "projectile" => static (_, y, dy) => (dy[0], dy[1]) = (y[1], -9.81),
        "lotka-volterra" => static (_, y, dy) => (dy[0], dy[1]) = (y[0] * (1.5 - y[1]), y[1] * (y[0] - 3)),
        "sir" => static (_, y, dy) => (dy[0], dy[1], dy[2]) =
            (-0.4 * y[0] * y[1], (0.4 * y[0] - 0.1) * y[1], 0.1 * y[1]),
        "lorenz" => static (_, y, dy) => (dy[0], dy[1], dy[2]) =
            (10 * (y[1] - y[0]), y[0] * (28 - y[2]) - y[1], y[0] * y[1] - 8 * y[2] / 3),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    private static void Check(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual, double tolerance)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], tolerance * Math.Max(1, Math.Abs(expected[i])));
        }
    }
}
