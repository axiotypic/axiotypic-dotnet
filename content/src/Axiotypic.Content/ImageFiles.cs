// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Content;

/// <summary>The files for the images of one document. Each has a name of its own, which comes from the title of the image.</summary>
/// <param name="directory">The directory for the files.</param>
/// <param name="makesDirectory">Whether to make the directory if it does not exist.</param>
/// <param name="pending">Where the files wait for the rest of the document, or <see langword="null"/> to save each at once.</param>
internal sealed class ImageFiles(string directory, bool makesDirectory = true, PendingFiles? pending = null)
{
    private const int LongestName = 60;
    private const string Untitled = "figure";

    private readonly string _directory = Path.GetFullPath(directory);

    // Every name already saved, with the next number to try if another title gives that name.
    private readonly Dictionary<string, int> _numbers = [];

    /// <summary>The name of each file, in the order of the document.</summary>
    public List<string> Names { get; } = [];

    /// <summary>Saves a file and gives its name. A file from an earlier run is replaced.</summary>
    public string Save(string? title, string extension, ReadOnlySpan<byte> content)
    {
        var first = NameFrom(title);
        var name = first;
        if (_numbers.TryGetValue(first, out var number))
        {
            do
            {
                var suffix = string.Create(CultureInfo.InvariantCulture, $"-{number}");
                name = first[..Math.Min(first.Length, LongestName - suffix.Length)].TrimEnd('-') + suffix;
                number++;
            }
            while (_numbers.ContainsKey(name));
        }

        // Reserve the name only after a successful write, so a retry gets the same name.
        var file = name + extension;
        WriteFile(file, content);
        _numbers.Add(name, 2);
        Names.Add(file);
        if (name != first)
        {
            _numbers[first] = number;
        }

        return file;
    }

    /// <summary>
    /// A name of ASCII letters, digits and hyphens, in lower case because some systems ignore case. It can hold no path.
    /// </summary>
    internal static string NameFrom(string? title)
    {
        var name = new StringBuilder(LongestName);
        foreach (var character in title ?? "")
        {
            if (name.Length == LongestName)
            {
                break;
            }

            if (char.IsAsciiLetterOrDigit(character))
            {
                _ = name.Append(char.ToLowerInvariant(character));
            }
            else if (name.Length > 0 && name[^1] is not '-')
            {
                _ = name.Append('-');
            }
        }

        var text = name.ToString().TrimEnd('-');
        return text.Length is 0 ? Untitled : IsReserved(text) ? $"{Untitled}-{text}" : text;
    }

    private void WriteFile(string name, ReadOnlySpan<byte> content)
    {
        if (makesDirectory)
        {
            _ = Directory.CreateDirectory(_directory);
        }

        // Write beside the old file and then swap, so that no reader finds half a file and a link there is not followed.
        var path = Path.Combine(_directory, name);
        if (pending is not null)
        {
            pending.Add(path, content);
            return;
        }

        using var files = new PendingFiles();
        files.Add(path, content);
        files.Keep();
    }

    /// <summary>Whether Windows gives the name to a device: https://learn.microsoft.com/windows/win32/fileio/naming-a-file.</summary>
    private static bool IsReserved(string name) =>
        name is "con" or "prn" or "aux" or "nul"
        || (name.Length is 4 && char.IsAsciiDigit(name[3]) && (name.StartsWith("com", StringComparison.Ordinal) || name.StartsWith("lpt", StringComparison.Ordinal)));
}
