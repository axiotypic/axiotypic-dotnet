// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#:project ../src/Axiotypic.Drawing.Raster/Axiotypic.Drawing.Raster.csproj
#:project ../../numerics/src/Axiotypic.Numerics/Axiotypic.Numerics.csproj

// Run from the root with dotnet run --file drawing/benchmarks/Scatter.cs -c Release --
// Use the workload of docs/plotting-bitmap-reference.cs. Time neither the generator nor the checks.
// To keep the PNG, pass the path of a new file after --.
using System.Diagnostics;
using System.Runtime.InteropServices;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Numerics;

const int Width = 1200;
const int Height = 800;
var random = new Philox(42);
var rectangles = new RectD[100_000];
var expected = new Rgba32[Width * Height];
Array.Fill(expected, Colors.White);
for (var i = 0; i < rectangles.Length; i++)
{
    var x = random.NextInt32(Width - 2);
    var y = random.NextInt32(Height - 2);
    rectangles[i] = new(x, y, 3, 3);
    for (var row = y; row < y + 3; row++)
    {
        expected.AsSpan((row * Width) + x, 3).Fill(Colors.Navy);
    }
}

Console.WriteLine($"{RuntimeInformation.FrameworkDescription} {RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}");
var clock = Stopwatch.StartNew();
var builder = new PictureBuilder(new SizeD(Width, Height));
builder.FillRectangle(new(0, 0, Width, Height), Colors.White);
builder.FillRectangles(rectangles, Colors.Navy);
var picture = builder.Build();
Console.WriteLine($"Record once {clock.Elapsed.TotalMilliseconds:F2} ms");
var times = new double[9];
var bytes = new long[times.Length];
for (var i = -1; i < times.Length; i++)
{
    var before = GC.GetAllocatedBytesForCurrentThread();
    clock.Restart();
    using var bitmap = Rasterizer.Render(picture);
    clock.Stop();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    if (i == -1)
    {
        Console.WriteLine($"First render {clock.Elapsed.TotalMilliseconds:F2} ms, {allocated} bytes allocated");
    }
    else
    {
        times[i] = clock.Elapsed.TotalMilliseconds;
        bytes[i] = allocated;
    }

    for (var y = 0; y < Height; y++)
    {
        var row = bitmap.GetRowSpan(y);
        for (var x = 0; x < Width; x++)
        {
            var pixel = row.Slice(x * 4, 4);
            if (new Rgba32(pixel[0], pixel[1], pixel[2], pixel[3]) != expected[(y * Width) + x])
            {
                throw new InvalidOperationException($"Unexpected color at ({x}, {y}).");
            }
        }
    }
}

Array.Sort(times);
Array.Sort(bytes);
Console.WriteLine($"Median of nine renders {times[4]:F2} ms, {bytes[4]} bytes allocated, range {times[0]:F2}–{times[8]:F2} ms");

using var image = Rasterizer.Render(picture);
using var png = new MemoryStream();
clock.Restart();
PngWriter.WriteBitmap(image, png);
clock.Stop();
Console.WriteLine($"Encode once {clock.Elapsed.TotalMilliseconds:F2} ms, {png.Length} PNG bytes");
if (args.Length == 1)
{
    using var file = File.Open(args[0], FileMode.CreateNew, FileAccess.Write);
    png.WriteTo(file);
}
