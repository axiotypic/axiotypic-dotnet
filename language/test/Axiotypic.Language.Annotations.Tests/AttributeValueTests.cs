// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Language.Annotations;

public class AttributeValueTests
{
    [Theory]
    [InlineData("CorrectForm=are", "CorrectForm", "are")]
    [InlineData("SpaceAfter=No", "SpaceAfter", "No")]
    [InlineData("Entity=(1-place-Tulsa)", "Entity", "(1-place-Tulsa)")]
    public void ParseNameAndValue(string feature, string name, string value)
    {
        var f = AttributeValue.ParseInvariant(feature);
        Assert.Equal(name, f.Name.ToString());
        Assert.Equal(value, f.Value.ToString());
    }

    [Theory]
    [InlineData("Case=Acc,Dat", "Case", "Acc", "Dat")]
    public void ParseNameAndValues(string feature, string name, string value0, string value1)
    {
        var f = AttributeValue.ParseInvariant(feature);
        Assert.Equal(name, f.Name.ToString());
        Assert.Equal(value0, f.Value.ToString());
        Assert.Equal(value0, f.Values[0].ToString());
        Assert.Equal(value1, f.Values[1].ToString());
    }

    [Theory]
    [InlineData("CorrectForm=,", 2)]
    [InlineData("CorrectForm=a,,b", 3)]
    [InlineData("CorrectForm=,,word,", 4)]
    [InlineData("CorrectForm= a , b ,  ", 3)]
    public void KeepsEmptySegmentsAndWhitespace(string field, int count)
    {
        var value = AttributeValue.ParseInvariant(field);
        Assert.Equal(count, value.Values.Count);
        Assert.Equal(field, value.ToString());
        AssertJson.Roundtrip(value);

        var row = "1\tword\tword\tNOUN\t_\t_\t0\troot\t_\t" + field;
        var sentence = Sentence.FromConllu(row + "\r\n");
        Assert.Equal(row, Assert.Single(sentence.Tokens).ToString());
    }

    [Fact]
    public void ParseNameAndValues_WithMoreThanSixteenValues()
    {
        const string feature = "Long=A,B,C,D,E,F,G,H,I,J,K,L,M,N,O,P,Q";

        var f = AttributeValue.ParseInvariant(feature);

        Assert.Equal(17, f.Values.Count);
        Assert.Equal(feature, f.ToString());
        Assert.Equal($"\"{feature}\"", System.Text.Json.JsonSerializer.Serialize(f));
    }

    [Theory]
    [InlineData("LGloss=(něco_stojí_peníze)")]
    [InlineData("Lang=en")]
    [InlineData("Entity=(1-place-Tulsa)")]
    [InlineData("LNumValue=1000000000")]
    public void ParseAndFormat(string feature)
    {
        var f = AttributeValue.ParseInvariant(feature);
        var s = f.ToString();
        Assert.Equal(feature, s);
    }

    [Theory]
    [InlineData("Exponence[Gender]=Inherent")]
    [InlineData("start_char=0")]
    [InlineData("Übersetzung=Haus")]
    [InlineData("Gloss=")]
    [InlineData("Compound")]
    [InlineData("Checked by=A. N. Other")]
    [InlineData("_=x")]
    public void AnyNameWithOrWithoutAValueRoundTrips(string field)
    {
        var value = AttributeValue.ParseInvariant(field);
        Assert.Equal(field, value.ToString());
        AssertJson.Roundtrip(value);

        var row = $"1\tword\tword\tNOUN\t_\t_\t0\troot\t_\tSpaceAfter=No|{field}|LId=word-1";
        var token = Assert.Single(Sentence.FromConllu(row).Tokens);
        Assert.Equal(3, token.Attributes.Count);
        Assert.Equal(row, token.ToString());
    }

    [Fact]
    public void AFlagHasNoValuesAndDiffersFromAnEmptyValue()
    {
        var flag = AttributeValue.ParseInvariant("Gloss");
        Assert.Empty(flag.Values);
        Assert.True(flag.Value.IsEmpty);

        var emptyValue = AttributeValue.ParseInvariant("Gloss=");
        Assert.True(Assert.Single(emptyValue.Values).IsEmpty);

        Assert.NotEqual(flag, emptyValue);
        Assert.NotEqual(flag.GetRepeatableHashCode(), emptyValue.GetRepeatableHashCode());
    }

    [Fact]
    public void WhiteSpaceBeforeANameIsIgnored()
    {
        Assert.Equal(AttributeValue.ParseInvariant("Gloss=a "), AttributeValue.ParseInvariant(" Gloss=a "));
        Assert.Equal("Gloss=a", JsonSerializer.Deserialize<AttributeValue>("\" Gloss=a\"")!.ToString());
        Assert.Equal("Gloss ", AttributeValue.ParseInvariant("Gloss =a").Name.ToString());
    }

    [Theory]
    [InlineData(" ")]
    [InlineData(" =x")]
    [InlineData(" _")]
    [InlineData("")]
    [InlineData("=x")]
    [InlineData("_")]
    [InlineData("a|b")]
    [InlineData("a=b|c")]
    [InlineData("a=b\tc")]
    [InlineData("a\tb=c")]
    [InlineData("a=b\nc")]
    [InlineData("a=b\rc")]
    public void TryParseRefusesTextThatIsNotOneMiscItem(string field)
    {
        Assert.False(AttributeValue.TryParse(field, CultureInfo.InvariantCulture, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a=b")]
    [InlineData("a|b")]
    [InlineData("a\tb")]
    [InlineData("a\nb")]
    [InlineData("a\rb")]
    [InlineData(" ")]
    [InlineData(" a")]
    [InlineData("\u3000a")]
    public void ConstructorRefusesANameThatCannotBeReadBack(string name)
    {
        var exception = Assert.Throws<ArgumentException>(() => new AttributeValue(name, ["x"]));
        Assert.Equal("name", exception.ParamName);
    }

    [Theory]
    [InlineData("a|b")]
    [InlineData("a\tb")]
    [InlineData("a\nb")]
    [InlineData("a\rb")]
    public void ConstructorRefusesAValueThatWouldEndTheAttribute(string value)
    {
        var exception = Assert.Throws<ArgumentException>(() => new AttributeValue("Gloss", ["x", value]));
        Assert.Equal("values", exception.ParamName);
    }

    // CoNLL-U writes an empty column as "_".
    [Fact]
    public void ConstructorRefusesAnUnderscoreFlag()
    {
        var exception = Assert.Throws<ArgumentException>(() => new AttributeValue("_", []));
        Assert.Equal("values", exception.ParamName);
    }

    [Fact]
    public void NamesAreCaseSensitive()
    {
        var attributes = ReadOnlyAttributeValueCollection.ParseInvariant("Gloss=a|gloss=b");
        Assert.Equal("a", attributes["Gloss"].Value.ToString());
        Assert.Equal("b", attributes["gloss"].Value.ToString());
    }
}
