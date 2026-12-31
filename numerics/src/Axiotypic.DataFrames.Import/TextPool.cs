// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.DataFrames.Import;

// One lookup per text column, kept across batches. Bound both the table and the text it can keep alive.
internal sealed class TextPool
{
    private const int MaxNames = 1_024;
    private const int MaxCharacters = 65_536;

    // Allow a full set of different names to repeat once before judging how often the lookup helps.
    private const int WindowSize = 2 * MaxNames;
    private HashSet<string>.AlternateLookup<ReadOnlySpan<char>>? _lookup =
        new HashSet<string>(SeededOrdinal.Instance).GetAlternateLookup<ReadOnlySpan<char>>();
    private int _remainingCharacters = MaxCharacters;
    private int _fields;
    private int _hits;

    internal NaValue<string> ParseOptional(ReadOnlySpan<char> text, CultureInfo culture) => Parse(text, culture);

    internal string Parse(ReadOnlySpan<char> text, CultureInfo _) =>
        _lookup is { } lookup ? GetOrAdd(text, lookup) : text.ToString();

    private string GetOrAdd(ReadOnlySpan<char> text, HashSet<string>.AlternateLookup<ReadOnlySpan<char>> lookup)
    {
        string value;
        if (text.Length <= MaxCharacters && lookup.TryGetValue(text, out var match))
        {
            _hits++;
            value = match;
        }
        else
        {
            value = text.ToString();
            if (lookup.Set.Count < MaxNames && text.Length <= _remainingCharacters)
            {
                lookup.Set.Add(value);
                _remainingCharacters -= text.Length;
            }
        }

        // Check each window separately so a repeated prefix cannot hide a long run of identifiers.
        if (++_fields == WindowSize)
        {
            if (_hits < WindowSize / 2)
            {
                _lookup = null;
            }

            _fields = 0;
            _hits = 0;
        }

        return value;
    }

    // HashSet can substitute an unseeded hash for StringComparer.Ordinal. Use the runtime's
    // process seed from the first field and compare the decoded characters on every match.
    private sealed class SeededOrdinal : IEqualityComparer<string>, IAlternateEqualityComparer<ReadOnlySpan<char>, string>
    {
        internal static SeededOrdinal Instance { get; } = new();

        public bool Equals(string? x, string? y) => string.Equals(x, y, StringComparison.Ordinal);
        public int GetHashCode(string obj) => obj.GetHashCode(StringComparison.Ordinal);
        public bool Equals(ReadOnlySpan<char> alternate, string other) => alternate.SequenceEqual(other);
        public int GetHashCode(ReadOnlySpan<char> alternate) => string.GetHashCode(alternate, StringComparison.Ordinal);
        public string Create(ReadOnlySpan<char> alternate) => alternate.ToString();
    }
}
