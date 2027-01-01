// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>Runs one part of the comparison for one model at a time. Without Python, it times Axiotypic alone.</summary>
internal sealed class Study(string directory, string dataFile, string part, bool python, Action<JsonObject> output)
{
    internal static readonly string[] Parts = ["check", "gradients", "matched", "defaults", "launch"];
    internal static readonly string[] Engines = ["axiotypic", "nutpie", "pymc"];

    /// <summary>What an engine runs in one part.</summary>
    internal static Settings SettingsFor(string part, string engine)
    {
        if (part != "defaults")
        {
            return new(1000, 1000, 0.9);
        }

        // pm.sample leaves the warmup and the target to the sampler. These are the defaults of the locked versions.
        var options = new NutsOptions(1);
        return engine switch
        {
            "axiotypic" => new(options.Warmup, options.Draws, options.TargetAcceptance),
            "nutpie" => new(400, 1000, 0.8),
            _ => new(1000, 1000, 0.8),
        };
    }

    /// <summary>For each part that samples: warmup, draws and target acceptance, once if every engine has the same.</summary>
    internal static string DescribeSettings() => string.Join("; ", Parts[2..].Select(part =>
    {
        var settings = Engines.Select(engine => SettingsFor(part, engine)).ToArray();
        var text = settings.Select(s => FormattableString.Invariant($"{s.Warmup}/{s.Draws}/{s.Target}")).ToArray();
        return $"{part} " + (settings.Distinct().Count() == 1 ? text[0]
            : string.Join(", ", Engines.Zip(text, (engine, t) => $"{engine} {t}")));
    }));

    private readonly JsonElement _data = JsonElement.Parse(File.ReadAllText(dataFile));

    /// <summary>Runs the part. Returns false when the two declarations of the model disagree.</summary>
    internal bool Run(string model, int repeats)
    {
        switch (part)
        {
            case "check":
                return Check(model);
            case "gradients":
                Gradients(model);
                break;
            case "matched":
            case "defaults":
                Fit(model, repeats);
                break;
            default:
                // A launch varies less than a fit, because most of it is the same work each time.
                Launch(model, Math.Min(repeats, 3));
                break;
        }

        return true;
    }

    /// <summary>Compares log densities and gradients at the same points. Returns whether they agree.</summary>
    private bool Check(string model)
    {
        var ours = Ours(model);
        using var theirs = Python(model, "pymc", ours);
        var points = ours.Points(5, posterior: false);
        points.AddRange(ours.Points(5, posterior: true));
        var left = points.ConvertAll(ours.Evaluate);
        var right = theirs.Evaluate(points);
        var value = left.Zip(right, (a, b) => Math.Abs(a.Value - b.Value) / Math.Max(1, Math.Abs(a.Value))).Max();
        var slope = left.Zip(right, (a, b) => a.GradientGap(b)).Max();
        var agree = value < 1e-8 && slope < 1e-8;
        Write(new { kind = "density", model, coordinates = ours.Parameters.Sum(p => p.Length), value, slope, agree });
        return agree;
    }

    /// <summary>Times fits in processes that have already compiled and fitted the model once.</summary>
    private void Fit(string model, int repeats)
    {
        var ours = Ours(model);
        var names = ours.Parameters.SelectMany(p => Enumerable.Range(0, p.Length)
            .Select(i => p.Length == 1 ? p.Name : $"{p.Name}[{i}]")).ToArray();
        using var nutpie = python ? Python(model, "nutpie", ours) : null;
        using var pymc = python ? Python(model, "pymc", ours) : null;
        IEngine[] engines = [ours, .. Others(nutpie, pymc)];
        foreach (var engine in engines)
        {
            // The JIT keeps optimizing over the first few fits. numba compiles before the first one.
            for (var primer = 0; primer < (engine == ours ? 3 : 1); primer++)
            {
                var clock = Stopwatch.GetTimestamp();
                _ = engine.Fit(1000 - primer, SettingsFor(part, engine.Name));
                Write(new
                {
                    kind = "primer",
                    model,
                    engine = engine.Name,
                    compile = engine.CompileSeconds,
                    seconds = Stopwatch.GetElapsedTime(clock).TotalSeconds,
                });
            }
        }

        var scores = engines.ToDictionary(e => e.Name, _ => new List<Score>());
        for (var repeat = 0; repeat < repeats; repeat++)
        {
            for (var k = 0; k < engines.Length; k++)
            {
                // Rotate the order so that a slow spell on the machine cannot fall on one engine alone.
                var engine = engines[(repeat + k) % engines.Length];
                var used = SettingsFor(part, engine.Name);
                var run = engine.Fit(1001 + repeat, used);
                var score = Score.Measure(run.Draws);
                scores[engine.Name].Add(score);
                Write(new
                {
                    kind = "fit",
                    model,
                    engine = engine.Name,
                    seed = 1001 + repeat,
                    settings = used,
                    run.Sampling,
                    run.Conversion,
                    run.WarmupSteps,
                    run.Steps,
                    run.Divergences,
                    run.DepthHits,
                    score.Bulk,
                    score.Tail,
                    score.RHat,
                    worst = names[score.WorstCoordinate],
                });
            }
        }

        foreach (var other in engines[1..])
        {
            Compare(model, other.Name, names, scores["axiotypic"], scores[other.Name]);
        }
    }

    /// <summary>Times one gradient on one thread at draws from the posterior.</summary>
    private void Gradients(string model)
    {
        var ours = Ours(model);
        var points = ours.Points(8, posterior: true);
        using var nutpie = python ? Python(model, "nutpie", ours) : null;
        using var pymc = python ? Python(model, "pymc", ours) : null;
        IEngine[] engines = [ours, .. Others(nutpie, pymc)];
        var timer = GradientTimer.Of(engines, points);
        timer.WarmUp();
        for (var repeat = 0; repeat < 3; repeat++)
        {
            foreach (var (engine, seconds) in engines.Zip(timer.Measure()))
            {
                Write(new { kind = "gradient", model, engine = engine.Name, seconds });
            }
        }
    }

    /// <summary>Times a script that fits the model once, from the start of its process to the end.</summary>
    private void Launch(string model, int repeats)
    {
        var settings = SettingsFor(part, "");
        var engines = python ? Engines : Engines[..1];
        for (var repeat = 0; repeat < repeats; repeat++)
        {
            for (var k = 0; k < engines.Length; k++)
            {
                var engine = engines[(repeat + k) % engines.Length];
                string[] rest = [dataFile, $"{2000 + repeat}", $"{settings.Warmup}", $"{settings.Draws}",
                    FormattableString.Invariant($"{settings.Target}")];
                var info = engine == "axiotypic"
                    ? new ProcessStartInfo(Environment.ProcessPath!, ["once", model, .. rest])
                    : PythonScript.Start(directory, ["once", model, engine, .. rest]);
                info.RedirectStandardOutput = true;
                info.UseShellExecute = false;
                var clock = Stopwatch.GetTimestamp();
                using var process = Process.Start(info)!;
                process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                var seconds = Stopwatch.GetElapsedTime(clock).TotalSeconds;
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException($"{engine} exited with {process.ExitCode} for {model}.");
                }

                Write(new { kind = "launch", model, engine, repeat, seconds });
            }
        }
    }

    private void Compare(string model, string engine, string[] names, List<Score> ours, List<Score> theirs)
    {
        var left = Score.Pool(ours.ConvertAll(s => s.Means));
        var right = Score.Pool(theirs.ConvertAll(s => s.Means));
        var gaps = left.Zip(right, (a, b) => Math.Abs(a.Mean - b.Mean)).ToArray();
        var scale = Enumerable.Range(0, names.Length).Select(j => ours.Average(s => s.Deviations[j])).ToArray();
        Write(new
        {
            kind = "agreement",
            model,
            engine,
            comparisons = 2 * names.Length,
            means = Score.LargestDifference(left, right),
            squares = Score.LargestDifference(Score.Pool(ours.ConvertAll(s => s.Squares)),
                Score.Pool(theirs.ConvertAll(s => s.Squares))),
            largestGapInDeviations = gaps.Zip(scale, (gap, sd) => gap / sd).Max(),
        });
    }

    private AxiotypicEngine Ours(string model) => new(model, _data.GetProperty(model));

    private WorkerEngine Python(string model, string engine, AxiotypicEngine ours) =>
        new(engine, PythonScript.Start(directory, "serve", model, engine, dataFile), [.. ours.Parameters.Select(p => p.Name)]);

    private static IEnumerable<IEngine> Others(params IEngine?[] engines) => engines.OfType<IEngine>();

    private void Write(object row)
    {
        var node = JsonSerializer.SerializeToNode(row, JsonSerializerOptions.Web)!.AsObject();
        node.Insert(1, "part", part);
        output(node);
    }
}
