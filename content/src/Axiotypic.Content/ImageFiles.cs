// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Content;

/// <summary>The image files of one document. Each has a name of its own, which comes from the title of the image.</summary>
internal sealed class ImageFiles(ImageFolder folder)
{
    private const int LongestName = 60;
    private const string Untitled = "figure";

    private readonly HashSet<string> _names = [];

    // The number to try next for each title. Without it, many images with one title would each try every number again.
    private readonly Dictionary<string, int> _numbers = [];

    /// <summary>Saves an image and gives the address for its link. A file from an earlier run is replaced.</summary>
    public string Save(string? title, string mediaType, byte[] image)
    {
        var name = NewName(title) + (mediaType is "image/png" ? ".png" : ".svg");
        _ = Directory.CreateDirectory(folder.Directory);

        // Write beside the old file and then swap, so that no reader finds half an image and a link there is not followed.
        var path = Path.Combine(folder.Directory, name);
        var part = Path.Combine(folder.Directory, $"{Path.GetRandomFileName()}.tmp");
        try
        {
            using (var output = new FileStream(part, FileMode.CreateNew, FileAccess.Write))
            {
                output.Write(image);
            }

            File.Move(part, path, overwrite: true);
        }
        catch
        {
            Delete(part);
            throw;
        }

        return LinkAddress.OfFile(folder.LinkPath, name);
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
