// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.Diagnostics;
using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>Reads counts on its own thread and shows them on a command's standard error.</summary>
/// <remarks>
/// Stop it with <see cref="Dispose"/> or <see cref="DisposeAsync"/>. Both do the same, so use <see langword="using"/> or
/// <see langword="await"/> <see langword="using"/>. A second call to either does nothing.
/// </remarks>
public sealed class ProgressDisplay : IAsyncDisposable, IDisposable
{
    private readonly RunConfiguration _run;
    private readonly Func<IReadOnlyList<ProgressStep>> _read;
    private readonly ProgressLines _lines;
    private readonly bool _enabled;
    private readonly object _gate = new();
    private readonly Stopwatch _elapsed = Stopwatch.StartNew();
    private volatile bool _stopped = true;

    private ProgressDisplay(RunConfiguration run, Func<IReadOnlyList<ProgressStep>> read, ProgressTerminal? terminal, bool writeToLog)
    {
        _run = run;
        _read = read;
        _lines = new ProgressLines(run.RawError, terminal, () => run.HasEnded);
        _enabled = terminal is not null || writeToLog;
    }

    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // No function converts to a counter, so the second argument always decides.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters
    /// <summary>Starts a display for the current command.</summary>
    /// <param name="parsed">The command line that the action got from <see cref="CommandLineRunner"/>.</param>
    /// <param name="read">
    /// Reads the latest counts. Return a snapshot that the calculation will not change. The display calls this function
    /// on a background thread, never twice at once. A call can finish after disposal. If it throws, the display clears
    /// and stops reading. The exception does not reach the command.
    /// </param>
    /// <param name="writeToLog">Whether to write occasional plain lines when standard error is not a terminal.</param>
    /// <returns>The display. Dispose it before writing the result yourself. <see cref="ResultWriter{T}"/> clears it automatically.</returns>
    /// <exception cref="InvalidOperationException">There is no run or it already has a display.</exception>
    public static ProgressDisplay Start(ParseResult parsed, Func<IReadOnlyList<ProgressStep>> read, bool writeToLog = true)
    {
        ArgumentNullException.ThrowIfNull(parsed);
        ArgumentNullException.ThrowIfNull(read);
        return Start(parsed, read, ProgressTerminal.For(Run(parsed).RawError), writeToLog);
    }

    /// <summary>Starts a display of one count for the current command.</summary>
    /// <param name="parsed">The command line that the action got from <see cref="CommandLineRunner"/>.</param>
    /// <param name="counter">
    /// The count. Pass it to the calculation too. A change after the display stops counts, but nothing shows it.
    /// </param>
    /// <param name="writeToLog">Whether to write occasional plain lines when standard error is not a terminal.</param>
    /// <returns>The display. Dispose it before writing the result yourself. <see cref="ResultWriter{T}"/> clears it automatically.</returns>
    /// <exception cref="InvalidOperationException">There is no run or it already has a display.</exception>
    public static ProgressDisplay Start(ParseResult parsed, ProgressCounter counter, bool writeToLog = true)
    {
        ArgumentNullException.ThrowIfNull(counter);
        return Start(parsed, () => [counter.Read()], writeToLog);
    }
#pragma warning restore RS0026

    internal static ProgressDisplay Start(ParseResult parsed, Func<IReadOnlyList<ProgressStep>> read, ProgressTerminal? terminal, bool writeToLog)
    {
        var run = Run(parsed);
        var display = new ProgressDisplay(run, read, terminal, writeToLog);
        run.StartProgress(display);
        return display;
    }

    private static RunConfiguration Run(ParseResult parsed) => parsed.InvocationConfiguration as RunConfiguration
        ?? throw new InvalidOperationException("Start a progress display in an action of a CommandLineRunner.");

    internal void Begin()
    {
        _stopped = false;
        if (_enabled)
        {
            new Thread(Show) { IsBackground = true, Name = "Command progress" }.Start();
        }
    }

    /// <summary>Clears the display, writes a line to standard error and draws the counts again.</summary>
    /// <param name="message">The line. Control characters, including line breaks, are escaped.</param>
    /// <remarks>
    /// After the display stops, including on cancellation, this does nothing. A command can also write to
    /// <see cref="InvocationConfiguration.Error"/>, which escapes nothing and works after the display stops.
    /// </remarks>
    public void WriteLine(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (_gate)
        {
            if (!_stopped)
            {
                _lines.WriteLine(message, _elapsed.Elapsed);
            }
        }
    }

    /// <summary>Writes what the command sends to its standard error. Unlike a line above, it is written after the display stops too.</summary>
    internal void Write(string? text, bool endsLine)
    {
        lock (_gate)
        {
            _lines.Write(text, endsLine, _elapsed.Elapsed);
        }
    }

    /// <summary>Stops the display and clears its lines on a terminal. Does not wait for a read in progress.</summary>
    /// <remarks>
    /// This waits for a write in progress, so that what the command writes next comes after it. If whoever reads standard
    /// error has paused, that can take long. After a cancellation the run still ends once
    /// <see cref="CommandLineRunner.CancellationTimeout"/> has passed.
    /// </remarks>
    public void Dispose() => _run.StopProgress(this);

    /// <summary>Does the same as <see cref="Dispose"/>, before it returns.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    internal void Stop()
    {
        // Say so before waiting for a write in progress. Nothing new is then drawn after it.
        _stopped = true;
        lock (_gate)
        {
            Monitor.Pulse(_gate);
            _lines.Clear();
        }
    }

    private void Show()
    {
        try
        {
            var delay = TimeSpan.FromMilliseconds(250);
            while (Wait(delay))
            {
                // No lock while calling the tool, including while reading the list it supplied.
                var steps = _read().ToArray();
                lock (_gate)
                {
                    if (_stopped)
                    {
                        return;
                    }

                    _lines.Show(steps, _elapsed.Elapsed);
                }

                delay = _lines.IsTerminal ? TimeSpan.FromMilliseconds(100) : TimeSpan.FromSeconds(30);
            }
        }
#pragma warning disable CA1031 // Reading counts and drawing them are optional. Neither can fail the command.
        catch (Exception)
#pragma warning restore CA1031
        {
            lock (_gate)
            {
                _lines.Clear();
            }
        }
    }

    private bool Wait(TimeSpan delay)
    {
        lock (_gate)
        {
            return !_stopped && !Monitor.Wait(_gate, delay);
        }
    }
}
