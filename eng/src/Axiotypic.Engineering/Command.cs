// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Engineering;

/// <summary>Runs other programs. The working directory decides which global.json and which repository they use.</summary>
internal static class Command
{
    /// <summary>Runs dotnet and shows its output.</summary>
    /// <exception cref="CheckFailedException">It failed. The message leaves out the arguments, which can hold a token.</exception>
    public static void RunDotNet(string directory, params IEnumerable<string> arguments)
    {
        string[] all = [.. arguments];
        var status = Process.Run(new ProcessStartInfo("dotnet", all) { WorkingDirectory = directory });
        if (status.ExitCode != 0)
        {
            throw new CheckFailedException($"dotnet {all[0]} failed with exit code {status.ExitCode}.");
        }
    }

    /// <summary>Runs a program and keeps its output.</summary>
    public static ProcessTextOutput Capture(string directory, string program, params IEnumerable<string> arguments)
    {
        return Capture(directory, Timeout.InfiniteTimeSpan, program, arguments);
    }

    /// <summary>Runs a program for no longer than a limit, and keeps its output.</summary>
    /// <exception cref="TimeoutException">The program did not end in time, so it was stopped.</exception>
    public static ProcessTextOutput Capture(
        string directory, TimeSpan limit, string program, params IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(program, arguments)
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        return Process.RunAndCaptureText(start, limit);
    }

    /// <summary>Runs Git and returns its output without the last line ending.</summary>
    /// <exception cref="CheckFailedException">Git failed. The message is <paramref name="failure"/> and Git's own.</exception>
    public static string Git(string directory, string failure, params IEnumerable<string> arguments)
    {
        var result = Capture(directory, "git", arguments);
        return result.ExitStatus.ExitCode == 0
            ? result.StandardOutput.TrimEnd('\r', '\n')
            : throw new CheckFailedException($"{failure} {result.StandardError}".TrimEnd());
    }

    /// <summary>Asks MSBuild whether a Release build of a project is packable.</summary>
    /// <remarks>
    /// This is the value that the release packs with. The project file alone can hold a condition or a property, or leave
    /// the value to a file that it imports. MSBuild runs in the checkout, because an earlier release can pin an SDK that
    /// is no longer installed.
    /// </remarks>
    public static bool IsPackable(Checkout checkout, string project)
    {
        var result = Capture(
            checkout.Root, "dotnet", "msbuild", project, "-getProperty:IsPackable", "-p:Configuration=Release");
        return result.ExitStatus.ExitCode == 0
            ? !result.StandardOutput.Trim().Equals("false", StringComparison.OrdinalIgnoreCase)
            : throw new CheckFailedException(
                $"Cannot read IsPackable from {project}. {result.StandardOutput}{result.StandardError}");
    }
}
