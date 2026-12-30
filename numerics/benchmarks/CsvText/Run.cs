#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.DataFrames.Csv/Axiotypic.DataFrames.Csv.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Unicode;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Csv;
using Axiotypic.Numerics.RandomNumbers;

const int Rows = 1_000_000;
const int RecordSize = 8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length != 1)
{
    throw new ArgumentException("Supply the path to the original Release build of Axiotypic.DataFrames.Csv.dll.");
}

// Load just the old reader separately. Both versions use the same frame types, schema, input and runtime.
var original = new AssemblyLoadContext("original").LoadFromAssemblyPath(Path.GetFullPath(args[0]));
var before = Reader(original.GetType(typeof(CsvFrames).FullName!, throwOnError: true)!);
var after = Reader(typeof(CsvFrames));
var schema = FrameSchema.Create(Col.Named<string>("site"));
Console.Out.WriteLine("case,round,version,ms,allocated,kept,pause_ms");
var cases = new[] { ("repeated", Rows), ("distinct", 0), ("mixed", Rows / 2), ("random", Rows / 2) };
foreach (var (name, repeated) in cases)
{
    var random = name == "random" ? new Pcg64Dxsm(1246) : null;
    var bytes = new byte["site\n"u8.Length + Rows * RecordSize];
    "site\n"u8.CopyTo(bytes);
    for (int row = 0; row < Rows; row++)
    {
        int number = row < repeated ? (random?.NextInt32(1_000) ?? row % 1_000) : row;
        if (!Utf8.TryWrite(Record(bytes, row), CultureInfo.InvariantCulture, $"S{number:D6}\n", out int written)
            || written != RecordSize)
        {
            throw new InvalidOperationException("Unexpected record width.");
        }
    }

    using var input = new MemoryStream(bytes);
    // Alternate which reader goes first so a change in machine load affects both versions.
    for (int round = -4; round < 40; round++)
    {
        for (int position = 0; position < 2; position++)
        {
            bool useOriginal = (round & 1) == position;
            var (ms, allocated, kept, pause) = Measure(useOriginal ? before : after, input, schema, bytes);
            if (round >= 0)
            {
                Console.Out.WriteLine($"{name},{round},{(useOriginal ? "before" : "after")},{ms:F3},{allocated},{kept},{pause:F3}");
            }
        }
    }
}

static Span<byte> Record(byte[] bytes, int row) => bytes.AsSpan("site\n"u8.Length + row * RecordSize, RecordSize);

// The two assemblies define separate CsvOptions types. Both accept null for the default settings.
static MethodInvoker Reader(Type csv) => MethodInvoker.Create(csv.GetMethod(nameof(CsvFrames.ReadFrame))!);

// The previous frame must be out of scope when we measure the next read.
[MethodImpl(MethodImplOptions.NoInlining)]
static (double Milliseconds, long Allocated, long Kept, double Pause) Measure(MethodInvoker read, MemoryStream input,
    FrameSchema schema, byte[] bytes)
{
    input.Position = 0;
    long live = GC.GetTotalMemory(forceFullCollection: true);
    var paused = GC.GetTotalPauseDuration();
    long before = GC.GetAllocatedBytesForCurrentThread();
    long start = Stopwatch.GetTimestamp();
    var frame = (ReadOnlyDataFrame)read.Invoke(null, input, schema, null)!;
    var elapsed = Stopwatch.GetElapsedTime(start);
    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    var pause = GC.GetTotalPauseDuration() - paused;
    long kept = GC.GetTotalMemory(forceFullCollection: true) - live;

    var values = frame.Column<string>("site").AsReadOnlySpan();
    if (values.Length != Rows)
    {
        throw new InvalidOperationException("Wrong row count.");
    }

    for (int row = 0; row < Rows; row++)
    {
        if (!Ascii.Equals(Record(bytes, row)[..^1], values[row]))
        {
            throw new InvalidOperationException($"Wrong value at row {row}.");
        }
    }

    GC.KeepAlive(frame);
    return (elapsed.TotalMilliseconds, allocated, kept, pause.TotalMilliseconds);
}
