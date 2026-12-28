// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Content;

/// <summary>The files for the images of one document. Each has a name of its own, which comes from the title of the image.</summary>
/// <param name="directory">The directory for the files.</param>
/// <param name="makesDirectory">Whether to make the directory if it does not exist.</param>
internal sealed class ImageFiles(string directory, bool makesDirectory = true)
{
    private const int LongestName = 60;
    private const string Untitled = "figure";

    private readonly HashSet<string> _names = [];

    // The number to try next for each title. Without it, many images with one title would each try every number again.
    private readonly Dictionary<string, int> _numbers = [];

    /// <summary>Saves a file and gives its name. A file from an earlier run is replaced.</summary>
    public string Save(string? title, string extension, byte[] content)
    {
        var name = NewName(title) + extension;
        if (makesDirectory)
        {
            _ = Directory.CreateDirectory(directory);
        }

        // Write beside the old file and then swap, so that no reader finds half a file and a link there is not followed.
        var path = Path.Combine(directory, name);
        var part = Path.Combine(directory, $"{Path.GetRandomFileName()}.tmp");
        try
        {
            using (var output = new FileStream(part, FileMode.CreateNew, FileAccess.Write))
            {
                output.Write(content);
            }

            File.Move(part, path, overwrite: true);
        }
        catch
        {
            Delete(part);
            throw;
        }

        return name;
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

    private string NewName(string? title)
    {
        var first = NameFrom(title);
        var name = first;
        while (!_names.Add(name))
        {
            var number = _numbers.GetValueOrDefault(first, 2);
            _numbers[first] = number + 1;
            var suffix = string.Create(CultureInfo.InvariantCulture, $"-{number}");
            name = first[..Math.Min(first.Length, LongestName - suffix.Length)].TrimEnd('-') + suffix;
        }

        return name;
    }

    /// <summary>Whether Windows gives the name to a device: https://learn.microsoft.com/windows/win32/fileio/naming-a-file.</summary>
    private static bool IsReserved(string name) =>
        name is "con" or "prn" or "aux" or "nul"
        || (name.Length is 4 && char.IsAsciiDigit(name[3]) && (name.StartsWith("com", StringComparison.Ordinal) || name.StartsWith("lpt", StringComparison.Ordinal)));

    /// <summary>Removes part of a file after another error, which is the one that the caller must see.</summary>
    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
