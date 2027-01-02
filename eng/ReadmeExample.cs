// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering;

/// <summary>Compares the example in the repository's README with the sample that holds the same program.</summary>
internal static class ReadmeExample
{
    /// <summary>
    /// Finds the first line where the README's C# blocks, with a blank line between them, are not the sample's code.
    /// </summary>
    /// <param name="readme">The lines of the README.</param>
    /// <param name="sample">The lines of the sample. Its code starts at the first using directive.</param>
    /// <returns>A sentence that names the line in each file, or <see langword="null"/> if the code is the same.</returns>
    public static string? FindDifference(string[] readme, string[] sample)
    {
        var shown = ReadCode(readme);
        var start = Array.FindIndex(sample, line => line.StartsWith("using ", StringComparison.Ordinal));
        if (start < 0)
        {
            return "The sample has no using directive, so its code has no start.";
        }

        for (var i = 0; i < Math.Max(shown.Count, sample.Length - start); i++)
        {
            var expected = start + i < sample.Length ? sample[start + i] : null;
            if (i >= shown.Count)
            {
                return $"The README leaves out line {start + i + 1} of the sample: \"{expected}\".";
            }

            var (line, text) = shown[i];
            if (expected is null)
            {
                return $"The sample does not have line {line} of the README: \"{text}\".";
            }

            if (text != expected)
            {
                return $"Line {line} of the README is \"{text}\", but line {start + i + 1} of the sample is \"{expected}\".";
            }
        }

        return null;
    }

    private static List<(int Line, string Text)> ReadCode(string[] page)
    {
        List<(int Line, string Text)> code = [];
        var isCode = false;
        for (var i = 0; i < page.Length; i++)
        {
            if (isCode && page[i] == "```")
            {
                isCode = false;
            }
            else if (isCode)
            {
                code.Add((i + 1, page[i]));
            }
            else if (page[i] == "```csharp")
            {
                isCode = true;
                if (code.Count > 0)
                {
                    code.Add((i + 1, ""));
                }
            }
        }

        return code;
    }
}
