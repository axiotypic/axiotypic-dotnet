// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Apache.Arrow;
using Apache.Arrow.Ipc;

namespace Axiotypic.DataFrames.Arrow;

public static partial class ArrowFrame
{
    /// <summary>Writes one Arrow IPC file at the start of an empty seekable stream. Leaves it open.</summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The destination is not empty, writable and seekable.</exception>
    /// <exception cref="InvalidDataException">A field cannot be represented exactly.</exception>
    public static void WriteFile(ReadOnlyDataFrame frame, Stream destination) => Write(frame, destination, file: true);

    /// <summary>Writes an Arrow IPC stream, including its end marker. Leaves the destination open.</summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The destination cannot be written.</exception>
    /// <exception cref="InvalidDataException">A field cannot be represented exactly.</exception>
    public static void WriteStream(ReadOnlyDataFrame frame, Stream destination) => Write(frame, destination, file: false);

    private static void Write(ReadOnlyDataFrame frame, Stream destination, bool file)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite || (file && (!destination.CanSeek || destination.Position != 0 || destination.Length != 0)))
        {
            throw new ArgumentException(file ? "Use an empty, writable, seekable stream." : "Use a writable stream.", nameof(destination));
        }

        using var batch = ToRecordBatch(frame);
        using ArrowStreamWriter writer = file
            ? new ArrowFileWriter(destination, batch.Schema, leaveOpen: true)
            : new ArrowStreamWriter(destination, batch.Schema, leaveOpen: true);
        writer.WriteStart();
        writer.WriteRecordBatch(batch);
        writer.WriteEnd();
    }

    /// <summary>Reads one complete Arrow IPC file from the current position through EOF. Copies all batches and leaves the source open.</summary>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The source cannot be read.</exception>
    /// <exception cref="InvalidDataException">The file is malformed, exceeds a limit or contains unsupported data.</exception>
    public static ReadOnlyDataFrame ReadFile(Stream source) => Read(source, file: true);

    /// <summary>Reads one Arrow IPC stream through its end marker. Copies all batches and leaves the source open.</summary>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The source cannot be read.</exception>
    /// <exception cref="InvalidDataException">The stream is malformed, exceeds a limit or contains unsupported data.</exception>
    public static ReadOnlyDataFrame ReadStream(Stream source) => Read(source, file: false);

    private static ReadOnlyDataFrame Read(Stream source, bool file)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead)
        {
            throw new ArgumentException("Use a readable stream.", nameof(source));
        }

        using var buffer = new MemoryStream();
        var batches = new List<RecordBatch>();
        try
        {
            IpcInput.Copy(source, buffer, file);
            buffer.Position = 0;
            using ArrowStreamReader reader = file ? new ArrowFileReader(buffer, leaveOpen: true)
                : new ArrowStreamReader(buffer.GetBuffer().AsMemory(0, (int)buffer.Length));
            var schema = reader.Schema;
            while (reader.ReadNextRecordBatch() is { } batch)
            {
                batches.Add(batch);
            }

            return Copy(schema, batches);
        }
        catch (Exception ex) when (ex is EndOfStreamException or ArgumentException or IndexOutOfRangeException
            or InvalidOperationException or OverflowException or NotSupportedException or KeyNotFoundException
            or InvalidCastException or FormatException)
        {
            throw new InvalidDataException("Truncated, malformed or unsupported Arrow IPC data.", ex);
        }
        finally
        {
            foreach (var batch in batches)
            {
                batch.Dispose();
            }
        }
    }
}
