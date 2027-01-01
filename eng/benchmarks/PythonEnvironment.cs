// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;

namespace Axiotypic.Benchmarking;

/// <summary>The Python environment of a comparison, which uv keeps next to its pyproject.toml.</summary>
internal static class PythonEnvironment
{
    /// <summary>Installs the locked packages, which takes no time when they are already there.</summary>
    internal static void Install(string directory)
    {
        if (Machine.Output("uv", "sync", "--locked", "--project", directory) is null)
        {
            throw new InvalidOperationException(
                "'uv sync --locked' failed. Install uv from https://docs.astral.sh/uv/, or run the command to see why.");
        }
    }

    /// <summary>The versions of Python, the packages and the matrix library, which the script prints when asked.</summary>
    internal static JsonElement About(string directory, params string[] arguments) =>
        JsonElement.Parse(Machine.Output(Python(directory), arguments)
            ?? throw new InvalidOperationException("The Python environment does not work. Run 'uv sync --locked'."));

    /// <summary>
    /// Describes a process that runs a script. Matrix routines use the number of threads given, or their own default
    /// when it is null.
    /// </summary>
    internal static ProcessStartInfo Start(string directory, int? threads, params string[] arguments)
    {
        var info = new ProcessStartInfo(Python(directory), arguments);
        foreach (var name in (string[])["OPENBLAS_NUM_THREADS", "VECLIB_MAXIMUM_THREADS"])
        {
            info.Environment.Remove(name);
            if (threads is { } count)
            {
                info.Environment[name] = $"{count}";
            }
        }

        return info;
    }

    private static string Python(string directory) =>
        Path.Combine(directory, ".venv", OperatingSystem.IsWindows() ? "Scripts/python.exe" : "bin/python");
}
