#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.DataFrames.Arrow/Axiotypic.DataFrames.Arrow.csproj
#:include MessagePack.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Compares the size of a data frame, and the time to write and read it, in JSON, MessagePack and Arrow.

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Arrow;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

const int Warmups = 5;
const int Rounds = 15;
const int TimedRows = 100_000;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length > 1)
{
    throw new ArgumentException("Supply no argument, or a directory for the MessagePack files.");
}

var formats = new (string Name, Func<ReadOnlyDataFrame, byte[]> Write, Func<byte[], ReadOnlyDataFrame> Read)[]
{
    ("json", ToJson, FromJson),
    ("msgpack", static frame => MessagePack.Write(frame, packed: false), MessagePack.Read),
    ("msgpack-packed", static frame => MessagePack.Write(frame, packed: true), MessagePack.Read),
    ("arrow", ToArrow, FromArrow),
};
var codecs = new (string Name, Func<Stream, CompressionMode, Stream>? Open)[]
{
    ("none", null),
    ("gzip", static (stream, mode) => mode == CompressionMode.Compress
        ? new GZipStream(stream, CompressionLevel.Optimal, leaveOpen: true) : new GZipStream(stream, mode)),
    ("brotli", static (stream, mode) => mode == CompressionMode.Compress
        ? new BrotliStream(stream, CompressionLevel.Optimal, leaveOpen: true) : new BrotliStream(stream, mode)),
    ("zstd", static (stream, mode) => mode == CompressionMode.Compress
        ? new ZstandardStream(stream, CompressionLevel.Optimal, leaveOpen: true) : new ZstandardStream(stream, mode)),
};

Console.Out.WriteLine("frame,rows,format,compression,bytes,write_ms,read_ms");
foreach (var (name, create) in new (string, Func<int, ReadOnlyDataFrame>)[] { ("visits", Visits), ("draws", Draws) })
{
    foreach (int rows in (int[])[20, 1_000, TimedRows])
    {
        var frame = create(rows);
        string expected = JsonSerializer.Serialize(frame, DataFrameJsonSharedOptions.Default);
        var cases = (from format in formats from codec in codecs select (Format: format, Codec: codec)).ToArray();
        var bytes = new byte[cases.Length][];
        var writes = new List<double>[cases.Length];
        var reads = new List<double>[cases.Length];
        for (int i = 0; i < cases.Length; i++)
        {
            (writes[i], reads[i]) = ([], []);
            bytes[i] = Pack(cases[i].Format.Write(frame), cases[i].Codec.Open);
            var copy = cases[i].Format.Read(Unpack(bytes[i], cases[i].Codec.Open));
            if (JsonSerializer.Serialize(copy, DataFrameJsonSharedOptions.Default) != expected)
            {
                throw new InvalidDataException($"{cases[i].Format.Name} changed {name}.");
            }

            if (args is [var directory] && cases[i].Codec.Open is null)
            {
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory, $"{name}-{rows}.{cases[i].Format.Name}"), bytes[i]);
            }
        }

        // Every round times each case once, so that a change in the load of the machine affects all of them.
        for (int round = -Warmups; rows == TimedRows && round < Rounds; round++)
        {
            for (int i = 0; i < cases.Length; i++)
            {
                var (format, codec) = cases[i];
                long start = Stopwatch.GetTimestamp();
                _ = Pack(format.Write(frame), codec.Open);
                double write = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                start = Stopwatch.GetTimestamp();
                _ = format.Read(Unpack(bytes[i], codec.Open));
                double read = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (round >= 0)
                {
                    writes[i].Add(write);
                    reads[i].Add(read);
                }
            }
        }

        for (int i = 0; i < cases.Length; i++)
        {
            Console.Out.WriteLine(
                $"{name},{rows},{cases[i].Format.Name},{cases[i].Codec.Name},{bytes[i].Length},{Median(writes[i])},{Median(reads[i])}");
        }
    }
}

// One row for each visit of a participant: small whole numbers, a date, a site, a score with gaps and a flag.
static ReadOnlyDataFrame Visits(int rows)
{
    var random = new Pcg64Dxsm(1705);
    string[] sites = ["Bristol", "Cardiff", "Edinburgh", "London", "Newcastle"];
    var start = new DateOnly(2024, 1, 1);
    var ids = new long[rows];
    var dates = new DateOnly[rows];
    var site = new string[rows];
    var ages = new int[rows];
    var scores = new NaFloat<double>[rows];
    var completed = new bool[rows];
    for (int i = 0; i < rows; i++)
    {
        ids[i] = 100_000 + (i / 4);
        dates[i] = start.AddDays(random.NextInt32(730));
        site[i] = sites[random.NextInt32(sites.Length)];
        ages[i] = 24 + random.NextInt32(60);
        scores[i] = random.NextInt32(20) == 0 ? NaFloat<double>.Na : random.NextInt32(1_000) / 10.0;
        completed[i] = random.NextInt32(10) != 0;
    }

    return
    [
        new ReadOnlySeries<long>(ids, "participant"),
        new ReadOnlySeries<DateOnly>(dates, "date"),
        new ReadOnlySeries<string>(site, "site", ReadOnlyCategorySet.Create<string>(sites)),
        new ReadOnlySeries<int>(ages, "age_months"),
        new ReadOnlySeries<NaFloat<double>>(scores, "score"),
        new ReadOnlySeries<bool>(completed, "completed"),
    ];
}

// Four columns of numbers that use all their digits, as the draws of a model do.
static ReadOnlyDataFrame Draws(int rows)
{
    var random = new Pcg64Dxsm(1705);
    return ReadOnlyDataFrame.Create([.. Enumerable.Range(0, 4).Select(column =>
    {
        var values = new double[rows];
        for (int i = 0; i < rows; i++)
        {
            // The Box-Muller transform gives a normal variate.
            values[i] = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        }

        return (ReadOnlySeries)new ReadOnlySeries<double>(values, $"beta{column}");
    })]);
}

static byte[] ToJson(ReadOnlyDataFrame frame) =>
    JsonSerializer.SerializeToUtf8Bytes(frame, DataFrameJsonSharedOptions.Default);

static ReadOnlyDataFrame FromJson(byte[] bytes) =>
    JsonSerializer.Deserialize<ReadOnlyDataFrame>(bytes, DataFrameJsonSharedOptions.Default)!;

static byte[] ToArrow(ReadOnlyDataFrame frame)
{
    using var stream = new MemoryStream();
    ArrowFrame.WriteStream(frame, stream);
    return stream.ToArray();
}

static ReadOnlyDataFrame FromArrow(byte[] bytes)
{
    using var stream = new MemoryStream(bytes);
    return ArrowFrame.ReadStream(stream);
}

static byte[] Pack(byte[] bytes, Func<Stream, CompressionMode, Stream>? open)
{
    if (open is null)
    {
        return bytes;
    }

    using var output = new MemoryStream();
    using (var stream = open(output, CompressionMode.Compress))
    {
        stream.Write(bytes);
    }

    return output.ToArray();
}

static byte[] Unpack(byte[] bytes, Func<Stream, CompressionMode, Stream>? open)
{
    if (open is null)
    {
        return bytes;
    }

    using var stream = open(new MemoryStream(bytes), CompressionMode.Decompress);
    using var output = new MemoryStream();
    stream.CopyTo(output);
    return output.ToArray();
}

static string Median(List<double> values)
{
    values.Sort();
    return values.Count == 0 ? "" : values[values.Count / 2].ToString("F1", CultureInfo.InvariantCulture);
}
