// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Axiotypic.Cosmos.SessionTokens;

/// <summary>
/// The progress of one partition key range. It is either a single LSN, such as <c>120</c>, or a vector with a
/// version, an LSN and an LSN for each region, such as <c>2#120#1=118#3=120</c>.
/// </summary>
internal sealed class RangeProgress
{
    // Null for a single LSN.
    private readonly long? _version;
    private readonly long _lsn;
    private readonly SortedDictionary<uint, long> _regions;

    private RangeProgress(long? version, long lsn, SortedDictionary<uint, long> regions)
    {
        _version = version;
        _lsn = lsn;
        _regions = regions;
    }

    public static bool TryParse(ReadOnlySpan<char> value, [NotNullWhen(true)] out RangeProgress? progress)
    {
        progress = null;

        long? version = null;
        var lsn = 0L;
        var regions = new SortedDictionary<uint, long>();
        var position = 0;

        foreach (var segment in value.Split('#'))
        {
            var part = value[segment];

            if (position < 2)
            {
                // The first number is the version if another follows it.
                version = position == 0 ? null : lsn;

                if (!TryParseNumber(part, out lsn))
                {
                    return false;
                }
            }
            else
            {
                var separator = part.IndexOf('=');

                if (separator < 0
                    || !TryParseId(part[..separator], out var region)
                    || !TryParseNumber(part[(separator + 1)..], out var regionLsn)
                    || !regions.TryAdd(region, regionLsn))
                {
                    return false;
                }
            }

            position++;
        }

        progress = new RangeProgress(version, lsn, regions);
        return true;
    }

    public static bool TryParseId(ReadOnlySpan<char> value, out uint id)
    {
        id = 0;

        return !value.ContainsAnyExceptInRange('0', '9')
            && uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id);
    }

    public bool TryMerge(RangeProgress other, [NotNullWhen(true)] out RangeProgress? merged)
    {
        merged = null;

        if (_version.HasValue != other._version.HasValue)
        {
            return false;
        }

        var sameVersion = _version == other._version;

        if (sameVersion && !_regions.Keys.SequenceEqual(other._regions.Keys))
        {
            return false;
        }

        var (newer, older) = sameVersion || _version > other._version ? (this, other) : (other, this);
        var regions = new SortedDictionary<uint, long>();

        foreach (var (region, lsn) in newer._regions)
        {
            regions[region] = older._regions.TryGetValue(region, out var olderLsn) ? Math.Max(lsn, olderLsn) : lsn;
        }

        // The LSN can start again at a lower number with a new version, so an older version's is no guide.
        merged = new RangeProgress(newer._version, sameVersion ? Math.Max(_lsn, other._lsn) : newer._lsn, regions);
        return true;
    }

    public override string ToString()
    {
        if (_version is null)
        {
            return _lsn.ToString(CultureInfo.InvariantCulture);
        }

        return string.Join(
            '#',
            [
                _version.Value.ToString(CultureInfo.InvariantCulture),
                _lsn.ToString(CultureInfo.InvariantCulture),
                .. _regions.Select(
                    region => string.Create(CultureInfo.InvariantCulture, $"{region.Key}={region.Value}")),
            ]);
    }

    private static bool TryParseNumber(ReadOnlySpan<char> value, out long number)
    {
        number = 0;

        // The SDK reads a minus sign but not a plus sign. .NET would also ignore null characters at the end.
        var digits = value.StartsWith('-') ? value[1..] : value;

        return !digits.ContainsAnyExceptInRange('0', '9')
            && long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    }
}
