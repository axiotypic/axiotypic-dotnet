// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace NutsMemory;

internal static class Replication
{
    private const string Revision = "7484994c7f9922569fdbb17aaadff7389059113e609eb82aaacb423376fc9b02";
    private const string Original = "63306245878517605c0fe11758956e5eca46769fc904f9dd9d35235b4a1be994";

    // The last revision of the driver that uses the library names of the two revisions above.
    private const string Driver = "ad934b5431475ac6319e6d28477dc16b7e2a49130e7c605e534698bccad46c0b";
    private const string Study = "notes/performance/nuts-memory";
    private const string Sampling = "bayesian/src/Axiotypic.Bayesian/Sampling";

    internal static string Prepare(string directory)
    {
        var output = Directory.CreateDirectory(directory);
        if (output.EnumerateFileSystemInfos().Any())
        {
            throw new IOException($"Choose an empty output directory. {output.FullName} already contains files.");
        }

        return output.FullName;
    }

    internal static void Run(string study, string directory, bool smoke)
    {
        var output = Prepare(directory);
        var measurements = Path.Combine(output, smoke ? "smoke.csv" : "ownership.csv");
        var root = Path.GetFullPath(Path.Combine(study, "../../.."));
        var temp = Directory.CreateTempSubdirectory("nuts-");
        try
        {
            string At(string name) => Path.Combine(temp.FullName, name);
            string Source(string name, string file) => Path.Combine(At(name), Sampling, file);

            // Extract from Git objects, never from the caller's working tree. All four builds use the same driver.
            Archive(root, Revision, At("main.zip"));
            Archive(root, Original, At("old.zip"), Sampling);
            ZipFile.ExtractToDirectory(At("old.zip"), At("old"));
            string[] builds = ["main", "before", "oneMiB", "beforeOneMiB"];
            foreach (var build in builds)
            {
                ZipFile.ExtractToDirectory(At("main.zip"), At(build));
            }

            var runner = Path.Combine(At("main"), Study);
            Execute(At("old"), "git", "apply", Path.Combine(runner, "bounded.patch"));
            foreach (var build in new[] { "before", "beforeOneMiB" })
            {
                File.Copy(Source("old", "NutsTrajectory.cs"), Source(build, "NutsTrajectory.cs"), overwrite: true);
            }

            foreach (var build in new[] { "oneMiB", "beforeOneMiB" })
            {
                File.Copy(Source("old", "NutsWorkspace.cs"), Source(build, "NutsWorkspace.cs"), overwrite: true);
            }

            var assemblies = builds.Select(build =>
            {
                Console.WriteLine($"Building {build} at {Revision[..8]}.");
                var path = Execute(At(build), "dotnet", "run", "--file", $"{Study}/Compare.cs", "-c", "Release", "--", "path")
                    .Split('\n')[^1].Trim();
                return File.Exists(path) ? path : throw new InvalidDataException($"Missing {build} assembly: {path}");
            }).ToArray();

            Archive(root, Driver, At("driver.zip"), $"{Study}/Ownership.cs");
            ZipFile.ExtractToDirectory(At("driver.zip"), At("main"));
            Execute(At("main"), "dotnet", "build", $"{Study}/Ownership.cs", "-c", "Release");
            using var host = new StreamWriter(File.Open(Path.Combine(output, "machine.txt"), FileMode.CreateNew, FileAccess.Write))
            { AutoFlush = true };
            host.WriteLine($"Sampler {Revision}, pre-fix source from {Original} and bounded.patch");
            host.WriteLine($"dotnet run --file {Study}/Replicate.cs -c Release -- {(smoke ? "smoke" : "run")} <output>");
            host.WriteLine($"Release JIT, four chains, four workers, {(smoke ? "setup check" : "full run")}");
            host.WriteLine($"OS {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
            host.WriteLine($"SDK {Execute(At("main"), "dotnet", "--version")}, {RuntimeInformation.FrameworkDescription} " +
                $"({RuntimeInformation.ProcessArchitecture}), {Environment.ProcessorCount} logical CPUs available to .NET");
            host.WriteLine("Add any missing CPU model, physical/logical cores, RAM, competing work and swap observations.");
            RecordHost(host);
            Console.WriteLine($"Writing {measurements}");
            string[] mode = smoke ? ["--smoke"] : [];
            Execute(At("main"), "dotnet", ["run", "--no-build", "--file", $"{Study}/Ownership.cs", "-c", "Release",
                "--", .. assemblies, measurements, .. mode], progress: true);
            RecordHost(host);
        }
        finally
        {
            try
            {
                temp.Delete(recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"Could not remove the temporary builds at {temp.FullName}: {error.Message}");
            }
        }

        ReplicationResults.Analyze(Path.Combine(study, "ownership.csv"), measurements, output, smoke);
    }

    private static void Archive(string root, string revision, string path, params string[] paths)
    {
        Execute(root, "git", ["-c", "core.autocrlf=false", "archive", "--format=zip", "--output", path, revision,
            .. paths]);
    }

    private static string Execute(string directory, string tool, params string[] arguments) =>
        Execute(directory, tool, arguments, progress: false);

    private static string Execute(string directory, string tool, string[] arguments, bool progress)
    {
        var info = new ProcessStartInfo(tool)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardOutput = !progress,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException($"Could not run {tool}.");
        var text = progress ? "" : process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{tool} exited with code {process.ExitCode}. {text}");
        }

        return text;
    }

    // Keep hostnames, paths and environment variables out of the shareable machine record.
    private static void RecordHost(TextWriter host)
    {
        host.WriteLine($"\n{DateTime.UtcNow:O}");
        try
        {
            Snapshot(host);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception)
        {
            // Missing host counters should not discard a completed run or its comparison.
            host.WriteLine("Host counters unavailable. Record load and swap activity manually.");
        }
    }

    private static void Snapshot(TextWriter host)
    {
        if (OperatingSystem.IsLinux())
        {
            var cpu = File.ReadAllLines("/proc/cpuinfo");
            host.WriteLine(cpu.FirstOrDefault(line => line.StartsWith("model name", StringComparison.Ordinal)));
            var cores = cpu.Where(line => line.StartsWith("physical id", StringComparison.Ordinal))
                .Zip(cpu.Where(line => line.StartsWith("core id", StringComparison.Ordinal))).Distinct().Count();
            if (cores > 0)
            {
                host.WriteLine($"Physical cores {cores}");
            }

            host.WriteLine($"Logical cores {cpu.Count(line => line.StartsWith("processor", StringComparison.Ordinal))}");
            host.WriteLine(File.ReadLines("/proc/meminfo").FirstOrDefault());
            host.WriteLine($"Load averages {string.Join(' ', File.ReadAllText("/proc/loadavg").Split(' ').Take(3))}");
            foreach (var line in File.ReadLines("/proc/vmstat").Where(line => line.StartsWith("pswp", StringComparison.Ordinal)))
            {
                host.WriteLine(line);
            }
        }
        else if (OperatingSystem.IsMacOS())
        {
            host.WriteLine(Execute("/", "/usr/sbin/sysctl", "machdep.cpu.brand_string", "hw.physicalcpu", "hw.logicalcpu",
                "hw.memsize", "vm.loadavg", "vm.swapusage"));
            foreach (var line in Execute("/", "/usr/bin/vm_stat").Split('\n').Where(line => line.StartsWith("Swap", StringComparison.Ordinal)))
            {
                host.WriteLine(line);
            }
        }
        else if (OperatingSystem.IsWindows())
        {
            host.WriteLine(Microsoft.Win32.Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null));
            host.WriteLine("Record physical cores, installed RAM, CPU load and paging from Task Manager.");
        }
    }
}
