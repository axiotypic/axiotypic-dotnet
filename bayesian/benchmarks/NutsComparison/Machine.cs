// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Axiotypic.Statistics.Bayesian.Comparison;

// Each archived row holds these fields, in this order.
internal sealed record Machine(string Sdk, string Runtime, string OS, string Architecture, int LogicalProcessors)
{
    internal static Machine Read()
    {
        var info = new ProcessStartInfo("dotnet", "--version") { RedirectStandardOutput = true, UseShellExecute = false };
        using var sdk = Process.Start(info)!;
        var version = sdk.StandardOutput.ReadToEnd().Trim();
        sdk.WaitForExit();
        return sdk.ExitCode == 0
            ? new(version, RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
                RuntimeInformation.ProcessArchitecture.ToString(), Environment.ProcessorCount)
            : throw new InvalidOperationException($"'dotnet --version' exited with {sdk.ExitCode}.");
    }
}
