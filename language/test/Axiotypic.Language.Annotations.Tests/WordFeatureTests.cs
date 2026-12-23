// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

public class WordFeatureTests
{
    [Theory]
    [InlineData("Voice=Pass", "Voice", "Pass")]
    [InlineData("Gender=Masc", "Gender", "Masc")]
    [InlineData("Number=Sing", "Number", "Sing")]
    public void ParseNameAndValue(string feature, string name, string value)
    {
        var f = WordFeature.ParseInvariant(feature);
        Assert.Equal(name, f.Name.ToString());
        Assert.Equal(value, f.FirstValue.ToString());
    }

    [Theory]
    [InlineData("Case=Acc,Dat", "Case", "Acc", "Dat")]
    public void ParseNameAndValues(string feature, string name, string value0, string value1)
    {
        var f = WordFeature.ParseInvariant(feature);
        Assert.Equal(name, f.Name.ToString());
        Assert.Equal(value0, f.FirstValue.ToString());
        Assert.Equal(value0, f.Values[0].ToString());
        Assert.Equal(value1, f.Values[1].ToString());
    }

    [Fact]
    public void ParseNameAndValues_WithMoreThanSixteenValues()
    {
        const string feature = "Long=A,B,C,D,E,F,G,H,I,J,K,L,M,N,O,P,Q";

        var f = WordFeature.ParseInvariant(feature);

        Assert.Equal(17, f.Values.Count);
        Assert.Equal(feature, f.ToString());
        Assert.Equal($"\"{feature}\"", System.Text.Json.JsonSerializer.Serialize(f));
    }

    [Theory]
    [InlineData("Voice=Pass")]
    [InlineData("Gender=Masc")]
    [InlineData("Number=Sing")]
    public void ParseAndFormat(string feature)
    {
        var f = WordFeature.ParseInvariant(feature);
        var s = f.ToString();
        Assert.Equal(feature, s);
        Assert.Null(f.Layer);
    }

    // Layered features, as UD German treebanks annotate possessive determiners: "meiner" states
    // both its own number and its possessor's.
    [Theory]
    [InlineData("Number[psor]=Sing", "Number", "psor", "Sing")]
    [InlineData("Gender[psor]=Fem,Masc", "Gender", "psor", "Fem")]
    [InlineData("Person[abs]=3", "Person", "abs", "3")]
    public void ParseAndFormat_LayeredFeature(string feature, string name, string layer, string value)
    {
        var f = WordFeature.ParseInvariant(feature);

        Assert.Equal(name, f.Name.ToString());
        Assert.Equal(layer, f.Layer?.ToString());
        Assert.Equal(value, f.FirstValue.ToString());
        Assert.Equal(feature, f.ToString());
        Assert.Equal($"\"{feature}\"", System.Text.Json.JsonSerializer.Serialize(f));
    }

    [Fact]
    public void LayeredFeature_IsDistinctFromTheUnlayeredFeatureOfTheSameName()
    {
        var own = WordFeature.ParseInvariant("Number=Sing");
        var possessor = WordFeature.ParseInvariant("Number[psor]=Sing");

        Assert.NotEqual(own, possessor);
        Assert.NotEqual(own.GetRepeatableHashCode(), possessor.GetRepeatableHashCode());

        // The layer must not hash as if it were the first value.
        Assert.NotEqual(
            WordFeature.ParseInvariant("Number=psor,Sing").GetRepeatableHashCode(), possessor.GetRepeatableHashCode());
        Assert.Equal(possessor, WordFeature.ParseInvariant("Number[psor]=Sing"));
    }

    [Theory]
    [InlineData("Number[]=Sing")]
    [InlineData("Number[psor=Sing")]
    [InlineData("Numberpsor]=Sing")]
    [InlineData("[psor]=Sing")]
    [InlineData("Number[ps-or]=Sing")]
    [InlineData("Number[psor][abs]=Sing")]
    public void TryParse_MalformedLayer_ReturnsFalse(string feature)
    {
        Assert.False(WordFeature.TryParse(feature, CultureInfo.InvariantCulture, out _));
    }

    [Theory]
    [InlineData("Case=Acc", "Case=Acc")]
    [InlineData("Case= Acc ", "Case=Acc")]
    [InlineData("Case= Acc , Dat ", "Case=Acc,Dat")]
    [InlineData("Case=Acc,", "Case=Acc")]
    [InlineData("Case=,Acc,,Dat", "Case=Acc,Dat")]
    public void TryParse_SkipsSpacesAroundValuesAndEmptyValues(string text, string expected)
    {
        Assert.True(WordFeature.TryParse(text, CultureInfo.InvariantCulture, out var feature));
        Assert.Equal(expected, feature.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Case")]
    [InlineData("Case=")]
    [InlineData("Case= ")]
    [InlineData("Case=,")]
    [InlineData("=Acc")]
    [InlineData("Case=A c")]
    [InlineData("Case=Acc,D t")]
    [InlineData("Case=Acc=Dat")]
    public void TryParse_WithoutANameOrAValidValue_ReturnsFalse(string text)
    {
        Assert.False(WordFeature.TryParse(text, CultureInfo.InvariantCulture, out _));
    }

    [Fact]
    public void Constructor_WithoutValues_NamesTheParameter()
    {
        var name = WordFeature.ParseInvariant("Number=Sing").Name;
        Assert.Throws<ArgumentException>("values", () => new WordFeature(name, null, []));
    }

    [Fact]
    public void Constructor_WithAnEmptyPart_NamesTheParameter()
    {
        var code = new AlphaNumericCode("Case");
        AlphaNumericCode[] values = [code];

        Assert.Throws<ArgumentException>("name", () => new WordFeature(default, values));
        Assert.Throws<ArgumentException>("layer", () => new WordFeature(code, default(AlphaNumericCode), values));
        Assert.Throws<ArgumentException>("values", () => new WordFeature(code, [code, default]));
    }
}
