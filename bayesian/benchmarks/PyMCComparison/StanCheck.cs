// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>Checks the Stan declarations without installing Python or starting a timing run.</summary>
internal static class StanCheck
{
    internal const string Version = "2.40.0";

    internal static bool Installed(string cmdstan)
    {
        var makefile = Path.Combine(cmdstan, "makefile");
        if (!File.Exists(makefile) || !File.ReadLines(makefile).Contains($"CMDSTAN_VERSION := {Version}"))
        {
            Console.Error.WriteLine($"Give the directory of CmdStan {Version}.");
            return false;
        }

        return true;
    }

    internal static int Run(string directory, string cmdstan, string[] models)
    {
        if (!Installed(cmdstan))
        {
            return 2;
        }

        // Use a fresh directory under CmdStan. Make can then use relative paths, even on a different Windows drive.
        var work = Directory.CreateDirectory(Path.Combine(cmdstan, $"check-{Guid.NewGuid():N}"));
        try
        {
            Execute(cmdstan, "make", "print-compiler-flags");
            var data = Datasets.Create(directory);
            var agree = true;
            foreach (var model in models)
            {
                File.Copy(Path.Combine(directory, "stan", model + ".stan"), Path.Combine(work.FullName, model + ".stan"));
                var program = OperatingSystem.IsWindows() ? model + ".exe" : model;
                Execute(cmdstan, "make", $"{work.Name}/{program}");
                var inputs = JsonSerializer.SerializeToElement(data[model]);
                agree &= Check(work.FullName, program, model, inputs, new(model, inputs));
            }

            return agree ? 0 : 1;
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    internal static bool Check(string folder, string program, string model, JsonElement data, AxiotypicEngine ours)
    {
        var points = ours.CheckPoints();
        var positions = points.Select(point => ours.Parameters.SelectMany(p => point[p.Name]).ToArray()).ToArray();
        File.WriteAllText(Path.Combine(folder, "points.json"), JsonSerializer.Serialize(new { params_r = positions }));
        File.WriteAllText(Path.Combine(folder, "data.json"), JsonSerializer.Serialize(StanData(data)));

        // One call for all points. Keep the Jacobian of each transform into the constrained parameter space.
        var output = model + ".csv";
        Execute(folder, Path.Combine(folder, program), "log_prob", "unconstrained_params=points.json", "jacobian=1",
            "data", "file=data.json", "output", $"file={output}", "sig_figs=18");

        var rows = File.ReadLines(Path.Combine(folder, output)).Where(line => !line.StartsWith('#', StringComparison.Ordinal)).ToArray();
        var names = ours.Parameters.SelectMany(Columns).Select(name => "g_" + name);
        if (rows.Length != points.Count + 1 || rows[0] != "lp__," + string.Join(',', names))
        {
            throw new InvalidDataException($"Unexpected number of points or order of Stan coordinates for {model}.");
        }

        var value = 0.0;
        var slope = 0.0;
        var first = 0.0;
        var firstStan = 0.0;
        for (var i = 0; i < points.Count; i++)
        {
            var numbers = rows[i + 1].Split(',').Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            var left = ours.Evaluate(points[i]);
            if (numbers.Length != positions[i].Length + 1 || !numbers.All(double.IsFinite)
                || !double.IsFinite(left.Value) || !left.Gradient.Values.All(g => g.All(double.IsFinite)))
            {
                throw new InvalidDataException($"Incomplete or nonfinite result for {model} at point {i + 1}.");
            }

            var right = new Density(numbers[0], ours.Parameters.ToDictionary(p => p.Name,
                p => numbers[(1 + p.Offset)..(1 + p.Offset + p.Length)]));
            // CmdStan omits constants. Subtract the first value on each side before comparing the rest.
            if (i == 0)
            {
                first = left.Value;
                firstStan = right.Value;
            }

            var change = left.Value - first;
            var gap = Math.Abs(change - (right.Value - firstStan)) / Math.Max(1, Math.Abs(change));
            value = Math.Max(value, gap);
            slope = Math.Max(slope, left.GradientGap(right));
        }

        var agree = value < Density.Tolerance && slope < Density.Tolerance;
        Console.WriteLine(FormattableString.Invariant(
            $"{model}  {points.Count} points  {positions[0].Length} coordinates  density {value:G4}  gradient {slope:G4}  {(agree ? "pass" : "FAIL")}"));
        return agree;
    }

    internal static IEnumerable<string> Columns(ModelParameter parameter)
    {
        // Stan identifiers cannot contain the dot in the name of the weights of the approximate Gaussian process.
        var name = parameter.Name == "departure.z" ? "departure_z" : parameter.Name;
        return parameter.Length == 1 ? [name]
            : Enumerable.Range(1, parameter.Length).Select(i => $"{name}.{i}");
    }

    private static Dictionary<string, object> StanData(JsonElement data)
    {
        // Supply dimensions and convert just the group indices from zero-based to one-based.
        var fields = data.EnumerateObject().ToDictionary(p => p.Name, p => (object)p.Value);
        fields["n"] = (data.TryGetProperty("y", out var y) ? y : data.GetProperty("score")).GetArrayLength();
        if (data.TryGetProperty("x", out var x) && x[0].ValueKind == JsonValueKind.Array)
        {
            fields["k"] = x[0].GetArrayLength();
        }

        foreach (var name in new[] { "county", "pupil", "item", "clinic" })
        {
            if (data.TryGetProperty(name, out var indices))
            {
                var groups = indices.EnumerateArray().Select(i => i.GetInt32() + 1).ToArray();
                fields[name] = groups;
                if (name == "county")
                {
                    fields["counties"] = groups.Max();
                }
            }
        }

        return fields;
    }

    internal static void Execute(string folder, string command, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(command, arguments) { WorkingDirectory = folder })!;
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{command} exited with {process.ExitCode}.");
        }
    }
}
