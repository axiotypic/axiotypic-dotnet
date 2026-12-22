// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.RegularExpressions;
using Axiotypic.Values.Primitives;

namespace Axiotypic.Values;

/// <summary>
/// Compares the span validators with the same rules written as regular expressions, for every short string of a small
/// alphabet.
/// </summary>
public class ValidationRuleTests
{
    private const string Slug = "[a-z0-9-]+(/[a-z0-9-]+)*";

    // Each kind of character that a rule treats differently. U+0161 has the low byte of "a".
    private const string Alphabet = "aZ0-/.:\u0161";

    private const int MaxLength = 5;

    [Fact]
    public void Validators_accept_exactly_the_documented_values()
    {
        var slug = new Regex($@"\A({Slug})?\z");
        var slugWithOuterSlashes = new Regex($@"\A(/?{Slug}/?|/?)\z");
        var path = new Regex(@"\A((?!\.{1,2}(/|\z))[A-Za-z0-9._~-]+(/(?!\.{1,2}(/|\z))[A-Za-z0-9._~-]+)*)?\z");
        var tag = new Regex(@"\A[A-Za-z0-9][A-Za-z0-9:/()-]*[A-Za-z0-9]\z");

        foreach (var text in Strings())
        {
            Check(slug, UriSlug.IsValidValue(text));
            Check(slugWithOuterSlashes, UriSlug.IsValidValue(text, true));
            Check(path, UriAsciiPath.IsValidValue(text));
            Check(tag, Tag.IsValidTag(text));

            if (AsciiString.TryParse(text, null, out var ascii))
            {
                Check(slug, UriSlug.IsValidValue(ascii));
                Check(slugWithOuterSlashes, UriSlug.IsValidValue(ascii.AsSpan(), true));
                Check(path, UriAsciiPath.IsValidValue(ascii));
                Check(tag, Tag.IsValidValue(ascii));
            }

            void Check(Regex rule, bool actual)
            {
                Assert.True(rule.IsMatch(text) == actual, $"'{text}' with {rule}: {actual}");
            }
        }
    }

    [Fact]
    public void Validators_accept_the_maximum_length_only()
    {
        Assert.True(UriSlug.IsValidValue(new string('a', UriSlug.MaxLength)));
        Assert.False(UriSlug.IsValidValue(new string('a', UriSlug.MaxLength + 1)));
        Assert.True(UriAsciiPath.IsValidValue(new string('a', UriAsciiPath.MaxLength)));
        Assert.False(UriAsciiPath.IsValidValue(new string('a', UriAsciiPath.MaxLength + 1)));
        Assert.True(Tag.IsValidTag(new string('a', Tag.MaxLength)));
        Assert.False(Tag.IsValidTag(new string('a', Tag.MaxLength + 1)));
    }

    private static IEnumerable<string> Strings()
    {
        IEnumerable<string> strings = [""];
        for (var length = 0; length <= MaxLength; length++)
        {
            foreach (var text in strings)
            {
                yield return text;
            }

            strings = strings.SelectMany(text => Alphabet.Select(character => text + character));
        }
    }
}
