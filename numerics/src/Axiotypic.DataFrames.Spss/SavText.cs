// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss;

// Turns bytes into text, and refuses bytes that do not fit the encoding.
internal sealed class SavText
{
    private readonly Encoding _encoding;

    private SavText(Encoding encoding)
    {
        _encoding = (Encoding)encoding.Clone();
        _encoding.DecoderFallback = DecoderFallback.ExceptionFallback;
    }

    // Use the caller's encoding, then the name in the file, then its code. .NET does not know every name for an encoding that
    // it has. Older versions of SPSS wrote the code for ASCII whatever they used, so ASCII means that we do not know what the
    // other letters are.
    internal static SavText Choose(Encoding? chosen, string? name, int code)
    {
        var encoding = chosen
            ?? (name is not null ? Find(name) : null)
            ?? (code is not (0 or 2 or 3) ? Find(code) : name is null ? Encoding.ASCII : null);
        return encoding is not null && ExtendsAscii(encoding)
            ? new(encoding)
            : throw new InvalidDataException(
                $"The file names an encoding that is not known, '{MessageText.Describe(name ?? $"{code}")}'. Set SpssOptions.Encoding.");
    }

    // The format pads text with ASCII spaces and separates names with ASCII signs.
    internal static bool ExtendsAscii(Encoding encoding)
    {
        Span<byte> bytes = stackalloc byte['~' - ' ' + 1];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(' ' + i);
        }

        string text;
        try
        {
            text = encoding.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return false;
        }

        return text == Encoding.ASCII.GetString(bytes);
    }

    // Some programs pad a text with NUL.
    internal static ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> bytes) => bytes.TrimEnd(" \0"u8);

    // The caller says where the text is, such as "The label of 'age'", for the message of an error.
    internal string Decode(ReadOnlySpan<byte> bytes, string where, bool isFull = false) =>
        TryDecode(bytes, isFull) ?? throw Invalid(where);

    // The bytes of a field, without the padding at its end. A program that cuts a text fills the field.
    internal string DecodeField(ReadOnlySpan<byte> field, string where, bool mayBeCut = true)
    {
        var bytes = Trim(field);
        return Decode(bytes, where, isFull: mayBeCut && bytes.Length == field.Length);
    }

    // Null if the bytes do not fit the encoding. Programs cut a text to fit its field, even in the middle of a letter. So if
    // the text fills its field, leave out a letter that is not complete at the end.
    internal string? TryDecode(ReadOnlySpan<byte> bytes, bool isFull)
    {
        try
        {
            return _encoding.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return isFull ? DecodeCut(bytes) : null;
        }
    }

    private string? DecodeCut(ReadOnlySpan<byte> bytes)
    {
        char[] letters = new char[_encoding.GetMaxCharCount(bytes.Length)];
        try
        {
            // Without a flush, the decoder waits for the rest of the last letter and gives no error.
            int count = _encoding.GetDecoder().GetChars(bytes, letters, flush: false);
            return new string(letters, 0, count).TrimEnd(' ');
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    internal InvalidDataException Invalid(string where) => new(
        $"{where} has bytes that are not valid {_encoding.WebName}. If the file uses another encoding, set SpssOptions.Encoding.");

    // The older encodings of Windows are in a provider that a program need not have registered.
    private static Encoding? Find(string name)
    {
        try
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(name) ?? Encoding.GetEncoding(name);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException)
        {
            return CodePage(name) is > 0 and var code ? Find(code) : null;
        }
    }

    // SPSS writes some names that .NET does not know, such as cp932. "Character Encoding Record" in the PSPP manual lists the
    // names that people have seen: https://pspp.benpfaff.org/manual/system-file.html
    private static int CodePage(string name)
    {
        if (name.Equals("windows-31j", StringComparison.OrdinalIgnoreCase))
        {
            return 932;
        }

        if (name.Equals("utf8", StringComparison.OrdinalIgnoreCase))
        {
            return Encoding.UTF8.CodePage;
        }

        int start = name.StartsWith("cp", StringComparison.OrdinalIgnoreCase) ? 2
            : name.StartsWith("windows-", StringComparison.OrdinalIgnoreCase) ? 8 : name.Length;
        return int.TryParse(name.AsSpan(start), NumberStyles.None, CultureInfo.InvariantCulture, out int code) ? code : 0;
    }

    private static Encoding? Find(int code)
    {
        try
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(code) ?? Encoding.GetEncoding(code);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
