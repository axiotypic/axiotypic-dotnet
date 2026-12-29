// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Language.Annotations;

public class ParseErrorTests
{
    [Fact]
    public void AFieldErrorIdentifiesTheColumnWithoutRepeatingALongValue()
    {
        var form = new string('a', 4096);
        var row = $"1\t{form}\t_\tX\t_\t_\t0\troot\t_\t_";

        var error = Assert.Throws<FormatException>(() => Sentence.FromConllu(row));
        Assert.Equal("Line 1: FORM is not valid.", error.Message);
    }

    [Theory]
    [InlineData("X\0")]
    [InlineData("X\u001B")]
    [InlineData("X\u0085")]
    [InlineData("X\u2028")]
    [InlineData("X\u2029")]
    [InlineData("X\u202E")]
    [InlineData("X\u2066")]
    [InlineData("X\U000E0001")]
    public void AFieldErrorOmitsControlAndFormatCharactersAndLineSeparators(string pos)
    {
        var row = $"1\ta\t_\t{pos}\t_\t_\t0\troot\t_\t_";

        var error = Assert.Throws<FormatException>(() => Token.ParseInvariant(row));
        Assert.Equal("Cannot parse Token. Line 1: UPOS is not valid.", error.Message);
    }

    [Fact]
    public void StandaloneParsersDoNotRepeatInputInErrors()
    {
        Check<TokenIndex>();
        Check<AttributeValue>();
        Check<WordFeature>();
        Check<WordFeatureCollection>();
        Check<ReadOnlyWordFeatureCollection>();
        Check<ReadOnlyWordFeatureValueCollection>();
        Check<ReadOnlyAttributeValueCollection>();

        static void Check<T>() where T : ISpanParsable<T>
        {
            const string Input = "=value\nline";
            var error = Assert.Throws<FormatException>(() => T.Parse(Input.AsSpan(), CultureInfo.InvariantCulture));
            Assert.DoesNotContain(Input, error.Message, StringComparison.Ordinal);
        }
    }
}
