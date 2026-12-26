// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Processes;

/// <summary>How a program ended, and the bytes that it wrote.</summary>
/// <remarks>The constructor keeps both buffers. Do not change or reuse them while the result is in use.</remarks>
public sealed class ProcessBytesResult : ProcessResult
{
    /// <summary>Initializes a result. A test that stands in for <see cref="IProcessRunner"/> can make one.</summary>
    /// <param name="program">The program, as <see cref="ProcessCommand.Program"/> named it.</param>
    /// <param name="exitCode">The program's exit code.</param>
    /// <param name="standardOutput">What the program wrote to standard output.</param>
    /// <param name="standardError">What the program wrote to standard error.</param>
    public ProcessBytesResult(string program, int exitCode, ReadOnlyMemory<byte> standardOutput, ReadOnlyMemory<byte> standardError)
        : base(program, exitCode)
    {
        StandardOutput = standardOutput;
        StandardError = standardError;
    }

    /// <summary>What the program wrote to standard output.</summary>
    public ReadOnlyMemory<byte> StandardOutput { get; }

    /// <summary>What the program wrote to standard error.</summary>
    public ReadOnlyMemory<byte> StandardError { get; }

    internal Encoding ErrorEncoding { get; init; } = Encoding.UTF8;

    internal override string ReadError()
    {
        // The encoding may throw for bytes that are not text, which would hide the failure that this describes.
        var encoding = (Encoding)ErrorEncoding.Clone();
        encoding.DecoderFallback = new DecoderReplacementFallback("\uFFFD");
        return encoding.GetString(StandardError.Span);
    }
}
