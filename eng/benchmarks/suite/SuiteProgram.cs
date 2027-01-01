// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Axiotypic.Benchmarking.Suite;

/// <summary>
/// A program that times the cases in its Cases directory against another library, whose name it gets, and against an
/// older version of Axiotypic.
/// </summary>
internal sealed class SuiteProgram(string directory, string other)
{
    internal static readonly string[] Parts = ["one-thread", "all-threads"];

    // A new suite needs no list of its cases. An older version that cannot build one then leaves out its file alone.
    private readonly Case[] _cases =
    [
        .. typeof(SuiteProgram).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Case)) && !t.IsAbstract)
            .Select(t => (Case)Activator.CreateInstance(t, nonPublic: true)!).OrderBy(c => c.Name, StringComparer.Ordinal),
    ];

    private readonly string _script = Path.Combine(directory, "../../../eng/benchmarks/suite/serve.py");

    // Naming a type of a library here would tie every case to it, also in an older version that lacks the type.
    private static bool IsDebugBuild => typeof(SuiteProgram).Assembly.GetReferencedAssemblies()
        .Where(name => name.Name!.StartsWith("Axiotypic.", StringComparison.Ordinal)).Select(Assembly.Load)
        .Any(Machine.IsDebugBuild);

    private string Usage => $"""
        Compare.cs run <file> [part ...] [case ...] [--repeats <n>] [--no-python]
            Checks that the answers agree, times each case and adds the rows to the file. It skips what the file already
            has, so run the same command again to continue after a stop. The default is everything, with 3 repeats.
            With --no-python it times Axiotypic alone, and needs no Python.
        Compare.cs report <file> [file ...]
            Writes tables from one file, or compares the machines of several.
        Compare.cs versions <commit> [part ...] [case ...] [--pairs <n>] [--limit <ratio>] [--results <file>]
            Times the library of that commit against the one in this checkout, edits included. It exits with 1 when
            a case is slower beyond the limit. The default is everything, 9 pairs, and a limit of 1.1, which is a tenth
            slower. With --results it also writes the ratio of each pair to a new file.
        Parts: {string.Join(' ', Parts)}
        Cases: {string.Join(' ', _cases.Select(c => c.Name))}
        """;

    /// <summary>Runs a command and returns the exit code.</summary>
    internal int Run(string[] args)
    {
        string[] names = [.. _cases.Select(c => c.Name)];
        if (args is ["run" or "versions", ..] && IsDebugBuild)
        {
            Console.Error.WriteLine("This is a Debug build, which can be ten times as slow. Add '-c Release' before the '--'.");
            return 2;
        }

        switch (args)
        {
            case ["run", var file, .. var rest]
                when Selection.Parse(rest, Parts, names, ["--repeats"], ["--no-python"]) is { } chosen
                    && chosen.Count("--repeats", 3) is { } repeats and >= 1:
                return Time(file, chosen, repeats, python: !chosen.Has("--no-python"));
            case ["report", _, ..]:
                SuiteReport.Write(other, args[1..], Console.Out);
                return 0;
            case ["versions", var commit, .. var rest]
                when Selection.Parse(rest, Parts, names, ["--pairs", "--limit", "--results"], []) is { } chosen
                    && chosen.Count("--pairs", 9) is { } pairs and >= Judgment.FewestPairs
                    && chosen.Ratio("--limit", 1.1) is { } limit and >= 1:
                return Versions(commit, chosen, pairs, limit);
            case ["list"]:
                // Versions asks an older build of this program which cases it has.
                Console.WriteLine(JsonSerializer.Serialize(names));
                return 0;
            case ["serve", var name, var size, var threads, var shift]:
                // Time and Versions start this program and send it commands.
                Serve(Find(name), int.Parse(size, CultureInfo.InvariantCulture), int.Parse(threads, CultureInfo.InvariantCulture),
                    int.Parse(shift, CultureInfo.InvariantCulture));
                return 0;
            default:
                Console.Error.WriteLine(Usage);
                return 2;
        }
    }

    private Case Find(string name) => _cases.Single(c => c.Name == name);

    /// <summary>
    /// Whether a part times a case. On its own, Axiotypic has nothing to show with more threads than it uses.
    /// </summary>
    internal static bool IsTimed(string part, Case item, bool python) =>
        part == "one-thread" || item.UsesThreads || (python && item.HasPython);

    // Without this, a command that times nothing would report success.
    private bool IsEmpty(Selection selection, bool python)
    {
        if (selection.Parts.Any(part => Rows(selection).Any(r => IsTimed(part, r.Case, python))))
        {
            return false;
        }

        Console.Error.WriteLine($"There is nothing to time: Axiotypic uses one thread for {string.Join(", ", selection.Names)}. Choose the part one-thread.");
        return true;
    }

    private int Time(string file, Selection selection, int repeats, bool python)
    {
        if (IsEmpty(selection, python))
        {
            return 2;
        }

        JsonElement? about = null;
        if (python)
        {
            PythonEnvironment.Install(directory);
            about = PythonEnvironment.About(directory, _script, "about", directory);
        }

        if (ResultFile.Open(file, About(about, repeats).ToRow(), Console.Error) is not { } results)
        {
            return 2;
        }

        var done = results.Earlier.Select(r => ((string)r["part"]!, (string)r["case"]!, (int)r["size"]!)).ToHashSet();
        var failures = new List<string>();
        var clock = Stopwatch.StartNew();
        foreach (var part in selection.Parts)
        {
            foreach (var (item, size) in Rows(selection).Where(r => IsTimed(part, r.Case, python) && !done.Contains((part, r.Case.Name, r.Size))))
            {
                try
                {
                    var rows = Time(part, item, size, repeats, python && item.HasPython);
                    results.Add(rows.Select(r => r.ToJsonString()));
                    Console.Error.WriteLine($"{clock.Elapsed:hh\\:mm\\:ss} {part} {item.Name} {size}: {string.Join(", ", rows.Where(r => r.ContainsKey("seconds")).GroupBy(r => (string)r["engine"]!).Select(g => $"{g.Key} {ReportTables.Digits(1e6 * g.Min(r => (double)r["seconds"]!))} µs"))}");
                }
                catch (Exception error) when (error is InvalidDataException or WorkerEndedException)
                {
                    failures.Add($"{part} {item.Name} {size} ({error.Message})");
                    Console.Error.WriteLine($"{clock.Elapsed:hh\\:mm\\:ss} {failures[^1]}");
                }
            }
        }

        if (failures.Count > 0)
        {
            Console.Error.WriteLine($"Failed, and left out of the file: {string.Join(", ", failures)}.");
            return 1;
        }

        return 0;
    }

    private Machine About(JsonElement? python, int repeats)
    {
        string[] inputs = [.. Directory.EnumerateFiles(Path.Combine(directory, "Cases"), "*.cs").Order(StringComparer.Ordinal), "cases.py"];
        return Machine.Read(directory, python, Machine.Hash(directory, "", inputs), "",
            Machine.Hash(Path.GetDirectoryName(_script)!, "", "Case.cs", "FixedRandom.cs", "SuiteProgram.cs", "serve.py", "../TurnTimer.cs",
                "../PythonEnvironment.cs"), repeats);
    }

    private List<JsonObject> Time(string part, Case item, int size, int repeats, bool python)
    {
        var inputs = Path.GetTempFileName();
        try
        {
            File.WriteAllText(inputs, JsonSerializer.Serialize(item.Inputs(size)));
            // New processes for each repeat, so that the repeats show how much the processes differ.
            return [.. Enumerable.Range(0, repeats).SelectMany(repeat => TimeOnce(part, item, size, repeat, python ? inputs : null))];
        }
        finally
        {
            File.Delete(inputs);
        }
    }

    // Asks each new process for an answer before it times anything. A process whose solver stops early ends there, so its
    // short time cannot count, also when there is nothing to compare with.
    private List<JsonObject> TimeOnce(string part, Case item, int size, int repeat, string? inputs)
    {
        using var ours = Start("axiotypic", Environment.ProcessPath!, item, size, part, repeat);
        using var theirs = inputs is null ? null : Python(part, item, size, inputs);
        var rows = new List<JsonObject>();
        var answer = Answer(ours);
        if (theirs is not null)
        {
            var gap = Agree(item, answer, Answer(theirs));
            if (repeat == 0)
            {
                var row = Row(part, item, size, "check");
                row["gap"] = gap;
                row["tolerance"] = item.Tolerance;
                rows.Add(row);
            }
        }

        WorkerProcess[] workers = theirs is null ? [ours] : [ours, theirs];
        var timer = Timer(workers);
        timer.WarmUp();
        foreach (var (worker, seconds) in workers.Zip(timer.Measure()))
        {
            var row = Row(part, item, size, "time");
            row["engine"] = worker.Name;
            row["threads"] = worker == ours ? Threads(part, item) : JsonNode.Parse(theirs!.Send(new { command = "threads" }).GetRawText());
            row["seconds"] = seconds;
            rows.Add(row);
        }

        return rows;
    }

    private static JsonObject Row(string part, Case item, int size, string kind) =>
        new() { ["kind"] = kind, ["part"] = part, ["case"] = item.Name, ["size"] = size, ["unit"] = item.Unit };

    private int Versions(string commit, Selection selection, int pairs, double limit)
    {
        if (IsEmpty(selection, python: false))
        {
            return 2;
        }

        return OldVersion.Compare(directory, commit, "case", selection.Text("--results"), () => About(null, pairs), limit, (old, record) =>
        {
            var known = JsonSerializer.Deserialize<string[]>(Machine.Output(old.Program, "list")
                ?? throw new InvalidOperationException($"The program built from {old.Commit} does not start."))!;
            var rows = Rows(selection).ToDictionary(r => FormattableString.Invariant($"{r.Case.Name}, {r.Size:N0} {r.Case.Unit}"));
            return VersionTable.Write((old.Commit, Machine.Commit(directory)), "case", ["Time on one thread", "Time on all threads"],
                rows.Keys, selection.Parts, pairs, limit, (name, parts, firstPair) =>
                {
                    var (item, size) = rows[name];
                    return known.Contains(item.Name) ? Measure(name, item, size, old.Program, parts, firstPair, pairs) : null;
                }, Console.Out, record);
        }, Console.Out);
    }

    private static Ratios[] Measure(string name, Case item, int size, string program, string[] parts, int firstPair, int pairs)
    {
        Ratios[] ratios = [.. Parts.Select(part => new Ratios(part, part, []))];
        foreach (var part in ratios.Where(r => parts.Contains(r.Part) && IsTimed(r.Part, item, python: false)))
        {
            for (var pair = firstPair; pair < firstPair + pairs; pair++)
            {
                // New processes for each pair, because the memory layout and the choices of the JIT differ between processes.
                using var before = Start("old", program, item, size, part.Part, pair);
                using var after = Start("new", Environment.ProcessPath!, item, size, part.Part, pair);
                Agree(item, Answer(after), Answer(before));
                var oldFirst = pair % 2 == 0;
                var timer = Timer(oldFirst ? [before, after] : [after, before]);
                timer.WarmUp();
                var seconds = timer.Measure();
                var (oldTime, newTime) = oldFirst ? (seconds[0], seconds[1]) : (seconds[1], seconds[0]);
                part.Values.Add(newTime / oldTime);
                Console.Error.WriteLine(ReportTables.Invariant($"{name} {part.Measure} pair {pair + 1}: old {ReportTables.Digits(1e6 * oldTime)} µs, new {ReportTables.Digits(1e6 * newTime)} µs, ratio {part.Values[^1]:F3}"));
            }
        }

        return ratios;
    }

    // Returns the gap between the answers.
    private static double Agree(Case item, double[] first, double[] second) =>
        item.Disagreement(first, second) is { } problem ? throw new InvalidDataException(problem) : item.Gap(first, second);

    private static double[] Answer(WorkerProcess worker) => worker.Send(new { command = "answer" }).Deserialize<double[]>()!;

    private static TurnTimer Timer(WorkerProcess[] workers) =>
        new([.. workers.Select(w => (Func<double>)(() => w.Send(new { command = "time", seconds = 0.05 }).GetDouble()))]);

    private IEnumerable<(Case Case, int Size)> Rows(Selection selection) =>
        from item in _cases where selection.Names.Contains(item.Name) from size in item.Sizes select (item, size);

    // The most threads that a call of Axiotypic may use.
    private static int Threads(string part, Case item) => part == "one-thread" || !item.UsesThreads ? 1 : Environment.ProcessorCount;

    // A cache line holds eight numbers. Over eight processes, the arrays start at each place in it once.
    private static WorkerProcess Start(string name, string program, Case item, int size, string part, int repeat) =>
        new(name, new(program, ["serve", item.Name, $"{size}", $"{Threads(part, item)}", $"{repeat % 8}"]));

    private WorkerProcess Python(string part, Case item, int size, string inputs) =>
        new(other.ToLowerInvariant(), PythonEnvironment.Start(directory, part == "one-thread" ? 1 : null,
            _script, "serve", directory, item.Name, $"{size}", inputs));

    // Answers the commands of Time and Versions, one line of JSON for each.
    private static void Serve(Case item, int size, int threads, int shift)
    {
        // Where an array starts within a cache line can change the time of a short calculation by a quarter. Without
        // this, the length of the path of the program decides it, because the runtime allocates that text first, and
        // then every pair of processes repeats the same error.
        var padding = new long[shift];
        var calculation = item.Prepare(size, item.Inputs(size), threads);
        while (Console.ReadLine() is { } line)
        {
            var command = JsonElement.Parse(line);
            if (command.GetProperty("command").GetString() == "answer")
            {
                calculation.Run();
                var answer = calculation.Answer();
                Console.WriteLine(JsonSerializer.Serialize(answer.All(double.IsFinite) ? answer
                    : throw new InvalidOperationException($"An answer of {item.Name} is not finite.")));
            }
            else
            {
                Console.WriteLine(JsonSerializer.Serialize(TurnTimer.SecondsPerCall(Batch, command.GetProperty("seconds").GetDouble())));
            }
        }

        GC.KeepAlive(padding);

        double Batch(int calls)
        {
            var clock = Stopwatch.GetTimestamp();
            for (var i = 0; i < calls; i++)
            {
                calculation.Run();
            }

            return Stopwatch.GetElapsedTime(clock).TotalSeconds;
        }
    }
}
