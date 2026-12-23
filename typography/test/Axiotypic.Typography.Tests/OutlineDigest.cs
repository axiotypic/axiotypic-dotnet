// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Axiotypic.Typography.Tests;

/// <summary>Shortens an outline in the way that ReferenceValues/README.md describes.</summary>
internal static class OutlineDigest
{
    public static string Of(string text)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(text)))[..16];
    }

    public static string Of(GlyphOutline outline)
    {
        return Of(string.Join('\n', Contours(outline)));
    }

    /// <summary>Writes each contour as steps in half units, from the step that gives the smallest list.</summary>
    public static IEnumerable<string> Contours(GlyphOutline outline)
    {
        var steps = new List<int[]>();
        int[] at = [];
        foreach (var segment in outline.Segments)
        {
            int[] end = [Doubled(segment.X), Doubled(segment.Y)];
            if (segment.Kind is OutlineSegmentKind.Quadratic)
            {
                steps.Add([Doubled(segment.Control1X), Doubled(segment.Control1Y), .. end]);
            }
            else if (segment.Kind is OutlineSegmentKind.Line or OutlineSegmentKind.Close && !end.SequenceEqual(at))
            {
                steps.Add(end);
            }

            at = end;
            if (segment.Kind is OutlineSegmentKind.Close)
            {
                var first = Enumerable.Range(0, steps.Count).Order(Comparer<int>.Create((a, b) => Compare(steps, a, b)));
                var start = first.FirstOrDefault();
                yield return string.Join(' ', steps[start..].Concat(steps[..start]).Select(Text));
                steps.Clear();
            }
        }
    }

    private static int Doubled(double value)
    {
        var doubled = 2 * value;
        Assert.Equal(Math.Round(doubled), doubled);
        return (int)doubled;
    }

    private static string Text(int[] step)
    {
        var numbers = step.Select(number => number.ToString(CultureInfo.InvariantCulture));
        return (step.Length == 2 ? "L" : "Q") + string.Join(',', numbers);
    }

    private static int Compare(List<int[]> steps, int a, int b)
    {
        for (var i = 0; i < steps.Count; i++)
        {
            var order = steps[(a + i) % steps.Count].AsSpan().SequenceCompareTo(steps[(b + i) % steps.Count]);
            if (order != 0)
            {
                return order;
            }
        }

        return 0;
    }
}
