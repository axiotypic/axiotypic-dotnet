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

    // In a path, a question mark or a number sign is part of a name.
    private static readonly SearchValues<char> s_path =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~:/[]@!$&'()*+,;=%");

    /// <summary>The address of a link.</summary>
    public static string Of(Uri target) => Encode(target.AbsoluteUri, s_address);

    /// <summary>The address of a file in a directory.</summary>
    /// <param name="directory">The path of the directory, which can hold escapes such as <c>%20</c>, or nothing.</param>
    /// <param name="name">The name of the file, which needs no escape.</param>
    public static string OfFile(string directory, string name)
    {
        var path = Encode(directory, s_path);
        return path.Length is 0 || path.EndsWith('/', StringComparison.Ordinal) ? path + name : $"{path}/{name}";
    }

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
