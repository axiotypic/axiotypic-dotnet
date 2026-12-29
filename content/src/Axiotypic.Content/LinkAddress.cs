// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text;

namespace Axiotypic.Content;

/// <summary>Addresses and paths in ASCII, for a link or an image. Each writer then escapes them for its own format.</summary>
internal static class LinkAddress
{
    // What RFC 3986 allows in an address, https://doi.org/10.17487/RFC3986, with the sign that starts an escape.
    private static readonly SearchValues<char> s_address =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~:/?#[]@!$&'()*+,;=%");

    // In a path, a colon, question mark or number sign is part of a name.
    private static readonly SearchValues<char> s_path =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~/[]@!$&'()*+,;=%");

    /// <summary>The address of a link.</summary>
    public static string Of(Uri target) => Encode(target.AbsoluteUri, s_address);

    /// <summary>The address of a file in a directory.</summary>
    /// <param name="directory">The path of the directory, which can hold escapes such as <c>%20</c>, or nothing.</param>
    /// <param name="name">The name of the file, which needs no escape.</param>
    public static string OfFile(string directory, string name)
    {
        // A leading double slash introduces a host in a URL. Keep a rooted path rooted on the same host.
        var path = Encode(directory.StartsWith("//", StringComparison.Ordinal) ? "/" + directory.TrimStart('/') : directory, s_path);
        return path.Length is 0 || path.EndsWith('/', StringComparison.Ordinal) ? path + name : $"{path}/{name}";
    }

    /// <summary>
    /// The <c>file</c> address of a saved file, or <see langword="null"/> if it is not on a drive of this computer. On Windows, a
    /// link to another computer can make this one sign in there.
    /// </summary>
    /// <param name="path">The full path, as it is. A percent sign in it is part of a name.</param>
    /// <param name="isWindows">Whether the path has the form that Windows uses.</param>
    public static string? OfSavedFile(string path, bool isWindows)
    {
        if (!isWindows)
        {
            return "file://" + EncodeNames(path, '/');
        }

        return path.Length > 2 && char.IsAsciiLetter(path[0]) && path[1] is ':' && path[2] is '\\'
            ? $"file:///{path[..2]}{EncodeNames(path[2..], '\\')}"
            : null;
    }

    private static string EncodeNames(string path, char separator) => string.Join('/', path.Split(separator).Select(Uri.EscapeDataString));

    private static string Encode(string text, SearchValues<char> allowed)
    {
        if (!text.AsSpan().ContainsAnyExcept(allowed) && !text.Contains('%', StringComparison.Ordinal))
        {
            return text;
        }

        var encoded = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length;)
        {
            _ = Rune.DecodeFromUtf16(text.AsSpan(index), out var rune, out var length);
            var isEscape = text[index] is '%' && index + 2 < text.Length && char.IsAsciiHexDigit(text[index + 1]) && char.IsAsciiHexDigit(text[index + 2]);
            _ = isEscape || (text[index] is not '%' && allowed.Contains(text[index]))
                ? encoded.Append(text[index])
                : encoded.Append(Uri.EscapeDataString(rune.ToString()));
            index += length;
        }

        return encoded.ToString();
    }
}
