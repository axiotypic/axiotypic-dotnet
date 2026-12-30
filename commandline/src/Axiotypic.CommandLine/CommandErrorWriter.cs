// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.CommandLine;

/// <summary>
/// The standard error that a command gets. While the command shows progress, the counts move out of the way of what it
/// writes.
/// </summary>
/// <remarks>
/// <see cref="TextWriter.Synchronized(TextWriter)"/> has to go around this. It makes each call one step, and turns each
/// asynchronous call into one of the calls below.
/// </remarks>
internal sealed class CommandErrorWriter : TextWriter
{
    private readonly RunConfiguration _run;
    private readonly TextWriter _error;

    public CommandErrorWriter(RunConfiguration run, TextWriter error)
        : base(error.FormatProvider)
    {
        _run = run;
        _error = error;
        CoreNewLine = error.NewLine.ToCharArray();
    }

    public override Encoding Encoding => _error.Encoding;

    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string NewLine
    {
        get => _error.NewLine;
        set
        {
            _error.NewLine = value;
            // The base class ends a line with this when it writes a number, for example.
            CoreNewLine = _error.NewLine.ToCharArray();
        }
    }

    public override void Write(char value) => Write(value.ToString());

    public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));

    public override void Write(ReadOnlySpan<char> buffer) => Write(buffer.ToString());

    public override void Write(string? value) => _run.WriteError(value, endsLine: false);

    public override void WriteLine() => WriteLine("");

    public override void WriteLine(string? value) => _run.WriteError(value, endsLine: true);

    public override void WriteLine(ReadOnlySpan<char> buffer) => WriteLine(buffer.ToString());

    public override void Flush() => _error.Flush();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _error.Dispose();
        }

        base.Dispose(disposing);
    }
}
