// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;

namespace Axiotypic.Benchmarking;

/// <summary>The rows of one file. Its name, which the person who ran it chose, stands for the machine.</summary>
internal sealed record Results(string Name, JsonElement Machine, JsonElement[] Rows)
{
    internal static Results Read(string file)
    {
        var rows = File.ReadLines(file).Select(line => JsonElement.Parse(line)).ToArray();
        return new(Path.GetFileNameWithoutExtension(file), rows[0], rows[1..]);
    }
}

/// <summary>Writes the parts of a Markdown report that do not depend on what was timed.</summary>
internal static class ReportTables
{
    /// <summary>Writes what each file says about its machine, and names the other differences between the files.</summary>
    internal static void Machines(Results[] results, TextWriter output)
    {
        Head("Machines", ["", .. results.Select(r => r.Name)], 1 + results.Length, output);
        var different = new List<string>();
        // The first file might predate an optional engine. Keep each field in the order it first appears.
        var fields = results.SelectMany(r => r.Machine.EnumerateObject()).DistinctBy(f => f.Name);
        foreach (var field in fields.Where(f => f.Name != "kind"))
        {
            var values = results.Select(r => r.Machine.TryGetProperty(field.Name, out var v) ? v.ToString() : "").ToArray();
            output.WriteLine($"| {field.Name} | {string.Join(" | ", values)} |");
            // The other fields describe the machine, which is what the files are meant to compare.
            if (field.Name is "dotNet" or "python" or "packages" or "blas" or "library" or "inputs" or "settings"
                or "harness" or "repeats" or "cmdStan" or "compiler"
                // A file without an engine says nothing about its version or build.
                && values.Where(v => v.Length > 0).Distinct().Count() > 1)
            {
                different.Add(field.Name);
            }
        }

        output.WriteLine();
        if (different.Count > 0)
        {
            output.WriteLine($"**The files also differ in: {string.Join(", ", different)}.** A gap between them need not come from the machine.");
            output.WriteLine();
        }
    }

    /// <summary>
    /// Writes the title and the head of a table. The first columns, as many as left says, hold text, and the others numbers.
    /// </summary>
    internal static void Head(string title, string[] columns, int left, TextWriter output)
    {
        output.WriteLine($"### {title}");
        output.WriteLine();
        output.WriteLine($"| {string.Join(" | ", columns)} |");
        output.WriteLine($"| {string.Join(" | ", columns.Select((_, i) => i < left ? "---" : "---:"))} |");
    }

    /// <summary>One cell for each machine: the median, and its ratio to that of the first machine in brackets.</summary>
    internal static IEnumerable<string> Medians(double[][] sorted) =>
        sorted.Select((c, i) => c.Length == 0 ? "" : i == 0 || sorted[0].Length == 0 ? Digits(Middle(c))
            : Invariant($"{Digits(Middle(c))} ({Middle(c) / Middle(sorted[0]):F2})"));

    internal static double Middle(double[] sorted) => (sorted[sorted.Length / 2] + sorted[(sorted.Length - 1) / 2]) / 2;

    /// <summary>Three significant digits, without an exponent.</summary>
    internal static string Digits(double value)
    {
        var decimals = value == 0 ? 0 : Math.Clamp(2 - (int)Math.Floor(Math.Log10(Math.Abs(value))), 0, 6);
        return value.ToString($"N{decimals}", CultureInfo.InvariantCulture);
    }

    internal static string TextOf(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) ? value.GetString()! : "";

    internal static double NumberOf(JsonElement row, string name) => row.GetProperty(name).GetDouble();

    internal static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
