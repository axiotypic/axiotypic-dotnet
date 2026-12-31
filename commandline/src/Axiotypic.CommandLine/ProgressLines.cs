// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>
/// Draws from the top line down. With escapes the cursor then goes back to the start of the first line, and clearing
/// erases from there down. If the window becomes narrower, some terminals wrap the lines and others cut them off, so the
/// number of lines to clear is not known. The cursor stays with the text in both.
/// </summary>
/// <param name="error">The writer to draw on.</param>
/// <param name="terminal">The terminal that it shows on, if there is one.</param>
/// <param name="hasEnded">Whether the run is over. The writer then belongs to the caller again, so nothing more is drawn.</param>
internal sealed class ProgressLines(TextWriter error, ProgressTerminal? terminal, Func<bool>? hasEnded = null)
{
    private ProgressStep[] _steps = [];
    private int _rows;
    private int _columns;

    // Whether the command has written a line without its end. A drawing would go over it.
    private bool _isLineOpen;

    public bool IsTerminal => terminal is not null;

    private bool HasEnded => hasEnded?.Invoke() == true;

    public void Show(ProgressStep[] steps, TimeSpan elapsed)
    {
        if (_isLineOpen)
        {
            _steps = steps;
            return;
        }

        if (terminal is null)
        {
            foreach (var step in steps)
            {
                // Making a line reads the writer's encoding, so look before that too.
                if (HasEnded)
                {
                    return;
                }

                Put(Line(step, elapsed, width: null), endsLine: true);
            }

            return;
        }

        _steps = steps;
        Draw(elapsed);
    }

    /// <summary>Writes a message of the display. Unlike what the command writes itself, it is left out once the run has ended.</summary>
    public void WriteLine(string message, TimeSpan elapsed)
    {
        var text = Escape(message);
        Write(() => Put(text, endsLine: true), text, endsLine: true, elapsed);
    }

    /// <summary>Clears the display, writes text of the command as it is, and draws the display again once the line has ended.</summary>
    public void Write(string? text, bool endsLine, TimeSpan elapsed) => Write(() =>
    {
        if (endsLine)
        {
            error.WriteLine(text);
        }
        else
        {
            error.Write(text);
        }
    }, text, endsLine, elapsed);

    private void Write(Action write, string? text, bool endsLine, TimeSpan elapsed)
    {
        var previous = _steps;
        Clear();
        write();
        if (endsLine)
        {
            _isLineOpen = false;
        }
        else if (!string.IsNullOrEmpty(text))
        {
            _isLineOpen = text[^1] is not '\n';
        }

        _steps = previous;
        if (!_isLineOpen && _steps.Length > 0)
        {
            Draw(elapsed);
        }
    }

    private void Draw(TimeSpan elapsed)
    {
        if (terminal is null)
        {
            return;
        }

        var (width, height) = terminal.Size;
        if (width == 0 || height == 0)
        {
            Put(Erase());
            return;
        }

        var rows = Math.Min(_steps.Length, height);
        var lines = new StringBuilder();
        for (var i = 0; i < rows; i++)
        {
            if (HasEnded)
            {
                return;
            }

            if (i > 0)
            {
                _ = lines.Append("\r\n");
            }

            _ = lines.Append(Line(_steps[i], elapsed, width));
        }

        // Erase and draw in one write. A console can show the empty rows between two writes, so the display would flicker.
        var erase = Erase();
        _rows = rows;
        _columns = DisplayText.Width(lines.ToString());
        if (terminal.UsesEscapes)
        {
            _ = lines.Append('\r');
            if (rows > 1)
            {
                _ = lines.Append(CultureInfo.InvariantCulture, $"\u001B[{rows - 1}A");
            }
        }

        Put(erase + lines);
    }

    public void Clear()
    {
        _steps = [];
        if (_rows == 0)
        {
            return;
        }

        try
        {
            Put(Erase());
        }
#pragma warning disable CA1031 // A failed display must not hide the result, even if the writer itself failed.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    /// <summary>Writes a part of the display, unless the run ended while this waited for the writer.</summary>
    private void Put(string text, bool endsLine = false)
    {
#pragma warning disable CA2002 // A synchronized writer locks itself for each call. Only that lock keeps the check and the write together.
        lock (error)
#pragma warning restore CA2002
        {
            if (HasEnded)
            {
                return;
            }

            if (endsLine)
            {
                error.WriteLine(text);
            }
            else
            {
                error.Write(text);
            }
        }
    }

    private string Erase()
    {
        if (_rows == 0 || terminal is null)
        {
            return "";
        }

        _rows = 0;

        // Erase from the second column down, then the first line. tmux copies the screen to its history when a program
        // erases from the top left corner down, so each drawing there would leave a copy. A console without escapes can
        // keep the whole line when its window becomes narrower, so erase all the columns that the line used.
        return terminal.UsesEscapes ? "\r\u001B[1C\u001B[J\r\u001B[2K" : $"\r{new string(' ', _columns)}\r";
    }

    internal string Line(ProgressStep step, TimeSpan elapsed, int? width)
    {
        var name = Escape(step.Name ?? "");
        var count = step.Completed.ToString("N0", CultureInfo.InvariantCulture);
        var counts = step.Total is { } total ? FormattableString.Invariant($"{count} of {total:N0}") : count;
        var values = FormattableString.Invariant($"{counts}  {(long)elapsed.TotalMinutes}:{elapsed.Seconds:00}");
        if (width is not { } columns)
        {
            return $"{name}  {values}";
        }

        // Give up the bar first, then the name, the total and finally the elapsed time.
        if (values.Length > columns)
        {
            values = FormattableString.Invariant($"{count}  {(long)elapsed.TotalMinutes}:{elapsed.Seconds:00}");
            if (values.Length > columns)
            {
                return count.Length <= columns ? count : new string('.', Math.Min(3, columns));
            }
        }

        var available = columns - values.Length - 2;
        if (available < 1)
        {
            return values;
        }

        name = Fit(name, available);
        var length = Math.Min(30, available - DisplayText.Width(name) - 10);
        if (step.Total is > 0 and var size && length >= 5)
        {
            var ratio = Math.Clamp((decimal)step.Completed / size, 0, 1);
            var filled = (int)(length * ratio);
            var bar = new string('#', filled) + new string('-', length - filled);
            return FormattableString.Invariant($"{name}  [{bar}]  {(int)(100 * ratio),3}%  {values}");
        }

        return name.Length == 0 ? values : $"{name}  {values}";
    }

    private string Escape(string text) => DisplayText.In(error.Encoding, DisplayText.Escape(text));

    private static string Fit(string name, int columns)
    {
        var length = 0;
        while (length < name.Length)
        {
            var element = StringInfo.GetNextTextElement(name, length);
            columns -= DisplayText.Width(element);
            if (columns < 0)
            {
                break;
            }

            length += element.Length;
        }

        return name[..length];
    }
}
