// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using HybridTrial;
using HB = HarfBuzzSharp;

// A local timing experiment on already opened fonts. No layout or drawing.
static class Timing
{
    internal static void Compare(byte[] data)
    {
        var managed = new Face(data);
        using var blob = FontBytes.Copy(data);
        using var face = new HB.Face(blob, 0);
        using var font = new HB.Font(face);
        font.SetFunctionsOpenType();
        font.SetScale(face.UnitsPerEm, face.UnitsPerEm);
        var script = HB.Script.Parse("latn");
        var language = new HB.Language("und");
        using var scratch = new HB.Buffer();

        Glyph[] Shape(HB.Buffer buffer, string text)
        {
            buffer.AddUtf16(text);
            buffer.Direction = HB.Direction.LeftToRight;
            buffer.Script = script;
            buffer.Language = language;
            font.Shape(buffer, Array.Empty<HB.Feature>());
            var info = buffer.GetGlyphInfoSpan();
            var positions = buffer.GetGlyphPositionSpan();
            var result = new Glyph[info.Length];
            for (int i = 0; i < result.Length; i++)
            {
                var p = positions[i];
                result[i] = new Glyph(info[i].Codepoint, checked((int)info[i].Cluster),
                    p.XAdvance, p.XOffset, p.YOffset);
            }
            return result;
        }

        (string Name, Func<string, Glyph[]> Run)[] methods =
        [
            ("Managed", s => managed.Shape(s, "latn", "und", false).Glyphs),
            ("HB fresh", s => { using var b = new HB.Buffer(); return Shape(b, s); }),
            ("HB reused", s => { scratch.Reset(); return Shape(scratch, s); })
        ];
        string[] labels = ["AV", "office", "0105", "−12.5 °C", "0.001", "Time (ms)", "123", "10"];
        foreach (var label in labels)
        {
            var expected = methods[0].Run(label);
            foreach (var method in methods.Skip(1))
                if (!method.Run(label).SequenceEqual(expected)) throw new InvalidDataException(label);
        }

        const int count = 20000;
        var samples = new List<(string Name, double Us, double Bytes)>();
        for (int round = -3; round < 15; round++)
        for (int i = 0; i < methods.Length; i++)
        {
            var method = methods[(round + 3 + i) % methods.Length];
            int checksum = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            for (int j = 0; j < count; j++)
                checksum += method.Run(labels[j % labels.Length])[0].Advance;
            double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds / count;
            double bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)count;
            GC.KeepAlive(checksum);
            if (round >= 0) samples.Add((method.Name, us, bytes));
        }
        foreach (var group in samples.GroupBy(x => x.Name))
        {
            double median = group.Select(x => x.Us).Order().ElementAt(7);
            double allocated = group.Select(x => x.Bytes).Order().ElementAt(7);
            Console.WriteLine($"{group.Key} {median:F2} us/run, {allocated:F0} managed bytes/run");
        }
    }
}
