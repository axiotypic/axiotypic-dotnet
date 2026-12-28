// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#:package System.IO.Hashing
#:project ../numerics/src/Axiotypic.Numerics/Axiotypic.Numerics.csproj

// Run with dotnet run --file docs/plotting-bitmap-reference.cs
// Pass an empty directory after -- to save the four sample PNGs.
using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.IO.Hashing;
using System.Text;
using Axiotypic.Numerics.RandomNumbers;

const int Width = 1200;
const int Height = 800;
const int Stride = Width * 4;
byte[] pixels = new byte[Height * Stride];
pixels.AsSpan().Fill(255);

var path = new StringBuilder("""<svg xmlns="http://www.w3.org/2000/svg" width="1200" height="800">""");
path.Append("""<rect width="1200" height="800" fill="white"/><path fill="navy" d=""").Append('"');
var random = new Philox(42);
for (int count = 1; count <= 100_000; count++)
{
    int x = random.NextInt32(Width - 2);
    int y = random.NextInt32(Height - 2);
    path.Append(CultureInfo.InvariantCulture, $"M{x} {y}h3v3h-3z");
    for (int row = y; row < y + 3; row++)
    {
        var run = pixels.AsSpan(row * Stride + x * 4, 12);
        for (int offset = 0; offset < run.Length; offset += 4)
        {
            BinaryPrimitives.WriteUInt32BigEndian(run[offset..], 0x000080FF);
        }
    }

    if (count is 100 or 1_000 or 10_000 or 100_000)
    {
        byte[] svg = Encoding.UTF8.GetBytes(path.ToString() + "\"/></svg>");
        using var gzip = new MemoryStream();
        using (var packer = new GZipStream(gzip, CompressionLevel.Optimal, leaveOpen: true))
        {
            packer.Write(svg);
        }

        byte[] none = WritePng(pixels, RowFilter.None);
        byte[] up = WritePng(pixels, RowFilter.Up);
        Console.WriteLine(FormattableString.Invariant(
            $"{count,6} points   SVG {svg.Length,8}   gzip {gzip.Length,7}   PNG None {none.Length,7}   PNG Up {up.Length,7}"));
        if (args.Length == 1)
        {
            string file = FormattableString.Invariant($"scatter-{count}.png");
            using var output = File.Open(Path.Combine(args[0], file), FileMode.CreateNew, FileAccess.Write);
            output.Write(up);
        }
    }
}

// Non-interlaced RGBA8 with one filter for every row. The framework supplies the zlib stream.
static byte[] WritePng(ReadOnlySpan<byte> rgba, RowFilter filter)
{
    using var data = new MemoryStream();
    using (var zlib = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
    {
        byte[] row = new byte[1 + Stride];
        for (int y = 0; y < Height; y++)
        {
            var current = rgba.Slice(y * Stride, Stride);
            row[0] = (byte)filter;
            if (filter == RowFilter.None)
            {
                current.CopyTo(row.AsSpan(1));
            }
            else
            {
                // The row above the first one is all zero.
                var above = y == 0 ? default : rgba.Slice((y - 1) * Stride, Stride);
                for (int i = 0; i < Stride; i++)
                {
                    row[i + 1] = (byte)(current[i] - (above.IsEmpty ? 0 : above[i]));
                }
            }

            zlib.Write(row);
        }
    }

    using var png = new MemoryStream();
    png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
    byte[] header = new byte[13];
    BinaryPrimitives.WriteInt32BigEndian(header, Width);
    BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
    header[8] = 8;
    header[9] = 6; // RGBA
    WriteChunk(png, "IHDR"u8, header);
    WriteChunk(png, "IDAT"u8, data.GetBuffer().AsSpan(0, checked((int)data.Length)));
    WriteChunk(png, "IEND"u8, []);
    return png.ToArray();
}

static void WriteChunk(Stream destination, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
{
    var crc = new Crc32();
    crc.Append(type);
    crc.Append(data);
    Span<byte> word = stackalloc byte[4];
    BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
    destination.Write(word);
    destination.Write(type);
    destination.Write(data);
    BinaryPrimitives.WriteUInt32BigEndian(word, crc.GetCurrentHashAsUInt32());
    destination.Write(word);
}

internal enum RowFilter : byte
{
    None = 0,
    Up = 2,
}
