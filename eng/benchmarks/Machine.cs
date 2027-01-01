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
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace Axiotypic.Benchmarking;

/// <summary>
/// The first row of a file of results: what can explain a difference between two files. It leaves out the names of the
/// computer and the user, because the results are public. Library is the last commit that changed the source of a
/// library, and says whether there are later edits. Inputs is a hash of the data and of what is calculated from it.
/// Settings and Harness, a hash of the code that runs and times the work, keep results of different methods apart.
/// Python, Packages and Blas are empty when only Axiotypic ran.
/// </summary>
internal sealed record Machine(string Processor, int LogicalProcessors, int VectorBits, string OS, string Architecture,
    string DotNet, string Python, string Packages, string Blas, string Library, string Inputs,
    string Settings, string Harness, int Repeats)
{
    /// <summary>Whether a library was built without optimization.</summary>
    internal static bool IsDebugBuild(Assembly library) =>
        library.GetCustomAttribute<DebuggableAttribute>()?.IsJITOptimizerDisabled == true;

    /// <param name="directory">The directory of the program, inside the repository.</param>
    /// <param name="python">The versions that the Python side reports, or null when only Axiotypic runs.</param>
    /// <param name="inputs">A hash of the data and of what is calculated from it.</param>
    /// <param name="settings">The settings of the calculations.</param>
    /// <param name="harness">A hash of the code that runs and times them.</param>
    /// <param name="repeats">How often each measurement is repeated.</param>
    internal static Machine Read(string directory, JsonElement? python, string inputs, string settings, string harness, int repeats)
    {
        string About(string name) => python?.GetProperty(name).GetString() ?? "";
        return new(Name(), Environment.ProcessorCount,
            Vector512.IsHardwareAccelerated ? 512 : Vector256.IsHardwareAccelerated ? 256 : 128,
            RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture.ToString(),
            RuntimeInformation.FrameworkDescription, About("python"), About("packages"), About("blas"), Commit(directory),
            inputs, settings, harness, repeats);
    }

    /// <summary>The first row of a file of results.</summary>
    internal JsonObject ToRow()
    {
        var row = JsonSerializer.SerializeToNode(this, JsonSerializerOptions.Web)!.AsObject();
        row.Insert(0, "kind", "machine");
        return row;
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

    /// <summary>A short hash of some text and of files, whose paths are relative to the directory.</summary>
    internal static string Hash(string directory, string data, params string[] files)
    {
        // Git can check out text with either line ending.
        var inputs = data + string.Concat(files.Select(name =>
            File.ReadAllText(Path.Combine(directory, name)).ReplaceLineEndings("\n")));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(inputs)))[..12];
    }

    /// <summary>The output of a program, or null when it is missing or fails.</summary>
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
