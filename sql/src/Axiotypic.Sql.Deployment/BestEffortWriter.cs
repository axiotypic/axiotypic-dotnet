// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// A log that cannot fail the work it describes. A full disk or a writer that its owner has closed would otherwise end
/// a publish part-way, or leave one that landed without its journal row. After the first failure it writes nothing.
/// </summary>
internal sealed class BestEffortWriter : TextWriter
{
    private readonly TextWriter _inner;
    private readonly bool _leaveOpen;

    private BestEffortWriter(TextWriter inner, bool leaveOpen)
        : base(inner.FormatProvider)
    {
        _inner = inner;
        _leaveOpen = leaveOpen;
    }

    public override Encoding Encoding => _inner.Encoding;

    /// <summary>What stopped the log, or <see langword="null"/> while it is complete.</summary>
    public Exception? Failure { get; private set; }

    /// <summary>A log over the caller's writer, which stays open.</summary>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "It holds nothing of its own.")]
    public static TextWriter Over(TextWriter? writer) => Synchronized(new BestEffortWriter(writer ?? Null, leaveOpen: true));

    /// <summary>A new file that each line reaches as it is written.</summary>
    /// <exception cref="IOException">The file cannot be created.</exception>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The writer it returns closes the file.")]
    public static BestEffortWriter ToFile(string path) => new(new StreamWriter(path, append: false) { AutoFlush = true }, leaveOpen: false);

    public override void Write(char value) => Try(() => _inner.Write(value));

    public override void Write(char[] buffer, int index, int count) => Try(() => _inner.Write(buffer, index, count));

    public override void Write(string? value) => Try(() => _inner.Write(value));

    public override void WriteLine() => Try(_inner.WriteLine);

    public override void WriteLine(string? value) => Try(() => _inner.WriteLine(value));

    public override void Flush() => Try(_inner.Flush);

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What a writer throws is its own business.")]
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_leaveOpen)
        {
            try
            {
                _inner.Dispose();
            }
            catch (Exception exception)
            {
                Failure ??= exception;
            }
        }

        base.Dispose(disposing);
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What a writer throws is its own business.")]
    private void Try(Action write)
    {
        if (Failure is { })
        {
            return;
        }

        try
        {
            write();
        }
        catch (Exception exception)
        {
            Failure = exception;
        }
    }
}
