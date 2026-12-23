// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Tests;

/// <summary>
/// Compares the Unicode package with the official files of Unicode 18, for all 1,112,064 scalar values.
/// </summary>
public class UnicodeDataTests
{
    [Fact]
    public void EveryUnicodeFileHasItsRecordedHash()
    {
        var recorded = File.ReadLines(Path.Combine(UnicodeDataFile.Folder, "PROVENANCE.txt"))
            .Select(line => line.Split("  "))
            .Where(fields => fields.Length == 2 && fields[0].Length == 64)
            .ToDictionary(fields => fields[1], fields => fields[0]);
        var present = Directory.EnumerateFiles(UnicodeDataFile.Folder, "*", SearchOption.AllDirectories)
            .ToDictionary(
                path => Path.GetRelativePath(UnicodeDataFile.Folder, path).Replace('\\', '/'),
                path => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))));

        Assert.True(present.Remove("PROVENANCE.txt"));
        Assert.Equal(10, recorded.Count);
        Assert.Equal(recorded.OrderBy(file => file.Key), present.OrderBy(file => file.Key));
    }

    [Fact]
    public void CombiningClassMatchesUnicodeForEveryCharacter()
    {
        var expected = UnicodeDataFile.ReadProperty("extracted/DerivedCombiningClass.txt", "0");

        AssertEveryScalar(
            scalar => byte.Parse(expected[scalar], CultureInfo.InvariantCulture), UnicodeLookup.GetCombiningClass);
    }

    [Fact]
    public void JoiningTypeMatchesUnicodeForEveryCharacter()
    {
        var names = new Dictionary<string, JoiningType>
        {
            ["U"] = JoiningType.NonJoining,
            ["T"] = JoiningType.Transparent,
            ["D"] = JoiningType.DualJoining,
            ["R"] = JoiningType.RightJoining,
            ["L"] = JoiningType.LeftJoining,
            ["C"] = JoiningType.JoinCausing,
        };
        var expected = UnicodeDataFile.ReadProperty("extracted/DerivedJoiningType.txt", "U");

        AssertEveryScalar(scalar => names[expected[scalar]], UnicodeLookup.GetJoiningType);
    }

    [Fact]
    public void MirrorMatchesUnicodeForEveryCharacter()
    {
        var expected = UnicodeDataFile.ReadProperty("BidiMirroring.txt", "");

        AssertEveryScalar(
            scalar => expected[scalar].Length == 0
                ? scalar
                : uint.Parse(expected[scalar], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            UnicodeLookup.GetMirror);
    }

    [Fact]
    public void MarksMatchUnicodeForEveryCharacter()
    {
        var expected = UnicodeDataFile.ReadProperty("extracted/DerivedGeneralCategory.txt", "Cn");

        AssertEveryScalar(scalar => expected[scalar] is "Mn" or "Mc" or "Me", UnicodeLookup.IsMark);
    }

    private static void AssertEveryScalar<T>(Func<uint, T> expected, Func<uint, T> actual)
    {
        var count = 0;
        List<string> differences = [];
        foreach (var scalar in UnicodeDataFile.Scalars)
        {
            count++;
            var (wanted, found) = (expected(scalar), actual(scalar));
            if (!EqualityComparer<T>.Default.Equals(wanted, found))
            {
                differences.Add($"U+{scalar:X4}: expected {wanted}, found {found}");
            }
        }

        Assert.Equal(1_112_064, count);
        Assert.Empty(differences);
    }
}
