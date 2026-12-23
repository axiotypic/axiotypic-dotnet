// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

public class SemanticVersionTests
{
    [Fact]
    public void OrdersVersionsAsSemanticVersioningDoes()
    {
        // Section 11 of Semantic Versioning 2.0.0 gives the middle of this list as its example.
        string[] ascending =
        [
            "0.9.10", "0.10.0", "1.0.0-2", "1.0.0-11", "1.0.0-99999999999", "1.0.0-alpha", "1.0.0-alpha.1",
            "1.0.0-alpha.beta", "1.0.0-beta", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-rc.1", "1.0.0", "1.0.1", "2.0.0-rc.1",
        ];
        var versions = ascending.Select(SemanticVersion.Parse).ToList();

        for (var i = 0; i < versions.Count; i++)
        {
            for (var j = 0; j < versions.Count; j++)
            {
                Assert.Equal(i.CompareTo(j), Math.Sign(versions[i].CompareTo(versions[j])));
            }
        }
    }

    [Theory]
    [InlineData("1.2.3")]
    [InlineData("1.2.3-preview.10")]
    public void WritesTheTextThatItRead(string text)
    {
        Assert.Equal(text, SemanticVersion.Parse(text).ToString());
    }

    [Theory]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("v1.2.3")]
    [InlineData("1.2.3+build")]
    [InlineData("1.2.3-01")]
    [InlineData("1.2.3-a..b")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3\n")]
    [InlineData("99999999999.0.0")]
    public void RejectsOtherText(string text)
    {
        Assert.False(SemanticVersion.TryParse(text, out _));
    }
}
