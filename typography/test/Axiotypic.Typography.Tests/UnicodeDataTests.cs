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

    [Fact]
    public void DecompositionMatchesUnicodeForEveryCharacter()
    {
        // The file lists every character that any normalization form changes, and a few of them twice.
        var expected = UnicodeDataFile.ReadLines("NormalizationTest.txt")
            .Where(fields => fields.Length > 4 && fields[0].Split(' ').Length == 1)
            .DistinctBy(fields => fields[0])
            .ToDictionary(fields => UnicodeDataFile.ParseText(fields[0]), fields => UnicodeDataFile.ParseText(fields[2]));
        Assert.True(expected.Count > 17_000);

        AssertEveryScalar(
            scalar =>
            {
                var text = char.ConvertFromUtf32((int)scalar);
                return expected.GetValueOrDefault(text, text);
            },
            scalar =>
            {
                Span<uint> parts = stackalloc uint[UnicodeLookup.MaxParts];
                return string.Concat(
                    parts[..UnicodeLookup.Decompose(scalar, parts)].ToArray().Select(part => char.ConvertFromUtf32((int)part)));
            });
    }

    [Fact]
    public void NoCharacterCombinesAcrossAnInvisibleOne()
    {
        // This lets the two sides of an invisible character have forms that do not depend on each other.
        var parts = UnicodeDataFile.ReadLines("NormalizationTest.txt")
            .Where(fields => fields.Length > 4 && fields[0].Split(' ').Length == 1 && fields[0] != fields[2])
            .SelectMany(fields => UnicodeDataFile.ParseText(fields[2]).EnumerateRunes())
            .Select(part => (uint)part.Value)
            .ToHashSet();
        var invisible = UnicodeDataFile.Scalars.Where(UnicodeLookup.IsDefaultIgnorable).ToArray();

        Assert.Contains(0x200Cu, invisible);
        Assert.All(invisible, scalar =>
        {
            Assert.Equal(0, UnicodeLookup.GetCombiningClass(scalar));
            Assert.DoesNotContain(scalar, parts);
        });
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ScriptMatchesUnicodeForEveryCharacter()
    {
        var codes = UnicodeDataFile.ReadLines("PropertyValueAliases.txt")
            .Where(fields => fields[0] == "sc")
            .ToDictionary(fields => fields[2], fields => fields[1]);
        var expected = UnicodeDataFile.ReadProperty("Scripts.txt", "Unknown");
        var extensions = UnicodeDataFile.ReadProperty("ScriptExtensions.txt", "");

        // A shared character that stands alone has a script only if no other script uses it.
        AssertEveryScalar(
            scalar => expected[scalar] is not ("Common" or "Inherited") ? codes[expected[scalar]]
                : extensions[scalar].Length > 0 && extensions[scalar].Split(' ').Length == 1 ? extensions[scalar]
                : "Zyyy",
            scalar => Assert.Single(UnicodeLookup.SplitScripts(char.ConvertFromUtf32((int)scalar))).Script);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ACharacterStaysInARunOnlyIfItsScriptAllows()
    {
        var scripts = UnicodeDataFile.ReadProperty("Scripts.txt", "Unknown");
        var extensions = UnicodeDataFile.ReadProperty("ScriptExtensions.txt", "");

        // A character in the same grapheme, such as a mark, stays with its letter whatever its script.
        AssertEveryScalar(
            scalar => UnicodeLookup.GetGraphemeLength(AfterLatin(scalar)) > 1
                || (extensions[scalar].Length > 0
                    ? extensions[scalar].Split(' ').Contains("Latn")
                    : scripts[scalar] is "Latin" or "Common" or "Inherited"),
            scalar => UnicodeLookup.SplitScripts(AfterLatin(scalar)).Count == 1);

        static string AfterLatin(uint scalar)
        {
            return "a" + char.ConvertFromUtf32((int)scalar);
        }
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
