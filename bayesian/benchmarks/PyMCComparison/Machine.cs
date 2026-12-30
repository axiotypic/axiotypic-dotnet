// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>
/// The first row of a file of results: what can explain a difference between two files. It leaves out the names of the
/// computer and the user, because the results are public. Library is the last commit that changed the source of a
/// library, and says whether there are later edits. Inputs is a hash of the data and of both declarations of the models.
/// Settings and Harness, a hash of the code that runs and times the fits, keep results of different methods apart.
/// Python, Packages and Blas are empty when only Axiotypic ran.
/// </summary>
internal sealed record Machine(string Processor, int LogicalProcessors, int VectorBits, string OS, string Architecture,
    string DotNet, string Python, string Packages, string Blas, string Library, string Inputs,
    string Settings, string Harness, int Repeats)
{
    /// <summary>Whether the library that this program uses was built without optimization.</summary>
    internal static bool IsDebugBuild =>
        typeof(NutsOptions).Assembly.GetCustomAttribute<DebuggableAttribute>()?.IsJITOptimizerDisabled == true;

    internal static Machine Read(string directory, string data, int repeats, bool python)
    {
        var about = python
            ? JsonElement.Parse(Output(PythonScript.Python(directory), Path.Combine(directory, "fit.py"), "about")
                ?? throw new InvalidOperationException("The Python environment does not work. Run 'uv sync --locked'."))
            : (JsonElement?)null;
        string About(string name) => about?.GetProperty(name).GetString() ?? "";
        return new(Name(), Environment.ProcessorCount,
            Vector512.IsHardwareAccelerated ? 512 : Vector256.IsHardwareAccelerated ? 256 : 128,
            RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture.ToString(),
            RuntimeInformation.FrameworkDescription, About("python"), About("packages"), About("blas"), Commit(directory),
            Hash(directory, data, "Models.cs", "models.py"), DescribeSettings(),
            Hash(directory, "", "Study.cs", "Engines.cs", "Timing.cs", "Scoring.cs", "fit.py"), repeats);
    }

    /// <summary>Installs the locked Python packages, which takes no time when they are already there.</summary>
    internal static void InstallPython(string directory)
    {
        if (Output("uv", "sync", "--locked", "--project", directory) is null)
        {
            throw new InvalidOperationException(
                "'uv sync --locked' failed. Install uv from https://docs.astral.sh/uv/, or run the command to see why.");
        }
    }

    internal static string Name()
    {
        if (OperatingSystem.IsWindows())
        {
            return (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                "ProcessorNameString", null) as string)?.Trim() ?? "unknown";
        }

        if (OperatingSystem.IsMacOS())
        {
            return Output("sysctl", "-n", "machdep.cpu.brand_string") ?? "unknown";
        }

        const string Label = "Model name:";
        return Output("lscpu")?.Split('\n').Select(line => line.Trim())
            .FirstOrDefault(line => line.StartsWith(Label, StringComparison.Ordinal))?[Label.Length..].Trim() ?? "unknown";
    }

    internal static string Commit(string directory)
    {
        const string Sources = ":(top,glob)*/src/**";
        var commit = Output("git", "-C", directory, "log", "-1", "--format=%h", "--abbrev=12", "--", Sources);
        return commit is null or "" ? "unknown"
            : Output("git", "-C", directory, "status", "--porcelain", "--", Sources) is "" ? commit
            : $"{commit} with edits";
    }

    // For each part that samples: warmup, draws and target acceptance, once if every engine has the same.
    private static string DescribeSettings() => string.Join("; ", Study.Parts[2..].Select(part =>
    {
        var settings = Study.Engines.Select(engine => Study.SettingsFor(part, engine)).ToArray();
        var text = settings.Select(s => FormattableString.Invariant($"{s.Warmup}/{s.Draws}/{s.Target}")).ToArray();
        return $"{part} " + (settings.Distinct().Count() == 1 ? text[0]
            : string.Join(", ", Study.Engines.Zip(text, (engine, t) => $"{engine} {t}")));
    }));

    private static string Hash(string directory, string data, params string[] files)
    {
        // Git can check out text with either line ending.
        var inputs = data + string.Concat(files.Select(name =>
            File.ReadAllText(Path.Combine(directory, name)).ReplaceLineEndings("\n")));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(inputs)))[..12];
    }

    // Returns null when the program is missing or fails.
    internal static string? Output(string program, params string[] arguments)
    {
        var info = new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, UseShellExecute = false };
        // lscpu translates its labels.
        info.Environment["LC_ALL"] = "C";
        try
        {
            using var process = Process.Start(info)!;
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            return process.ExitCode == 0 ? output : null;
        }
        catch (Win32Exception)
        {
            return null;
        }
    }
}
