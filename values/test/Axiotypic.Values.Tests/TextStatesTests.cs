// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values;

/// <summary>
/// Checks what each text type does with null, empty, blank, invalid and valid text, and with its default value.
/// </summary>
public sealed class TextStatesTests
{
    // How a parser and a constructor treat blank text.
    private enum Blank
    {
        Refused,
        Empty,
        Kept,
    }

    private static readonly Dictionary<string, TextType> s_types = new TextType[]
    {
        new TextType<AlphaCode>(text => new(text), Blank.Refused, Blank.Refused, "a1", "abc"),
        new TextType<AlphaNumericCode>(text => new(text), Blank.Refused, Blank.Refused, "a-1", "a1"),
        new TextType<Code>(text => new(text), Blank.Empty, Blank.Empty, new string('a', 33), "A-1"),
        new TextType<ContainsPattern>(text => ContainsPattern.Parse(text, null), Blank.Refused, Blank.Kept, "a;b", "cat*"),
        new TextType<EmailAddress>(text => new(text), Blank.Empty, Blank.Empty, "ada", "ada@example.org")
        {
            ConstructorRefusesBlankText = true,
        },
        new TextType<Etag>(text => new(text), Blank.Refused, Blank.Refused, "a b", "abc"),
        new TextType<Identifier>(Identifier.ParseInvariant, Blank.Refused, Blank.Refused, "cat_1", "cat_YTRBuEVPtNac6vF"),
        new TextType<Label>(text => new(text), Blank.Refused, Blank.Refused, "a", "A label"),
        new TextType<LikePattern>(text => new(text), Blank.Empty, Blank.Kept, new string('a', 257), "/reports/*"),
        new TextType<Tag>(text => new(text), Blank.Refused, Blank.Refused, "two words", "writing-card"),
        new TextType<UriAsciiPath>(text => new(text), Blank.Empty, Blank.Refused, "a//b", "home/page"),
        new TextType<UriSlug>(text => new(text), Blank.Empty, Blank.Refused, "a//b", "home/page"),
    }.ToDictionary(static type => type.Name);

    public static TheoryData<string> Types => [.. s_types.Keys];

    [Theory]
    [MemberData(nameof(Types))]
    public void Parsing_and_construction_treat_each_text_as_documented(string type) => s_types[type].CheckText();

    [Theory]
    [MemberData(nameof(Types))]
    public void Json_values_and_keys_treat_each_text_as_parsing_does(string type) => s_types[type].CheckJson();

    [Theory]
    [MemberData(nameof(Types))]
    public void The_default_is_written_only_if_it_can_be_read(string type) => s_types[type].CheckDefault();

    [Theory]
    [MemberData(nameof(Types))]
    public void A_nullable_value_holds_a_missing_one(string type) => s_types[type].CheckNullable();

    [Fact]
    public void Types_with_a_valid_empty_value_report_it()
    {
        Assert.True(Code.Empty.IsEmpty);
        Assert.True(new Code(" ").IsEmpty);
        Assert.False(new Code("A").IsEmpty);
        Assert.True(EmailAddress.Empty.IsEmpty);
        Assert.True(EmailAddress.Parse(" ", null).IsEmpty);
        Assert.False(new EmailAddress("ada@example.org").IsEmpty);
        Assert.True(LikePattern.Empty.IsEmpty);
        Assert.True(new LikePattern("").IsEmpty);
        Assert.False(new LikePattern(" ").IsEmpty);
    }

    [Fact]
    public void Types_without_a_valid_empty_value_report_whether_they_hold_one()
    {
        Assert.False(default(AlphaCode).IsInitialized);
        Assert.True(new AlphaCode("a").IsInitialized);
        Assert.False(default(AlphaNumericCode).IsInitialized);
        Assert.True(new AlphaNumericCode("1").IsInitialized);
        Assert.False(default(ContainsPattern).IsInitialized);
        Assert.True(ContainsPattern.Parse(" ", null).IsInitialized);
        Assert.False(default(Etag).IsInitialized);
        Assert.True(new Etag("a").IsInitialized);
        Assert.False(Identifier.Empty.IsInitialized);
        Assert.True(Identifier.New().IsInitialized);
        Assert.False(Label.Empty.IsInitialized);
        Assert.True(new Label("ab").IsInitialized);
        Assert.False(Tag.Empty.IsInitialized);
        Assert.True(new Tag("ab").IsInitialized);
    }

    private abstract class TextType
    {
        public abstract string Name { get; }

        public abstract void CheckText();

        public abstract void CheckJson();

        public abstract void CheckDefault();

        public abstract void CheckNullable();
    }

    private sealed class TextType<T>(Func<string, T> create, Blank empty, Blank whitespace, string invalid, string valid) : TextType
        where T : struct, ISpanParsable<T>
    {
        public bool ConstructorRefusesBlankText { get; init; }

        public override string Name => typeof(T).Name;

        public override void CheckText()
        {
            Assert.False(TryParseString<T>(null, out var result));
            Assert.Equal(default, result);

            Check("", empty);
            Check("  ", whitespace);
            Check(invalid, Blank.Refused);
            Check(valid, Blank.Kept);
        }

        private void Check(string text, Blank expected)
        {
            Assert.Equal(expected != Blank.Refused, T.TryParse(text, CultureInfo.InvariantCulture, out var result));
            Assert.Equal(expected == Blank.Kept ? text : "", result.ToString());
            Assert.Equal(expected != Blank.Refused, TryParseString<T>(text, out var fromString));
            Assert.Equal(result, fromString);

            if (expected == Blank.Refused || (ConstructorRefusesBlankText && string.IsNullOrWhiteSpace(text)))
            {
                var exception = Record.Exception(() => create(text));
                Assert.True(exception is ArgumentException or FormatException, $"'{text}' gave {exception}");
            }
            else
            {
                Assert.Equal(result, create(text));
            }
        }

        // With ISpanParsable in scope, the compiler would turn the string into a span.
        private static bool TryParseString<TParsable>(string? text, out TParsable result) where TParsable : struct, IParsable<TParsable>
        {
            return TParsable.TryParse(text, CultureInfo.InvariantCulture, out result);
        }

        public override void CheckJson()
        {
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<T>("null"));

            foreach (var (text, expected) in new[] { ("", empty), ("  ", whitespace), (invalid, Blank.Refused), (valid, Blank.Kept) })
            {
                var json = JsonSerializer.Serialize(text);
                var keyed = $$"""{{{json}}:1}""";

                if (expected == Blank.Refused)
                {
                    _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<T>(json));
                    _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<T, int>>(keyed));
                    continue;
                }

                var value = JsonSerializer.Deserialize<T>(json);
                Assert.Equal(expected == Blank.Kept ? text : "", value.ToString());
                Assert.Equal(value, Assert.Single(JsonSerializer.Deserialize<Dictionary<T, int>>(keyed)!).Key);
                AssertReadsBack(value);
            }
        }

        public override void CheckDefault()
        {
            if (empty == Blank.Empty)
            {
                Assert.Equal("\"\"", JsonSerializer.Serialize(default(T)));
                AssertReadsBack(default);
                return;
            }

            var exception = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(default(T)));
            Assert.Contains(Name, exception.Message, StringComparison.Ordinal);
            _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(new Dictionary<T, int> { [default] = 1 }));
            _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize<T?>(default(T)));
        }

        public override void CheckNullable()
        {
            Assert.Equal("null", JsonSerializer.Serialize<T?>(null));
            Assert.Null(JsonSerializer.Deserialize<T?>("null"));
            Assert.Equal(create(valid), JsonSerializer.Deserialize<T?>(JsonSerializer.Serialize<T?>(create(valid))));
        }

        private static void AssertReadsBack(T value)
        {
            Assert.Equal(value, JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value)));

            var keyed = new Dictionary<T, int> { [value] = 1 };
            Assert.Equal(keyed, JsonSerializer.Deserialize<Dictionary<T, int>>(JsonSerializer.Serialize(keyed)));
        }
    }
}
