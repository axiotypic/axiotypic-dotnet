// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Axiotypic.Processes;

// Each argument is a step, and the steps run in order.
using var output = Console.OpenStandardOutput();
using var error = Console.OpenStandardError();
// What the program keeps until it ends.
List<object> held = [];
for (var i = 0; i < args.Length; i++)
{
    var separator = args[i].IndexOf(':', StringComparison.Ordinal);
    var (step, value) = separator < 0 ? (args[i], "") : (args[i][..separator], args[i][(separator + 1)..]);
    string[] rest = args[(i + 1)..];
    switch (step)
    {
        case "out":
            WriteLine(output, value);
            break;
        case "error":
            WriteLine(error, value);
            break;
        case "bytes":
            output.Write(Convert.FromHexString(value));
            break;
        case "error-bytes":
            error.Write(Convert.FromHexString(value));
            break;
        case "id":
            WriteLine(output, $"id {Environment.ProcessId}");
            break;
        // For a run whose output is not read. The name of the file is the number.
        case "id-in":
            await File.Create(Path.Combine(value, $"{Environment.ProcessId}")).DisposeAsync().ConfigureAwait(false);
            break;
        // The same, but the file stays open until the program has ended.
        case "hold-in":
            held.Add(File.Create(Path.Combine(value, $"{Environment.ProcessId}")));
            break;
        // Lets no other program open this one.
        case "deny" when OperatingSystem.IsWindows():
            using (var self = Process.GetCurrentProcess())
            {
                new ProcessPermissions(self.SafeHandle).RemoveAll(self.SafeHandle);
            }

            break;
        // Takes this many megabytes, which Windows needs time to take back once the program is killed.
        case "fill":
            var memory = new byte[int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) * 1024 * 1024];
            Array.Fill(memory, (byte)1);
            held.Add(memory);
            break;
        // Temporary. Starts programs without end, and each writes a file.
        case "storm-in":
            for (var thread = 0; thread < 4; thread++)
            {
                var first = thread * 1_000_000;
                new Thread(() => Storm(value, first)) { IsBackground = true }.Start();
            }

            break;
        // The arguments as they arrived, whatever they hold.
        case "arguments":
            foreach (var argument in rest)
            {
                WriteLine(output, Convert.ToHexString(Encoding.UTF8.GetBytes(argument)));
            }

            return 0;
        case "directory":
            WriteLine(output, Environment.CurrentDirectory);
            break;
        case "variable":
            WriteLine(output, Environment.GetEnvironmentVariable(value) ?? "(none)");
            break;
        case "input":
            using (var input = Console.OpenStandardInput())
            {
                await input.CopyToAsync(output).ConfigureAwait(false);
            }

            break;
        // Not for ever, so that a test that fails leaves nothing behind for long.
        case "wait":
            await Task.Delay(TimeSpan.FromMinutes(1)).ConfigureAwait(false);
            break;
        case "sleep":
            await Task.Delay(int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false);
            break;
        // Starts this program again with the steps that are left, and writes to the same output.
        case "start-and-wait":
            Process.Start(Environment.ProcessPath!, rest).Dispose();
            await Task.Delay(TimeSpan.FromMinutes(1)).ConfigureAwait(false);
            return 0;
        case "start-and-exit":
            Process.Start(Environment.ProcessPath!, rest).Dispose();
            return int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        // The same, but only the input is shared. Without the empty list, Windows would also pass on this program's output.
        case "start-apart-and-exit":
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, rest)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                InheritedHandles = [],
            })!.Dispose();
            return int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        case "find":
            WriteLine(output, new ProcessRunner().Find(value) ?? "(none)");
            break;
        // How many more files this program has open after some runs than after the first. Only Linux shows them.
        case "leak":
            var runner = new ProcessRunner();
            var command = new ProcessCommand("true");
            var before = 0;
            for (var run = 0; run <= int.Parse(value, System.Globalization.CultureInfo.InvariantCulture); run++)
            {
                await runner.RunAsync(command).ConfigureAwait(false);
                await runner.RunForBytesAsync(command).ConfigureAwait(false);
                before = run is 0 ? Directory.GetFileSystemEntries("/proc/self/fd").Length : before;
            }

            WriteLine(output, $"{Directory.GetFileSystemEntries("/proc/self/fd").Length - before}");
            break;
        case "run-in-terminal":
            return (await new ProcessRunner().RunInTerminalAsync(new ProcessCommand(Environment.ProcessPath!, rest)).ConfigureAwait(false)).ExitCode;
        case "exit":
            return int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        default:
            WriteLine(error, $"There is no step '{step}'.");
            return 99;
    }
}

GC.KeepAlive(held);
return 0;

// Console would write in the console's code page on Windows.
static void WriteLine(Stream stream, string text) => stream.Write(Encoding.UTF8.GetBytes(text + Environment.NewLine));

static void Storm(string directory, int number)
{
    while (true)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/c dir \"{Environment.SystemDirectory}\\drivers\" > \"{Path.Combine(directory, $"{number++}")}\"") { UseShellExecute = false })!.Dispose();
            Thread.Sleep(20);
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }
    }
}

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
file sealed class ProcessPermissions(SafeHandle process) : NativeObjectSecurity(isContainer: false, ResourceType.KernelObject, process, AccessControlSections.Access)
{
    public override Type AccessRightType => typeof(int);

    public override Type AccessRuleType => typeof(AccessRule);

    public override Type AuditRuleType => typeof(AuditRule);

    public void RemoveAll(SafeHandle process)
    {
        // A list that has nothing in it, which allows nobody anything.
        SetSecurityDescriptorSddlForm("D:P", AccessControlSections.Access);
        Persist(process, AccessControlSections.Access);
    }

    public override AccessRule AccessRuleFactory(IdentityReference identityReference, int accessMask, bool isInherited, InheritanceFlags inheritanceFlags, PropagationFlags propagationFlags, AccessControlType type) =>
        throw new NotSupportedException();

    public override AuditRule AuditRuleFactory(IdentityReference identityReference, int accessMask, bool isInherited, InheritanceFlags inheritanceFlags, PropagationFlags propagationFlags, AuditFlags flags) =>
        throw new NotSupportedException();
}
