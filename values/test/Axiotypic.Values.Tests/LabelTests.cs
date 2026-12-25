// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

public class LabelTests
{
    [Theory]
    [InlineData("a", false)]
    [InlineData("a ", false)]
    [InlineData(" a", false)]
    [InlineData("ab", true)]
    [InlineData("a   b", true)]
    public void CharacterAndStringValidationAgree(string text, bool valid)
    {
        Assert.Equal(valid, Label.IsValidLabel(text));
        Assert.Equal(valid, Label.TryParse(text, null, out var label));
        if (valid)
        {
            Assert.Equal(label, new Label(text.AsSpan()));
        }
        else
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Label(text.AsSpan()));
        }
    }

    [Fact]
    public void Parse_WithEmptySpan_ShouldThrowFormatException()
    {
        // Act
        static void Act()
        {
            _ = Label.Parse([], null);
        }

        // Assert
        _ = Assert.Throws<FormatException>(Act);
    }

    [Fact]
    public void Parse_WithEmptyString_ShouldThrowFormatException()
    {
        // Assert
        _ = Assert.Throws<FormatException>(Act);

        // Act
        static void Act()
        {
            _ = Label.Parse(string.Empty, CultureInfo.InvariantCulture);
        }
    }

    [Fact]
    public void Parse_WithNullString_ShouldThrowArgumentNull()
    {
        _ = Assert.Throws<ArgumentNullException>(static () => _ = Label.Parse(null!, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void TryParse_WithEmptySpan_ShouldReturnFalseAndDefaultResult()
    {
        // Act
        var success = Label.TryParse([], null, out var result);

        // Assert
        Assert.False(success);
        Assert.Equal(Label.Empty, result);
    }

    [Fact]
    public void TryParse_WithNullString_ShouldReturnFalseAndDefaultResult()
    {
        // Act
        var success = Label.TryParse(null, out var result);

        // Assert
        Assert.False(success);
        Assert.Equal(Label.Empty, result);
    }

    [Fact]
    public void TryParse_WithEmptyString_ShouldReturnFalseAndDefaultResult()
    {
        // Act
        var success = Label.TryParse(string.Empty, out var result);

        // Assert
        Assert.False(success);
        Assert.Equal(Label.Empty, result);
    }

    [Fact]
    public void Parsing_AString_KeepsIt()
    {
        var text = new string('a', Label.MaxLength);

        Assert.True(Label.TryParse(text, out var label));
        Assert.Same(text, label.ToString());
        Assert.True(Label.TryParse(text, CultureInfo.InvariantCulture, out label));
        Assert.Same(text, label.ToString(null, null));
        Assert.Same(text, Label.Parse(text, CultureInfo.InvariantCulture).ToString());
        Assert.Same(text, new Label(text).ToString());

        var fromSpan = Label.Parse(text.AsSpan(), null);
        Assert.Equal(label, fromSpan);
        Assert.Equal(text, fromSpan.ToString());

        var before = AllocationCounter.Start();
        _ = Label.TryParse(text, null, out label);
        _ = label.ToString();
        _ = Label.Parse(text, null);

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Parsing_AStringAboveTheMaximumLength_Fails()
    {
        var text = new string('a', Label.MaxLength + 1);

        Assert.False(Label.TryParse(text, out var label));
        Assert.Equal(Label.Empty, label);
        _ = Assert.Throws<FormatException>(() => Label.Parse(text, null));
    }

    [Fact]
    public void Empty_IsWrittenAsEmptyText()
    {
        Assert.Equal("", Label.Empty.ToString());
    }

    [Fact]
    public void EqualValuesAreEqual()
    {
        var v1 = Label.Parse("A Label: 1", CultureInfo.InvariantCulture);
        var v2 = Label.Parse(v1.ToString(), CultureInfo.InvariantCulture);
        Assert.Equal(v1, v2);
    }

    [Fact]
    public void EqualValueHashCodesAreEqual()
    {
        var v1 = Label.Parse("A Label: 1", CultureInfo.InvariantCulture);
        var v2 = Label.Parse(v1.ToString(), CultureInfo.InvariantCulture);
        var h1 = v1.GetHashCode();
        var h2 = v2.GetHashCode();
        Assert.Equal(h1, h2);
    }

    [Fact]
    public void EqualValuesAsObjectsAreEqual()
    {
        var v1 = (object)Label.Parse("A Label: 1", CultureInfo.InvariantCulture);
        var v2 = (object)Label.Parse(v1.ToString()!, CultureInfo.InvariantCulture);
        Assert.Equal(v1, v2);
    }

    [Theory]
    [InlineData("x:", "x")]
    [InlineData("type: Online Course", "type")]
    [InlineData("topic: Reading: Literacy", "topic")]
    public void GetPrefixReturnsPrefix(string label, string prefix)
    {
        var l = Label.Parse(label, CultureInfo.InvariantCulture);

        Assert.True(l.HasPrefix);

        var p = l.GetPrefix().ToString();

        Assert.Equal(prefix, p);
    }
}
