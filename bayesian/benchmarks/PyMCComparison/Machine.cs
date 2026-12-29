// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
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
/// </summary>
internal sealed record Machine(string Processor, int LogicalProcessors, int VectorBits, string OS, string Architecture,
    string DotNet, string Python, string Packages, string Blas, string Library, string Inputs, int Repeats)
{
    internal static Machine Read(string directory, string data, int repeats)
    {
        var python = JsonElement.Parse(Output(PythonEngine.Python(directory), Path.Combine(directory, "fit.py"), "about")
            ?? throw new InvalidOperationException("The Python environment does not work. Run 'uv sync --locked'."));
        return new(Name(), Environment.ProcessorCount,
            Vector512.IsHardwareAccelerated ? 512 : Vector256.IsHardwareAccelerated ? 256 : 128,
            RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture.ToString(),
            RuntimeInformation.FrameworkDescription, python.GetProperty("python").GetString()!,
            python.GetProperty("packages").GetString()!, python.GetProperty("blas").GetString()!, Commit(directory),
            Hash(directory, data), repeats);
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

    private static string Name()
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

    private static string Commit(string directory)
    {
        const string Sources = ":(top,glob)*/src/**";
        var commit = Output("git", "-C", directory, "log", "-1", "--format=%h", "--abbrev=12", "--", Sources);
        return commit is null or "" ? "unknown"
            : Output("git", "-C", directory, "status", "--porcelain", "--", Sources) is "" ? commit
            : $"{commit} with edits";
    }

    private static string Hash(string directory, string data)
    {
        // Git can check out text with either line ending.
        string Text(string name) => File.ReadAllText(Path.Combine(directory, name)).ReplaceLineEndings("\n");
        var inputs = data + Text("Models.cs") + Text("models.py");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(inputs)))[..12];
    }

    // Returns null when the program is missing or fails.
    private static string? Output(string program, params string[] arguments)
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
