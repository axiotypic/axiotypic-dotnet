// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Globalization;

/// <summary>
/// Finds codes of two or three ASCII letters, in either case.
/// </summary>
/// <remarks>
/// This holds one bit for each possible code. It takes far less time to build than a frozen collection, which matters to
/// the first lookup in a process, and a lookup takes no longer.
/// </remarks>
internal sealed class LetterCodeIndex
{
    private const int Alpha2Count = 26 * 26;
    private const int Alpha3Count = 26 * 26 * 26;
    private const int BitsPerWord = 64;

    private readonly ulong[] _words;

    /// <summary>The number of codes in the words before each word.</summary>
    private readonly ushort[] _precedingCodes;

    private LetterCodeIndex(ulong[] words)
    {
        _words = words;
        _precedingCodes = new ushort[words.Length];

        for (var i = 1; i < words.Length; i++)
        {
            _precedingCodes[i] = (ushort)(_precedingCodes[i - 1] + BitOperations.PopCount(words[i - 1]));
        }
    }

    public static LetterCodeIndex Create(ReadOnlySpan<AsciiChar2> codes)
    {
        // The extra word has room for the position of a value that is not a code. Its bit is never set.
        var words = new ulong[(Alpha2Count / BitsPerWord) + 1];

        foreach (var code in codes)
        {
            SetBit(words, GetPosition(code));
        }

        return new(words);
    }

    public static LetterCodeIndex Create(ReadOnlySpan<AsciiChar3> codes)
    {
        var words = new ulong[(Alpha3Count / BitsPerWord) + 1];

        foreach (var code in codes)
        {
            SetBit(words, GetPosition(code));
        }

        return new(words);
    }

    /// <summary>Reads two-letter codes that are separated by spaces.</summary>
    public static AsciiChar2[] ParseAlpha2(string codes)
    {
        return Array.ConvertAll(codes.Split(' '), static code => (AsciiChar2)code);
    }

    /// <summary>Reads three-letter codes that are separated by spaces.</summary>
    public static AsciiChar3[] ParseAlpha3(string codes)
    {
        return Array.ConvertAll(codes.Split(' '), static code => (AsciiChar3)code);
    }

    public bool Contains(AsciiChar2 code)
    {
        return HasBit(GetPosition(code));
    }

    public bool Contains(AsciiChar3 code)
    {
        return HasBit(GetPosition(code));
    }

    /// <summary>Returns where a code comes in alphabetical order, or -1 if it is not in the index.</summary>
    public int IndexOf(AsciiChar3 code)
    {
        var position = GetPosition(code);

        if (!HasBit(position))
        {
            return -1;
        }

        var word = position / BitsPerWord;
        var lowerBits = (1UL << (position % BitsPerWord)) - 1;
        return _precedingCodes[word] + BitOperations.PopCount(_words[word] & lowerBits);
    }

    private bool HasBit(int position)
    {
        return (_words[position / BitsPerWord] & (1UL << (position % BitsPerWord))) != 0;
    }

    private static void SetBit(ulong[] words, int position)
    {
        words[position / BitsPerWord] |= 1UL << (position % BitsPerWord);
    }

    private static int GetPosition(AsciiChar2 code)
    {
        var (c0, c1) = code;
        uint first = GetLetter(c0), second = GetLetter(c1);
        return first < 26 && second < 26 ? (int)((first * 26) + second) : Alpha2Count;
    }

    private static int GetPosition(AsciiChar3 code)
    {
        var (c0, c1, c2) = code;
        uint first = GetLetter(c0), second = GetLetter(c1), third = GetLetter(c2);
        return first < 26 && second < 26 && third < 26 ? (int)((((first * 26) + second) * 26) + third) : Alpha3Count;
    }

    /// <summary>Returns 0 to 25 for a letter in either case, and more for any other character.</summary>
    private static uint GetLetter(AsciiChar character)
    {
        return ((uint)(byte)character | 0x20) - 'a';
    }
}
