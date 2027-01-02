// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;

namespace Axiotypic.Benchmarking;

/// <summary>
/// A process ended before it answered. This says nothing about the libraries, so it is not an
/// <see cref="InvalidDataException"/>, which means that two answers do not compare.
/// </summary>
internal sealed class WorkerEndedException(string message) : Exception(message);

/// <summary>
/// A process that answers commands, one line of JSON for each. A version of the library, or another library, stays in
/// its own process so that each keeps its own compiled code and memory.
/// </summary>
internal sealed class WorkerProcess : IDisposable
{
    private readonly Process _process;

    internal WorkerProcess(string name, ProcessStartInfo info)
    {
        Name = name;
        info.UseShellExecute = false;
        info.RedirectStandardInput = true;
        info.RedirectStandardOutput = true;
        _process = Process.Start(info)!;
    }

    internal string Name { get; }

    /// <summary>Sends a command and returns the answer.</summary>
    /// <exception cref="WorkerEndedException">The process ended.</exception>
    internal JsonElement Send(object command)
    {
        try
        {
            _process.StandardInput.WriteLine(JsonSerializer.Serialize(command));
            _process.StandardInput.Flush();
        }
        catch (IOException)
        {
            // The process ended before it read the command. Read says so.
        }

        return Read();
    }

    /// <summary>Returns the next line of the process, for an answer that no command asked for.</summary>
    /// <exception cref="WorkerEndedException">The process ended.</exception>
    internal JsonElement Read() => JsonElement.Parse(_process.StandardOutput.ReadLine()
        ?? throw new WorkerEndedException($"the {Name} process ended, see its error output"));

    public void Dispose()
    {
        try
        {
            _process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The process ended before it read the last command.
        }

        _process.WaitForExit();
        _process.Dispose();
    }
}
