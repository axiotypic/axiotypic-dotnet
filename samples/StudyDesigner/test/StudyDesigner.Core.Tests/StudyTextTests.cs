// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

public class StudyTextTests
{
    [Theory]
    [InlineData(0.80145862336793, "80.1%")]
    [InlineData(0, "0.0%")]
    [InlineData(1, "100.0%")]
    [InlineData(0.0004, "<0.1%")]
    [InlineData(0.0005, "0.1%")]
    [InlineData(0.9994, "99.9%")]
    [InlineData(0.9996, ">99.9%")]
    public void Percent_NeverSaysThatAChanceIsCertain(double chance, string expected) =>
        Assert.Equal(expected, StudyText.Percent(chance));

    [Theory]
    [InlineData(3.4983588, "3.5")]
    [InlineData(12.3456, "12.3")]
    [InlineData(1234.56, "1,235")]
    [InlineData(0.0123456, "0.0123")]
    [InlineData(-0.88, "\u22120.88")]
    [InlineData(-0.0000000000001, "0")]
    [InlineData(0, "0")]
    public void Rounded_KeepsThreeDigits(double value, string expected) => Assert.Equal(expected, StudyText.Rounded(value));

    [Fact]
    public void RoundedPair_HasTheSameNumberOfDecimals() =>
        Assert.Equal(("\u22120.9", "10.9"), StudyText.RoundedPair(-0.88, 10.88));

    // The second level is what a number box can give for 0.05.
    [Theory]
    [InlineData(0.05, "95%")]
    [InlineData(0.05000000074505806, "95%")]
    [InlineData(0.01, "99%")]
    [InlineData(0.0025, "99.75%")]
    [InlineData(1e-6, "99.9999%")]
    public void IntervalLevel_IsOneMinusTheLevel(double level, string expected) =>
        Assert.Equal(expected, StudyText.IntervalLevel(level));

    [Fact]
    public void List_ReadsAsASentence()
    {
        Assert.Equal("50", StudyText.List([50]));
        Assert.Equal("50 and 70", StudyText.List([50, 70]));
        Assert.Equal("50, 70 and 1,000", StudyText.List([50, 70, 1000]));
    }
}
