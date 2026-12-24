// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Reflection;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.SessionTokens.Tests;

/// <summary>
/// Compares the merge rules with the SDK's own, which are internal. If a new SDK version moves or changes them,
/// these tests fail, and the rules need another look before the version is taken.
/// </summary>
public sealed class SdkMergeRulesTests
{
    private const int Seed = 20261224;

    [Fact]
    public void EntriesMergeAsTheSdkMergesThem()
    {
        Assert.SkipWhen(
            Environment.GetEnvironmentVariable("AZURE_COSMOS_SESSION_TOKEN_FALSE_PROGRESS_MERGE_DISABLED") is not null,
            "This variable changes the SDK's rules.");

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.
        var random = new Random(Seed);
        var merges = 0;
        var refusals = 0;

        for (var i = 0; i < 20_000; i++)
        {
            var first = CreateEntry(random);
            var second = CreateEntry(random);
            var expected = SdkSessionToken.Merge(first, second);

            var isMerged = CosmosSessionTokens.TryMerge($"0:{first}", $"0:{second}", out var merged);

            Assert.True(
                expected is null ? !isMerged : merged == $"0:{expected}",
                $"{first} and {second} gave {merged ?? "no result"}, but the SDK gives {expected ?? "no result"}.");

            _ = expected is null ? refusals++ : merges++;
        }
#pragma warning restore CA5394

        // Both outcomes have to be common for the comparison to mean anything.
        Assert.InRange(merges, 5_000, 15_000);
        Assert.InRange(refusals, 5_000, 15_000);
    }

    [Theory]
    [InlineData("future#x")]
    [InlineData("+1#10")]
    [InlineData("1#+10")]
    [InlineData(" 1#10")]
    [InlineData("1#10\0")]
    [InlineData("1#10#1")]
    [InlineData("1#10#1=")]
    public void AnEntryThatTheSdkCannotReadIsRefused(string entry)
    {
        Assert.False(SdkSessionToken.CanRead(entry));
        Assert.False(CosmosSessionTokens.TryMerge($"0:{entry}", null, out _));
    }

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.
    private static string CreateEntry(Random random)
    {
        if (random.Next(10) == 0)
        {
            return random.Next(50).ToString(CultureInfo.InvariantCulture);
        }

        // Few versions and regions, so that entries often have the same ones.
        int[] regions = [1, 2, 3];
        random.Shuffle(regions);

        return string.Join(
            '#',
            [
                random.Next(1, 4).ToString(CultureInfo.InvariantCulture),
                random.Next(50).ToString(CultureInfo.InvariantCulture),
                .. regions.Take(random.Next(4)).Select(
                    region => string.Create(CultureInfo.InvariantCulture, $"{region}={random.Next(50)}")),
            ]);
    }
#pragma warning restore CA5394

    private static class SdkSessionToken
    {
        private static readonly Assembly s_assembly = Assembly.Load(
            typeof(CosmosClient).Assembly.GetReferencedAssemblies()
                .Single(name => name.Name == "Microsoft.Azure.Cosmos.Direct"));

        private static readonly Type s_interface = s_assembly.GetType(
            "Microsoft.Azure.Documents.ISessionToken", throwOnError: true)!;

        private static readonly MethodInfo s_merge = s_interface.GetMethod("Merge")!;
        private static readonly MethodInfo s_convertToString = s_interface.GetMethod("ConvertToString")!;

        private static readonly MethodInfo s_tryParse = s_assembly
            .GetType("Microsoft.Azure.Documents.SessionTokenHelper", throwOnError: true)!
            .GetMethod("TryParseSessionToken", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;

        public static bool CanRead(string entry)
        {
            return Parse(entry) is not null;
        }

        /// <summary>
        /// Returns the merged entry with its regions in numerical order, or null if the SDK throws.
        /// </summary>
        public static string? Merge(string first, string second)
        {
            object? merged;

            try
            {
                merged = s_merge.Invoke(Parse(first), [Parse(second)]);
            }
            catch (TargetInvocationException)
            {
                return null;
            }

            var parts = ((string)s_convertToString.Invoke(merged, null)!).Split('#');

            return string.Join('#', parts.Take(2).Concat(parts.Skip(2).Order(StringComparer.Ordinal)));
        }

        private static object? Parse(string entry)
        {
            object?[] arguments = [entry, null];
            return (bool)s_tryParse.Invoke(null, arguments)! ? arguments[1] : null;
        }
    }
}
