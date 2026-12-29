// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>Draws from the top line down, leaving the cursor on the last line until the next drawing.</summary>
internal sealed class ProgressLines(TextWriter error, ProgressTerminal? terminal)
{
    private ProgressStep[] _steps = [];
    private int _rows;
    private int _columns;

    public bool IsTerminal => terminal is not null;

    public void Show(ProgressStep[] steps, TimeSpan elapsed)
    {
        Clear();
        if (terminal is null)
        {
            foreach (var step in steps)
            {
                error.WriteLine(Line(step, elapsed, width: null));
            }

            return;
        }

        _steps = steps;
        Draw(elapsed);
    }

    public void WriteLine(string message, TimeSpan elapsed)
    {
        var previous = _steps;
        Clear();
        error.WriteLine(Escape(message));
        _steps = previous;
        Draw(elapsed);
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
            return;
        }

        var rows = Math.Min(_steps.Length, height);
        var lines = new StringBuilder();
        for (var i = 0; i < rows; i++)
        {
            if (i > 0)
            {
                _ = lines.Append("\r\n");
            }

            _ = lines.Append(Line(_steps[i], elapsed, width));
        }

        _rows = rows;
        var text = lines.ToString();
        _columns = terminal.UsesEscapes ? 0 : DisplayText.Width(text);
        error.Write(text);
    }

    public void Clear()
    {
        _steps = [];
        if (_rows == 0 || terminal is null)
        {
            return;
        }

        var rows = _rows;
        _rows = 0;
        try
        {
            var (width, height) = terminal.Size;
            if (!terminal.UsesEscapes)
            {
                error.Write($"\r{new string(' ', Math.Min(width, _columns))}\r");
                return;
            }

            var clear = new StringBuilder("\r\u001B[2K");
            for (var row = 1; row < Math.Min(rows, height); row++)
            {
                _ = clear.Append("\u001B[1A\u001B[2K");
            }

            error.Write(clear.ToString());
        }
#pragma warning disable CA1031 // A failed display must not hide the result, even if the writer itself failed.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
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
