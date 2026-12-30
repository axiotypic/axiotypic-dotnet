// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>Settings of one fit. Every fit uses four chains on four workers.</summary>
internal sealed record Settings(int Warmup, int Draws, double Target);

/// <summary>
/// One timed fit. Sampling ends when the draws are in memory, and Conversion is the time to turn them into the result that
/// a user of the library works with. Steps count every leapfrog step that a chain tried.
/// </summary>
internal sealed record Run(Draws Draws, double Sampling, double Conversion, long Steps, long WarmupSteps, int Divergences,
    int DepthHits);

/// <summary>A log density and its gradient by parameter, in unconstrained coordinates.</summary>
internal sealed record Density(double Value, Dictionary<string, double[]> Gradient)
{
    /// <summary>
    /// The largest gap between two gradients. It compares each derivative with the largest one at the point, because a
    /// derivative near zero has no relative scale.
    /// </summary>
    internal double GradientGap(Density other) =>
        Gradient.Max(p => p.Value.Zip(other.Gradient[p.Key], (x, y) => Math.Abs(x - y)).Max())
            / Math.Max(1, Gradient.Values.Max(g => g.Max(Math.Abs)));
}

internal interface IEngine
{
    string Name { get; }
    double CompileSeconds { get; }
    Run Fit(int seed, Settings settings);
    double GradientSeconds(IReadOnlyList<Dictionary<string, double[]>> points, double seconds);
}

internal sealed class AxiotypicEngine : IEngine
{
    private readonly CompiledModel _model;

    internal AxiotypicEngine(string name, JsonElement data)
    {
        var clock = Stopwatch.GetTimestamp();
        _model = Models.Build(name, data).Compile();
        CompileSeconds = Stopwatch.GetElapsedTime(clock).TotalSeconds;
    }

    public string Name => "axiotypic";
    public double CompileSeconds { get; }
    internal IReadOnlyList<ModelParameter> Parameters => _model.Parameters;

    internal static NutsOptions Options(int seed, Settings settings) => new((ulong)seed)
    {
        Chains = 4,
        Warmup = settings.Warmup,
        Draws = settings.Draws,
        TargetAcceptance = settings.Target,
        MaxDegreeOfParallelism = 4,
    };

    public Run Fit(int seed, Settings settings)
    {
        var clock = Stopwatch.GetTimestamp();
        var run = NutsSampler.SampleRecorded(_model, Options(seed, settings));
        var sampling = Stopwatch.GetElapsedTime(clock).TotalSeconds;
        if (!run.Succeeded)
        {
            throw new InvalidOperationException("The sampler failed.", run.Failure);
        }

        // PyMC and nutpie put each draw on the scale of its parameter while they sample. This does it afterward.
        clock = Stopwatch.GetTimestamp();
        var posterior = run.Sample.ToPosterior();
        var conversion = Stopwatch.GetElapsedTime(clock).TotalSeconds;

        var values = new double[4 * settings.Draws * _model.CoordinateCount];
        foreach (var parameter in Parameters)
        {
            for (var chain = 0; chain < 4; chain++)
            {
                var source = posterior[parameter.Name].ChainValues(chain);
                for (var i = 0; i < settings.Draws; i++)
                {
                    for (var j = 0; j < parameter.Length; j++)
                    {
                        values[(((chain * settings.Draws) + i) * _model.CoordinateCount) + parameter.Offset + j] = source[i, j];
                    }
                }
            }
        }

        var steps = 0L;
        for (var chain = 0; chain < 4; chain++)
        {
            foreach (var draw in posterior.Statistics(chain))
            {
                steps += draw.LeapfrogSteps;
            }
        }

        return new(new(values, 4, settings.Draws, _model.CoordinateCount), sampling, conversion, steps,
            run.Record.Chains.Sum(c => c.Warmup!.LeapfrogSteps), posterior.Divergences, posterior.MaximumDepthHits);
    }

    internal Density Evaluate(Dictionary<string, double[]> point)
    {
        var gradient = new double[_model.CoordinateCount];
        var value = _model.Evaluate(Flatten(point), gradient);
        return new(value, Split(gradient));
    }

    public double GradientSeconds(IReadOnlyList<Dictionary<string, double[]>> points, double seconds)
    {
        var positions = points.Select(Flatten).ToArray();
        var gradient = new double[_model.CoordinateCount];
        var workspace = new double[_model.WorkspaceLength];
        var calls = positions.Length;
        // Each batch checks its values, so the work cannot be removed. Doubling also gives the JIT time to optimize.
        while (Batch(calls) < seconds / 22)
        {
            calls *= 2;
        }

        return Enumerable.Range(0, 11).Select(_ => Batch(calls) / calls).Order().ElementAt(5);

        double Batch(int count)
        {
            var clock = Stopwatch.GetTimestamp();
            for (var i = 0; i < count; i++)
            {
                if (!double.IsFinite(_model.Evaluate(positions[i % positions.Length], gradient, workspace)))
                {
                    throw new InvalidOperationException("The log density is not finite.");
                }
            }

            return Stopwatch.GetElapsedTime(clock).TotalSeconds;
        }
    }

    // Unconstrained positions near the start of a chain and in the posterior.
    internal List<Dictionary<string, double[]>> Points(int count, bool posterior)
    {
        var random = new Random(77);
        var positions = new List<double[]>();
        if (posterior)
        {
            var sample = NutsSampler.Sample(_model, Options(77, new(500, count, 0.9)));
            for (var i = 0; i < count; i++)
            {
                var chain = sample.Chains[i % 4].Positions;
                var position = new double[_model.CoordinateCount];
                for (var j = 0; j < position.Length; j++)
                {
                    position[j] = chain[i, j];
                }

                positions.Add(position);
            }
        }
        else
        {
#pragma warning disable CA5394 // Any fixed positions will do.
            positions.AddRange(Enumerable.Range(0, count).Select(_ => Enumerable.Range(0, _model.CoordinateCount)
                .Select(_ => (2 * random.NextDouble()) - 1).ToArray()));
#pragma warning restore CA5394
        }

        return [.. positions.Select(p => Split(p))];
    }

    private Dictionary<string, double[]> Split(double[] flat) =>
        Parameters.ToDictionary(p => p.Name, p => flat[p.Offset..(p.Offset + p.Length)]);

    private double[] Flatten(Dictionary<string, double[]> point) => [.. Parameters.SelectMany(p => point[p.Name])];
}

/// <summary>Finds the Python environment of the comparison and starts fit.py in it.</summary>
internal static class PythonScript
{
    internal static string Python(string directory) => Path.Combine(directory, ".venv",
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "Scripts/python.exe" : "bin/python");

    /// <summary>Describes a process of fit.py with one thread for matrix routines.</summary>
    internal static ProcessStartInfo Start(string directory, params string[] arguments)
    {
        var info = new ProcessStartInfo(Python(directory), [Path.Combine(directory, "fit.py"), .. arguments]);
        // PyMC also sets this limit in its workers, but before they load the matrix library of SciPy, so that library
        // starts a thread for each processor. Four chains of `curve` then took 60 times as long.
        info.Environment["OPENBLAS_NUM_THREADS"] = "1";
        info.Environment["VECLIB_MAXIMUM_THREADS"] = "1";
        return info;
    }
}

/// <summary>
/// A process that keeps one compiled model and reads commands as lines of JSON. It runs fit.py, or another build of this
/// program, which answers the same commands in <see cref="Worker"/>.
/// </summary>
internal sealed class WorkerEngine : IEngine, IDisposable
{
    private readonly Process _process;
    private readonly string[] _names;
    private readonly string _scratch = Path.GetTempFileName();

    internal WorkerEngine(string name, ProcessStartInfo info, string[] parameters)
    {
        Name = name;
        _names = parameters;
        info.UseShellExecute = false;
        info.RedirectStandardInput = true;
        info.RedirectStandardOutput = true;
        _process = Process.Start(info)!;
        CompileSeconds = Read().GetProperty("compile").GetDouble();
    }

    public string Name { get; }
    public double CompileSeconds { get; }

    public Run Fit(int seed, Settings settings)
    {
        var result = Send(new
        {
            command = "fit",
            seed,
            tune = settings.Warmup,
            draws = settings.Draws,
            target = settings.Target,
            names = _names,
            @out = _scratch,
        });
        var coordinates = result.GetProperty("coordinates").EnumerateArray().Sum(e => e.GetInt32());
        var bytes = File.ReadAllBytes(_scratch);
        var values = new double[4 * settings.Draws * coordinates];
        ArgumentOutOfRangeException.ThrowIfNotEqual(bytes.Length, values.Length * sizeof(double));
        Buffer.BlockCopy(bytes, 0, values, 0, bytes.Length);
        return new(new(values, 4, settings.Draws, coordinates), result.GetProperty("sampling").GetDouble(),
            result.GetProperty("conversion").GetDouble(), result.GetProperty("steps").GetInt64(),
            result.GetProperty("warmupSteps").GetInt64(), result.GetProperty("divergences").GetInt32(),
            result.GetProperty("depthHits").GetInt32());
    }

    internal Density[] Evaluate(IReadOnlyList<Dictionary<string, double[]>> points) =>
        Send(new { command = "density", points }).Deserialize<Density[]>(JsonSerializerOptions.Web)!;

    public double GradientSeconds(IReadOnlyList<Dictionary<string, double[]>> points, double seconds) =>
        Send(new { command = "gradient", points, seconds }).GetDouble();

    private JsonElement Send(object command)
    {
        _process.StandardInput.WriteLine(JsonSerializer.Serialize(command));
        _process.StandardInput.Flush();
        return Read();
    }

    private JsonElement Read() => JsonElement.Parse(_process.StandardOutput.ReadLine()
        ?? throw new InvalidOperationException($"The {Name} process ended. See its error output."));

    public void Dispose()
    {
        _process.StandardInput.Close();
        _process.WaitForExit();
        _process.Dispose();
        File.Delete(_scratch);
    }
}

/// <summary>Answers the commands of <see cref="WorkerEngine"/> with the library that this program was built with.</summary>
internal static class Worker
{
    internal static void Serve(string model, string dataFile)
    {
        var engine = new AxiotypicEngine(model, JsonElement.Parse(File.ReadAllText(dataFile)).GetProperty(model));
        Reply(new { compile = engine.CompileSeconds });
        while (Console.ReadLine() is { } line)
        {
            var command = JsonElement.Parse(line);
            switch (command.GetProperty("command").GetString())
            {
                case "fit":
                    Reply(Fit(engine, command));
                    break;
                case "density":
                    Reply(Points(command).ConvertAll(engine.Evaluate));
                    break;
                case "gradient":
                    Reply(engine.GradientSeconds(Points(command), command.GetProperty("seconds").GetDouble()));
                    break;
                default:
                    throw new InvalidOperationException($"Unknown command: {line}");
            }
        }
    }

    private static object Fit(AxiotypicEngine engine, JsonElement command)
    {
        int Integer(string name) => command.GetProperty(name).GetInt32();
        var run = engine.Fit(Integer("seed"), new(Integer("tune"), Integer("draws"), command.GetProperty("target").GetDouble()));
        var bytes = new byte[run.Draws.Values.Length * sizeof(double)];
        Buffer.BlockCopy(run.Draws.Values, 0, bytes, 0, bytes.Length);
        File.WriteAllBytes(command.GetProperty("out").GetString()!, bytes);
        return new
        {
            run.Sampling,
            run.Conversion,
            run.Steps,
            run.WarmupSteps,
            run.Divergences,
            run.DepthHits,
            coordinates = new[] { run.Draws.Coordinates },
        };
    }

    private static List<Dictionary<string, double[]>> Points(JsonElement command) =>
        command.GetProperty("points").Deserialize<List<Dictionary<string, double[]>>>()!;

    private static void Reply(object value) => Console.WriteLine(JsonSerializer.Serialize(value, JsonSerializerOptions.Web));
}
