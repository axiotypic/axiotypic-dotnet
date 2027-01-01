// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Cosmos.SessionTokens.Tests;

public sealed class CosmosSessionTokensTests
{
    [Theory]
    [InlineData("0:10", "0:4", "0:10")]
    [InlineData("0:-1#10", "0:-1#4", "0:-1#10")]
    [InlineData("0:-1#10", "1:-1#4", "0:-1#10,1:-1#4")]
    [InlineData("0:-1#10,1:-1#4", "0:-1#9,2:-1#8", "0:-1#10,1:-1#4,2:-1#8")]
    [InlineData("0:2#10#1=20#2=5", "0:2#12#2=15#1=10", "0:2#12#1=20#2=15")]
    [InlineData("0:2#100#1=20#2=5", "0:3#10#1=15#3=8", "0:3#10#1=20#3=8")]
    [InlineData("0:2#100", "0:3#10", "0:3#10")]
    [InlineData("0:9223372036854775807", "0:10", "0:9223372036854775807")]
    [InlineData("0:-1#10", null, "0:-1#10")]
    [InlineData("0:-1#10", "", "0:-1#10")]
    [InlineData(null, null, "")]
    public void MergingKeepsTheProgressOfEachRangeAndRegion(string? first, string? second, string expected)
    {
        Assert.True(CosmosSessionTokens.TryMerge(first, second, out var merged));
        Assert.Equal(expected, merged);

        Assert.True(CosmosSessionTokens.TryMerge(second, first, out var reversed));
        Assert.Equal(expected, reversed);

        Assert.True(CosmosSessionTokens.TryMerge(merged, merged, out var repeated));
        Assert.Equal(expected, repeated);
    }

    [Fact]
    public void RangesAreMergedByNumberAndWrittenInOrder()
    {
        Assert.True(CosmosSessionTokens.TryMerge("0:-1#10,00:-1#20,000:-1#5", "10:-1#3,2:-1#7", out var merged));
        Assert.Equal("0:-1#20,2:-1#7,10:-1#3", merged);
    }

    [Theory]
    [InlineData("opaque")]
    [InlineData("0:")]
    [InlineData(":1#10")]
    [InlineData("-1:1#10")]
    [InlineData("4294967296:1#10")]
    [InlineData("0:future#format")]
    [InlineData("0:1#10,")]
    [InlineData(",0:1#10")]
    [InlineData("0:1#10#")]
    [InlineData("0:1#10#1")]
    [InlineData("0:1#10#1=")]
    [InlineData("0:1#10#=5")]
    [InlineData("0:1#10#1=5#1=8")]
    [InlineData("0:1#9223372036854775808")]
    [InlineData("0:+1#10")]
    [InlineData("0:1#+10")]
    [InlineData("0:1#-")]
    [InlineData("0: 1#10")]
    [InlineData("0:1#10\0")]
    [InlineData("0\0:1#10")]
    [InlineData("0:1#\u0661")]
    public void AMalformedTokenIsRefused(string token)
    {
        Assert.False(CosmosSessionTokens.TryMerge("1:1#10", token, out var merged));
        Assert.Null(merged);
        Assert.False(CosmosSessionTokens.TryMerge(token, null, out _));
    }

    [Theory]
    [InlineData("0:1#10", "0:10")]
    [InlineData("0:1#10#1=5", "0:1#10#2=8")]
    [InlineData("0:1#10#1=5", "0:1#10")]
    public void EntriesThatCannotBeComparedAreRefused(string first, string second)
    {
        Assert.False(CosmosSessionTokens.TryMerge(first, second, out _));
        Assert.False(CosmosSessionTokens.TryMerge(second, first, out _));
    }

    // The last token has a newer version of the range, which hides the conflict from a merge of one entry at a time.
    [Theory]
    [InlineData("0:1#10#1=1,0:1#10#2=2", "0:2#20#1=1#2=2")]
    [InlineData("0:1#10#1=1", "0:1#10#2=2,0:2#20#1=1#2=2")]
    [InlineData("0:1#10#1=1,00:1#10", "0:2#20")]
    [InlineData("0:1#10#1=1,1:-1#5,0:3#30,0:1#10#2=2", "0:2#20")]
    [InlineData("0:-2#10#1=1,0:-2#10#2=2", "0:-1#20")]
    [InlineData("0:1#10,0:10", "0:2#20")]
    public void ANewerVersionDoesNotHideEntriesThatCannotBeCompared(string first, string second)
    {
        foreach (var (one, other) in Rearrange(first, second))
        {
            Assert.False(CosmosSessionTokens.TryMerge(one, other, out var merged), $"{one} and {other}");
            Assert.Null(merged);
        }
    }

    [Theory]
    [InlineData("0:1#10#1=1,00:1#12#01=3", "0:2#20#1=2#2=2", "0:2#20#1=3#2=2")]
    [InlineData("0:1#10,0:1#10", null, "0:1#10")]
    [InlineData("0:5,00:7", "000:6", "0:7")]
    [InlineData("0:1#10#1=9", "0:2#20,0:3#5#1=4", "0:3#5#1=9")] // Version 2 does not have region 1.
    [InlineData("10:1#1,2:1#1", "1:1#1,2:2#1", "1:1#1,2:2#1,10:1#1")]
    [InlineData("4294967295:1#1,2147483648:1#1", "2147483647:1#1", "2147483647:1#1,2147483648:1#1,4294967295:1#1")]
    [InlineData("0:1#90#1=5", "0:4294967297#20#2=3", "0:4294967297#20#2=3")] // The versions share their low 32 bits.
    [InlineData("0:1#90", "0:2147483648#20", "0:2147483648#20")]
    public void TheOrderOfEntriesAndTokensDoesNotMatter(string first, string? second, string expected)
    {
        foreach (var (one, other) in Rearrange(first, second))
        {
            Assert.True(CosmosSessionTokens.TryMerge(one, other, out var merged), $"{one} and {other}");
            Assert.Equal(expected, merged);

            Assert.True(CosmosSessionTokens.TryMerge(merged, merged, out var repeated));
            Assert.Equal(expected, repeated);
        }
    }

    /// <summary>
    /// Tries every token of up to three entries for one range, in every order and with every split between the two
    /// arguments. The entries cover both formats, three versions and three sets of regions.
    /// </summary>
    [Fact]
    public void EveryOrderAgreesWithTheRulesAppliedToAllEntriesAtOnce()
    {
        ModelEntry[] entries =
        [
            new(null, 4, []),
            new(null, 6, []),
            .. from version in new long[] { 1, 2, 3 }
               from regions in new Dictionary<uint, long>[]
               {
                   [],
                   new() { [1] = 40 - (10 * version) },
                   new() { [1] = 3 + version, [2] = 9 - version },
               }
               select new ModelEntry(version, 100 - version, regions),
        ];

        var merges = 0;
        var refusals = 0;

        foreach (var a in entries)
        {
            foreach (var b in entries)
            {
                foreach (var c in entries)
                {
                    var expected = Merge([a, b, c]);
                    _ = expected is null ? refusals++ : merges++;

                    foreach (var (first, second) in new (string?, string?)[]
                    {
                        ($"0:{a},0:{b},0:{c}", null),
                        ($"0:{a},0:{b}", $"0:{c}"),
                        ($"0:{a}", $"0:{b},0:{c}"),
                        (null, $"0:{a},0:{b},0:{c}"),
                    })
                    {
                        var isMerged = CosmosSessionTokens.TryMerge(first, second, out var merged);

                        Assert.True(
                            isMerged == expected is not null && merged == expected,
                            $"{first} and {second} gave {merged ?? "no result"}, not {expected ?? "no result"}.");
                    }
                }
            }
        }

        Assert.InRange(merges, 100, 1_000);
        Assert.InRange(refusals, 100, 1_200);

        // The documented rules, with no order: groups of a version agree on the regions, the newest version decides
        // which regions there are, and each keeps its greatest LSN.
        static string? Merge(ModelEntry[] all)
        {
            if (all.Select(entry => entry.Version.HasValue).Distinct().Count() > 1
                || all.GroupBy(entry => entry.Version).Any(
                    version => version.Select(entry => string.Join(',', entry.Regions.Keys.Order())).Distinct().Count() > 1))
            {
                return null;
            }

            var newest = all.Where(entry => entry.Version == all.Max(other => other.Version)).ToArray();

            return "0:" + new ModelEntry(
                newest[0].Version,
                newest.Max(entry => entry.Lsn),
                newest[0].Regions.Keys.ToDictionary(
                    region => region,
                    region => all.Where(entry => entry.Regions.ContainsKey(region)).Max(entry => entry.Regions[region])));
        }
    }

    // Every order of the entries of each token, and both orders of the tokens.
    private static IEnumerable<(string? First, string? Second)> Rearrange(string? first, string? second)
    {
        return from one in Orders(first)
               from other in Orders(second)
               from pair in new[] { (one, other), (other, one) }
               select pair;

        static IEnumerable<string?> Orders(string? token)
        {
            return token is null
                ? new string?[] { null }
                : Permute(token.Split(',')).Select(string? (entries) => string.Join(',', entries));
        }

        static IEnumerable<string[]> Permute(string[] entries)
        {
            return entries.Length <= 1
                ? [entries]
                : entries.SelectMany((entry, index) =>
                    Permute([.. entries[..index], .. entries[(index + 1)..]]).Select(rest => (string[])[entry, .. rest]));
        }
    }

    private sealed record ModelEntry(long? Version, long Lsn, Dictionary<uint, long> Regions)
    {
        public override string ToString()
        {
            return Version is null
                ? Lsn.ToString(CultureInfo.InvariantCulture)
                : string.Create(CultureInfo.InvariantCulture, $"{Version}#{Lsn}")
                    + string.Concat(Regions.OrderBy(region => region.Key).Select(
                        region => string.Create(CultureInfo.InvariantCulture, $"#{region.Key}={region.Value}")));
        }
    }
}
