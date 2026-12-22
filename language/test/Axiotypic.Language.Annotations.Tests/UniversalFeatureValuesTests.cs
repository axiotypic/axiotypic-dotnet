// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

public sealed class UniversalFeatureValuesTests
{
    // Regression guards for copy-paste bugs where several feature values were
    // initialised with the wrong Universal Dependencies code.
    [Fact]
    public void TenseFuture_uses_Fut_code()
    {
        Assert.Equal((AlphaNumericCode)"Fut", UniversalFeatureValues.TenseFuture);
    }

    [Fact]
    public void MoodImperative_uses_Imp_code()
    {
        Assert.Equal((AlphaNumericCode)"Imp", UniversalFeatureValues.MoodImperative);
    }

    [Fact]
    public void MoodPotential_uses_Pot_code()
    {
        Assert.Equal((AlphaNumericCode)"Pot", UniversalFeatureValues.MoodPotential);
    }

    [Fact]
    public void Tense_values_are_distinct()
    {
        var values = new[]
        {
            UniversalFeatureValues.TensePresent,
            UniversalFeatureValues.TenseFuture,
            UniversalFeatureValues.TensePast,
            UniversalFeatureValues.TenseImperfect,
            UniversalFeatureValues.TensePluperfect,
        };

        Assert.Equal(values.Length, values.Distinct().Count());
    }

    [Fact]
    public void Mood_values_are_distinct()
    {
        var values = new[]
        {
            UniversalFeatureValues.MoodIndicative,
            UniversalFeatureValues.MoodImperative,
            UniversalFeatureValues.MoodConditional,
            UniversalFeatureValues.MoodPotential,
            UniversalFeatureValues.MoodSubjunctive,
        };

        Assert.Equal(values.Length, values.Distinct().Count());
    }
}
