// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.Numerics.DifferentialEquations;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class OdeBenchmarks
{
    private const int Steps = 256;
    private const double End = 8;
    private const double Step = End / Steps;
    private readonly double[] _initial = [1, 0];
    private readonly double[] _large = new double[128];
    private readonly double[] _times = new double[Steps];
    private readonly double[] _samples = new double[2 * Steps];
    private OdeOptions _options = null!;
    private OdeOptions _denseOptions = null!;
    private OdeOptions _eventOptions = null!;
    private OdeSolution _solution = null!;

    [Params(OdeMethod.Euler, OdeMethod.Midpoint, OdeMethod.RK4, OdeMethod.RK23, OdeMethod.RK45)]
    public OdeMethod Method { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _options = new OdeOptions
        {
            Method = Method,
            InitialStep = Method is OdeMethod.RK23 or OdeMethod.RK45 ? 0 : Step,
            RelativeTolerance = 1e-7,
            AbsoluteTolerance = 1e-10,
            DenseOutput = false,
        };
        _denseOptions = _options with { DenseOutput = true };
        _eventOptions = _options with { Events = [new OdeEvent(static (_, y) => y[0])] };
        for (var i = 0; i < _large.Length; i += 2)
        {
            _large[i] = 1;
        }

        for (var i = 0; i < Steps; i++)
        {
            _times[i] = (i + 0.5) * Step;
        }

        // Fixed and adaptive solvers perform different amounts of work.
        // Check the expected accuracy for each before measuring elapsed time.
        var (decayTolerance, oscillatorTolerance) = Method switch
        {
            OdeMethod.Euler => (6e-4, 0.14),
            OdeMethod.Midpoint => (4e-6, 0.0015),
            OdeMethod.RK4 => (4e-11, 2e-7),
            _ => (5e-8, 2e-6),
        };
        var decay = ScalarDecay();
        CheckSuccess(decay);
        BenchmarkCheck.Near(Math.Exp(-4), decay.FinalValue, decayTolerance);

        _solution = DenseOscillator();
        var crossings = ZeroCrossings();
        foreach (var solution in new[] { Oscillator(), OscillatorBank(), _solution, crossings })
        {
            CheckSuccess(solution);
            CheckOscillators(End, solution.FinalState, oscillatorTolerance);
        }

        SampleDense();
        for (var i = 0; i < Steps; i++)
        {
            CheckOscillators(_times[i], _samples.AsSpan(2 * i, 2), oscillatorTolerance);
        }

        if (crossings.Events.Count != 3)
        {
            throw new InvalidOperationException("Expected three crossings of the position axis.");
        }

        for (var i = 0; i < crossings.Events.Count; i++)
        {
            BenchmarkCheck.Near((i + 0.5) * Math.PI, crossings.Events[i].Time, Math.Min(oscillatorTolerance, 0.003));
        }
    }

    [Benchmark]
    public OdeSolution ScalarDecay() => Ode.Solve(static (_, y) => -0.5 * y, 0, 1, End, _options);

    [Benchmark]
    public OdeSolution Oscillator() => Ode.Solve(Rates, 0, _initial, End, _options);

    [Benchmark]
    public OdeSolution OscillatorBank() => Ode.Solve(Rates, 0, _large, End, _options);

    [Benchmark]
    public OdeSolution DenseOscillator() => Ode.Solve(Rates, 0, _initial, End, _denseOptions);

    [Benchmark]
    public OdeSolution ZeroCrossings() => Ode.Solve(Rates, 0, _initial, End, _eventOptions);

    [Benchmark]
    public void SampleDense() => _solution.Evaluate(_times, _samples);

    internal static void Rates(double time, ReadOnlySpan<double> y, Span<double> dy)
    {
        for (var i = 0; i < y.Length; i += 2)
        {
            dy[i] = y[i + 1];
            dy[i + 1] = -y[i];
        }
    }

    private static void CheckSuccess(OdeSolution solution)
    {
        if (solution.Status != OdeStatus.Converged || solution.FinalTime != End)
        {
            throw new InvalidOperationException("The solve did not reach the requested endpoint.");
        }
    }

    private static void CheckOscillators(double time, ReadOnlySpan<double> state, double tolerance)
    {
        var (sin, cos) = Math.SinCos(time);
        for (var i = 0; i < state.Length; i += 2)
        {
            BenchmarkCheck.Near(cos, state[i], tolerance);
            BenchmarkCheck.Near(-sin, state[i + 1], tolerance);
        }
    }
}

// Used only by the temporary Release builds in Differential-equations-performance.md.
internal sealed class OdeTrial
{
    private enum Checks { Live = -1, Off, Accepted, Attempts, Evaluations, Never }

    private readonly List<(string Kind, long Time)> _trace = [];
    private bool _record;
    private Checks _checks;
    private CancellationTokenSource? _source;
    private int _derivatives;
    private int _events;
    private int _request;
    private int _callsAtRequest;
    private long _requested;
    private long _noticed;
    private string? _location;

    // Supply the token overload from the driver so this same file can build the original solver.
    internal static void Run(string[] args,
        Func<OdeFunction, double, ReadOnlySpan<double>, double, OdeOptions?, CancellationToken, OdeSolution>? withToken = null)
    {
        if (args is not ["original" or "probe" or "solver", var directory])
        {
            throw new ArgumentException("Supply a build name and results directory.", nameof(args));
        }

        var solver = args[0] == "solver";
        if (solver)
        {
            ArgumentNullException.ThrowIfNull(withToken);
        }

        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Directory.CreateDirectory(directory);
        var trial = new OdeTrial();
        AppContext.SetData("OdeTrial", (Action<string>)trial.Mark);
        using var times = new StreamWriter(Path.Combine(directory, args[0] + ".csv"));
        times.WriteLine("case,trial,policy,microseconds,bytes,accepted,rejected," +
            "derivativeCalls,eventCalls,hits,status");
        using var gaps = args[0] != "probe" ? null : new StreamWriter(Path.Combine(directory, "gaps.csv"));
        gaps?.WriteLine("case,trial,meanAttempt,maxAttempt,meanDerivative,maxDerivative,meanEvent,maxEvent," +
            "meanLocation,maxLocation,acceptedGap,attemptGap,evaluationGap");
        using var stops = args[0] == "original" ? null
            : new StreamWriter(Path.Combine(directory, solver ? "solver-stops.csv" : "stops.csv"));
        stops?.WriteLine("case,trial,policy,call,detectedAt,check,catch,laterCalls");

        var fixedStep = new OdeOptions
        {
            Method = OdeMethod.RK4,
            InitialStep = 1.0 / 32,
            RelativeTolerance = 1e-7,
            AbsoluteTolerance = 1e-10,
        };
        var adaptive = fixedStep with { Method = OdeMethod.RK45, InitialStep = 8 };
        Study("fixed", fixedStep, 2);
        Study("large", fixedStep, 2, dimension: 8192);
        Study("retry", adaptive, 8);
        Study("slow", adaptive, 8);
        Study("crossing", fixedStep, 53);
        Study("steps", adaptive with { MaxSteps = 1 }, 0, expected: OdeStatus.StepLimit);
        Study("limit", adaptive with { MaxEvaluations = 7 }, 0, expected: OdeStatus.EvaluationLimit);
        Study("invalid", fixedStep, 0, expected: OdeStatus.NonFiniteDerivative);

        void Study(string name, OdeOptions options, int request, int dimension = 2,
            OdeStatus expected = OdeStatus.Converged)
        {
            var initial = new double[dimension];
            for (var i = 0; i < initial.Length; i += 2)
            {
                initial[i] = 1;
            }

            if (name == "crossing")
            {
                options = options with { Events = [new OdeEvent(trial.Crossing)] };
            }

            void Derivative(double t, ReadOnlySpan<double> y, Span<double> dy)
            {
                trial._derivatives++;
                OdeBenchmarks.Rates(t, y, dy);
                if (name == "slow")
                {
                    trial.Work(y[0], trial._derivatives);
                }
                else if (name == "invalid" && trial._derivatives == 6)
                {
                    dy[0] = double.NaN;
                }
                else if (name != "crossing")
                {
                    trial.Request(trial._derivatives);
                }
            }

            OdeFunction function = Derivative;
            var end = dimension == 2 ? 8 : 0.25;
            OdeSolution Solve() => trial._checks == Checks.Live
                ? withToken!(function, 0, initial, end, options, trial._source!.Token)
                : Ode.Solve(function, 0, initial, end, options);
            var path = Path.Combine(directory, name + ".bin");
            if (args[0] == "original")
            {
                trial._derivatives = trial._events = 0;
                File.WriteAllBytes(path, trial.Snapshot(Solve()));
            }

            var reference = File.ReadAllBytes(path);
            var count = solver ? 2 : gaps is null ? 1 : 4;
            for (var iteration = -2; iteration <= 9; iteration++)
            {
                for (var i = 0; i < count; i++)
                {
                    var index = (iteration + i + 4) % count;
                    var policy = solver && index == 1 ? Checks.Live : (Checks)index;
                    var result = trial.Time(Solve, policy, reference, expected);
                    if (iteration > 0)
                    {
                        times.WriteLine($"{name},{iteration},{policy},{result}");
                    }
                }

                if (stops is null || request == 0)
                {
                    continue;
                }

                if (solver)
                {
                    var stop = trial.Stop(Solve, Checks.Live, request, name);
                    if (iteration > 0)
                    {
                        stops.WriteLine($"{name},{iteration},Live,{request},{stop}");
                    }

                    continue;
                }

                var trace = trial.Trace(Solve, reference, request, name);
                if (iteration > 0)
                {
                    gaps!.WriteLine($"{name},{iteration},{trace}");
                }

                for (var i = 0; i < 3; i++)
                {
                    var policy = (Checks)(1 + (iteration + i + 3) % 3);
                    var stop = trial.Stop(Solve, policy, request, name);
                    if (iteration > 0)
                    {
                        stops.WriteLine($"{name},{iteration},{policy},{request},{stop}");
                    }
                }
            }

            Console.WriteLine($"{name} verified");
        }
    }

    private void Request(int call)
    {
        if (call == _request)
        {
            _callsAtRequest = _derivatives + _events;
            _requested = Stopwatch.GetTimestamp();
            _source!.Cancel();
        }
    }

    private double Crossing(double time, ReadOnlySpan<double> y)
    {
        Work(y[0], ++_events);
        return y[0];
    }

    // Start the request after the first term. The solver cannot check again until the caller returns.
    private void Work(double x, int call)
    {
        var sum = Math.Sqrt(Math.Abs(x));
        Request(call);
        for (var i = 1; i < 65536; i++)
        {
            sum += Math.Sqrt(i + Math.Abs(x));
        }

        if (!double.IsFinite(sum))
        {
            throw new InvalidOperationException("Unexpected non-finite workload.");
        }
    }

    private static Checks Frequency(string kind) => kind switch
    {
        "accepted" or "start" or "end" => Checks.Accepted,
        "rejected" => Checks.Attempts,
        "derivative" or "event" => Checks.Evaluations,
        _ => Checks.Never,
    };

    private void Mark(string kind)
    {
        if (_record)
        {
            _trace.Add((kind, Stopwatch.GetTimestamp()));
        }

        if (_checks >= Frequency(kind) && _source!.IsCancellationRequested)
        {
            _noticed = Stopwatch.GetTimestamp();
            _location = kind;
            _source.Token.ThrowIfCancellationRequested();
        }
    }

    private string Time(Func<OdeSolution> solve, Checks checks, byte[] reference, OdeStatus expected)
    {
        using var source = new CancellationTokenSource();
        _source = source;
        _checks = checks;
        _request = _derivatives = _events = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        Mark("start");
        var result = solve();
        Mark("end");
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        if (result.Status != expected || result.Evaluations != _derivatives
            || !Snapshot(result).AsSpan().SequenceEqual(reference))
        {
            throw new InvalidOperationException("The solution or evaluation counts changed.");
        }

        return $"{elapsed:F1},{bytes},{result.AcceptedSteps},{result.RejectedSteps}," +
            $"{_derivatives},{_events},{result.Events.Count},{result.Status}";
    }

    private byte[] Snapshot(OdeSolution result)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write((int)result.Status);
        writer.Write(result.AcceptedSteps);
        writer.Write(result.RejectedSteps);
        writer.Write(result.Evaluations);
        writer.Write(result.LastErrorNorm ?? double.NaN);
        writer.Write(_events);
        writer.Write(result.FinalTime);
        WriteState(result.FinalState);
        writer.Write(result.Events.Count);
        foreach (var hit in result.Events)
        {
            writer.Write(hit.EventIndex);
            writer.Write(hit.Time);
            WriteState(hit.State);
        }

        var state = new double[result.FinalState.Length];
        var previous = result.InitialTime;
        foreach (var time in result.StepTimes)
        {
            writer.Write(time);
            result.Evaluate(time, state);
            WriteState(state);
            if (time != previous)
            {
                result.Evaluate((time + previous) / 2, state);
                WriteState(state);
            }

            previous = time;
        }

        return buffer.ToArray();

        void WriteState(ReadOnlySpan<double> values)
        {
            foreach (var value in values)
            {
                writer.Write(value);
            }
        }
    }

    private string Trace(Func<OdeSolution> solve, byte[] reference, int request, string name)
    {
        _trace.Clear();
        _record = true;
        Time(solve, Checks.Evaluations, reference, OdeStatus.Converged);
        _record = false;
        if (_trace.Count <= 2)
        {
            throw new InvalidOperationException("Apply the probe patch first.");
        }

        var first = _trace.FindIndex(x => x.Kind == "accepted");
        if (name is "retry" or "slow")
        {
            var attempt = _trace.FindIndex(x => x.Kind == "rejected") + 1;
            if (_trace[attempt].Kind != "attempt" || _trace[attempt + 1].Kind != "derivative"
                || _trace.Take(attempt + 1).Count(x => x.Kind == "derivative") + 1 != request
                || _trace.Take(first).Count(x => x.Kind == "rejected") < 2)
            {
                throw new InvalidOperationException("Expected a stop on the first call of a rejected retry.");
            }
        }

        if (name == "crossing")
        {
            var locate = _trace.FindIndex(x => x.Kind == "locate");
            if (locate < 0 || _trace[locate + 1].Kind != "event"
                || _trace.Take(locate).Count(x => x.Kind == "event") + 1 != request)
            {
                throw new InvalidOperationException("Expected a stop inside the first event search.");
            }
        }

        var gaps = new long[3];
        var previous = new long[3];
        var attempts = new List<long>();
        var derivatives = new List<long>();
        var events = new List<long>();
        var locations = new List<long>();
        long step = 0;
        long location = 0;
        for (var i = 0; i < _trace.Count; i++)
        {
            var (kind, time) = _trace[i];
            for (var p = (int)Frequency(kind) - 1; p < 3; p++)
            {
                if (i > 0)
                {
                    gaps[p] = Math.Max(gaps[p], time - previous[p]);
                }

                previous[p] = time;
            }

            switch (kind)
            {
                case "attempt": step = time; break;
                case "accepted":
                case "rejected": attempts.Add(time - step); break;
                case "derivative": derivatives.Add(_trace[i + 1].Time - time); break;
                case "event": events.Add(_trace[i + 1].Time - time); break;
                case "locate": location = time; break;
                case "located": locations.Add(time - location); break;
            }
        }

        return $"{Stats(attempts)},{Stats(derivatives)},{Stats(events)},{Stats(locations)}," +
            string.Join(',', gaps.Select(t => Microseconds(t)));

        static string Stats(List<long> measurements) => measurements.Count == 0
            ? "," : $"{Microseconds(measurements.Average())},{Microseconds(measurements.Max())}";
        static string Microseconds(double ticks) => $"{ticks * 1e6 / Stopwatch.Frequency:F3}";
    }

    private string Stop(Func<OdeSolution> solve, Checks checks, int request, string name)
    {
        using var source = new CancellationTokenSource();
        _source = source;
        _checks = checks;
        _request = request;
        _derivatives = _events = 0;
        try
        {
            Mark("start");
            solve();
            Mark("end");
            throw new InvalidOperationException("The request did not stop the solve.");
        }
        catch (OperationCanceledException error) when (error.CancellationToken == source.Token
            && source.IsCancellationRequested)
        {
            var caught = Stopwatch.GetTimestamp();
            var delay = Stopwatch.GetElapsedTime(_requested, caught).TotalMicroseconds;
            var later = _derivatives + _events - _callsAtRequest;
            if (checks == Checks.Live)
            {
                if (later != 0)
                {
                    throw new InvalidOperationException("A callback started after cancellation.");
                }

                // No internal timestamps or trial hooks in the public overload.
                return $",,{delay:F1},{later}";
            }

            var check = Stopwatch.GetElapsedTime(_requested, _noticed).TotalMicroseconds;
            var expected = checks switch
            {
                Checks.Evaluations => name == "crossing" ? "event" : "derivative",
                Checks.Attempts when name is "retry" or "slow" => "rejected",
                _ => "accepted",
            };
            if (_location != expected || (checks == Checks.Evaluations && later != 0))
            {
                throw new InvalidOperationException("The solver missed the first eligible check.");
            }

            return $"{_location},{check:F1},{delay:F1},{later}";
        }
    }
}
