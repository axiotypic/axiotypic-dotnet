// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Values;

public class EmailAddressTests
{
    [Fact]
    public void InvalidAddress_IsOmittedFromValidationErrors()
    {
        const string Address = "example@invalid";
        var error = Assert.Throws<FormatException>(() => new EmailAddress(Address));
        Assert.DoesNotContain(Address, error.Message, StringComparison.Ordinal);
        error = Assert.Throws<FormatException>(() => EmailAddress.Parse(Address, CultureInfo.InvariantCulture));
        Assert.DoesNotContain(Address, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(63, true)]
    [InlineData(64, false)]
    public void EnforcesDnsLabelLengthAtEveryPosition(int length, bool valid)
    {
        var label = new string('a', length);
        Assert.Equal(valid, EmailAddress.TryParse($"user@{label}.example", out _));
        Assert.Equal(valid, EmailAddress.TryParse($"user@sub.{label}.example", out _));
        Assert.Equal(valid, EmailAddress.TryParse($"user@example.{label}", out _));
    }

    [Theory]
    [InlineData("email@example.com")]
    [InlineData("firstname.lastname@example.com")]
    [InlineData("email@subdomain.example.com")]
    [InlineData("firstname+lastname@example.com")]
    [InlineData("1234567890@example.com")]
    [InlineData("email@example-one.com")]
    [InlineData("_______@example.com")]
    [InlineData("email@example.name")]
    [InlineData("email@example.museum")]
    [InlineData("email@example.co.jp")]
    [InlineData("firstname-lastname@example.com")]
    [InlineData("x@example.com")]
    [InlineData("long.email-address-with-hyphens@and.subdomains.example.com")]
    [InlineData("user.name+tag+sorting@example.com")]
    [InlineData("name/surname@example.com")]
    [InlineData("example@s.example")]
    [InlineData("user-@example.org")]
    [InlineData("user+mailbox@example.com")]
    [InlineData("customer/department=shipping@example.com")]
    [InlineData("$A12345@example.com")]
    [InlineData("!def!xyz%abc@example.com")]
    [InlineData("_somename@example.com")]
    [InlineData("email@a.b.c.d.e.f.g.h.i.j.k.example.com")]
    public void TryParse_WithValidEmailAddress_ReturnsTrue(string address)
    {
        Assert.True(EmailAddress.TryParse(address, out _));
    }

    [Theory]
    [InlineData("plainaddress")]
    [InlineData("#@%^%#$@#$@#.com")]
    [InlineData("@example.com")]
    [InlineData("Joe Smith <email@example.com>")]
    [InlineData("email.example.com")]
    [InlineData("email@example@example.com")]
    [InlineData(".email@example.com")]
    [InlineData("email.@example.com")]
    [InlineData("email..email@example.com")]
    [InlineData("あいうえお@example.com")]
    [InlineData("email@example.com (Joe Smith)")]
    [InlineData("email@example")]
    [InlineData("email@-example.com")]
    [InlineData("email@111.222.333.44444")]
    [InlineData("email@example..com")]
    [InlineData("Abc..123@example.com")]
    [InlineData("”(),:;<>[\\]@example.com")]
    [InlineData("just”not”right@example.com")]
    [InlineData("this\\ is\"really\"not\\\allowed@example.com ")]
    public void TryParse_WithInvalidEmailAddress_ShouldReturnFalse(string address)
    {
        Assert.False(EmailAddress.TryParse(address, out _));
    }

    [Theory]
    [InlineData("email@123.123.123.123")]
    [InlineData("email@[123.123.123.123]")]
    [InlineData("\"email\"@example.com")]
    [InlineData("\"john..doe\"@example.org")]
    [InlineData("user@localhost")]
    public void TryParse_WithUnsupportedEmailAddress_ShouldReturnFalse(string address)
    {
        Assert.False(EmailAddress.TryParse(address, out _));
    }

    [Fact]
    public void IsValid_AcceptsOnlyDotAtomCharactersInTheLocalPartAndHostnameCharactersInTheDomain()
    {
        const string ATextSymbols = "!#$%&'*+-/=?^_`{|}~";

        for (var i = 0; i <= char.MaxValue; i++)
        {
            var c = (char)i;
            var isLetterOrDigit = char.IsAsciiLetterOrDigit(c);

            Assert.Equal(
                isLetterOrDigit || c == '.' || ATextSymbols.Contains(c, StringComparison.Ordinal),
                EmailAddress.IsValid($"a{c}b@example.com"));
            Assert.Equal(isLetterOrDigit || c is '-' or '.', EmailAddress.IsValid($"user@ex{c}ample.com"));
        }
    }

    [Theory]
    [InlineData("a.b.c@example.com", true)]
    [InlineData("a.b.c.d.e.f.g.h.i.j.k.l.m.n.o.p.q@example.com", true)]
    [InlineData("a.b..c@example.com", false)]
    [InlineData("a...b@example.com", false)]
    [InlineData("a.b.c.d.e.f.g.h.i.j.k.l.m.n.o.p..q@example.com", false)]
    [InlineData("user@1.2.example", true)]
    [InlineData("user@1-2.3-4", false)]
    [InlineData("user@example.com-", false)]
    [InlineData("user@example.-com", false)]
    [InlineData("user@example.com.", false)]
    public void IsValid_ChecksDotsHyphensAndLettersAnywhereInTheAddress(string address, bool expected)
    {
        Assert.Equal(expected, EmailAddress.IsValid(address));
    }

    [Fact]
    public void Length()
    {
        Assert.Equal(26, EmailAddress.Parse("hello@organization.example", CultureInfo.InvariantCulture).Length);
    }

    [Fact]
    public void LocalPart()
    {
        Assert.Equal("hello", EmailAddress.Parse("hello@organization.example", CultureInfo.InvariantCulture).LocalPart());
    }

    [Fact]
    public void DomainPart()
    {
        Assert.Equal("organization.example", EmailAddress.Parse("hello@organization.example", CultureInfo.InvariantCulture).DomainPart());
    }

    [Fact]
    public void Parse_WithSurroundingWhitespace_ShouldTrimValue()
    {
        var address = EmailAddress.Parse("  hello@organization.example  ", CultureInfo.InvariantCulture);

        Assert.Equal("hello@organization.example", address.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t\u00a0")]
    [InlineData("example@invalid")]
    [InlineData(" two@at@example.org ")]
    public void Constructors_GiveTheSameExceptionForInvalidText(string address)
    {
        var expected = Assert.ThrowsAny<Exception>(() => new EmailAddress(address));
        var actual = Assert.ThrowsAny<Exception>(() => new EmailAddress(address.AsSpan()));

        Assert.IsType(expected.GetType(), actual);
        Assert.Equal(expected.Message, actual.Message);
    }

    [Fact]
    public void Constructors_TrimAndSplitTheAddressInTheSameWay()
    {
        const string text = "\t hello@organization.example ";
        var address = new EmailAddress(text.AsSpan());

        Assert.Equal(new EmailAddress(text), address);
        Assert.Equal("hello", address.LocalPart());
        Assert.Equal("organization.example", address.DomainPart());
    }

    [Fact]
    public void Constructors_DoNotCopyInvalidText()
    {
        var text = " " + new string('a', 1_000_000);

        var before = AllocationCounter.Start();
        _ = Assert.Throws<FormatException>(() => new EmailAddress(text.AsSpan()));
        _ = Assert.Throws<FormatException>(() => new EmailAddress(text));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.InRange(allocated, 0, text.Length);
    }

    [Fact]
    public void Parsing_AStringWithoutSurroundingWhitespace_KeepsIt()
    {
        var text = new string("hello@organization.example".AsSpan());

        Assert.True(EmailAddress.TryParse(text, out var address));
        Assert.Same(text, address.ToString());
        Assert.Equal("hello", address.LocalPart());
        Assert.Equal("organization.example", address.DomainPart());
        Assert.Same(text, EmailAddress.Parse(text, null).ToString());
        Assert.Equal(address, EmailAddress.Parse(text.AsSpan(), null));

        // The runtime's searches box characters until it optimizes them, so allow what the check alone allocates.
        var before = AllocationCounter.Start();
        _ = EmailAddress.IsValid(text);
        var allocatedByCheck = GC.GetAllocatedBytesForCurrentThread() - before;

        before = AllocationCounter.Start();
        _ = EmailAddress.Parse(text, null);

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, allocatedByCheck);
    }

    [Theory]
    [InlineData(" hello@organization.example")]
    [InlineData("hello@organization.example\t")]
    [InlineData("\u00a0 hello@organization.example \r\n")]
    public void Parsing_AStringWithSurroundingWhitespace_TrimsIt(string text)
    {
        Assert.True(EmailAddress.TryParse(text, out var address));
        Assert.Equal("hello@organization.example", address.ToString());
        Assert.Equal("hello", address.LocalPart());
        Assert.Equal("organization.example", address.DomainPart());
        Assert.Equal(address, EmailAddress.Parse(text, null));
        Assert.Equal(address, EmailAddress.Parse(text.AsSpan(), null));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t")]
    public void TryParse_WithBlankString_ShouldReturnTrueAndDefaultResult(string text)
    {
        Assert.True(EmailAddress.TryParse(text, out var address));
        Assert.Equal(EmailAddress.Empty, address);
        Assert.Equal(EmailAddress.Empty, EmailAddress.Parse(text, null));
    }

    [Fact]
    public void TryParse_DoesNotCopyInvalidText()
    {
        var text = " " + new string('a', 100_000);

        // When this test runs first, the runtime can allocate storage for EmailAddress.Empty during TryParse.
        RuntimeHelpers.RunClassConstructor(typeof(EmailAddress).TypeHandle);
        var before = AllocationCounter.Start();
        var success = EmailAddress.TryParse(text, null, out _);

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.False(success);
    }

    [Fact]
    public void Parse_WithNullString_ShouldThrowArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>("s", () => EmailAddress.Parse(null!, null));
    }

    [Fact]
    public void TryParse_WithEmptySpan_ShouldReturnTrueAndDefaultResult()
    {
        var success = EmailAddress.TryParse(ReadOnlySpan<char>.Empty, CultureInfo.InvariantCulture, out var result);

        Assert.True(success);
        Assert.Equal(EmailAddress.Empty, result);
    }

    [Fact]
    public void TryParse_WithNullString_ShouldReturnFalseAndDefaultResult()
    {
        var success = EmailAddress.TryParse(null, CultureInfo.InvariantCulture, out var result);

        Assert.False(success);
        Assert.Equal(EmailAddress.Empty, result);
    }

    [Fact]
    public void TryFormat_WithExactBuffer_ShouldWriteValue()
    {
        var address = EmailAddress.Parse("hello@organization.example", CultureInfo.InvariantCulture);
        Span<char> buffer = stackalloc char[address.Length];

        var success = address.TryFormat(buffer, out var charsWritten);

        Assert.True(success);
        Assert.Equal(address.Length, charsWritten);
        Assert.Equal(address.ToString(), buffer.ToString());
    }

    [Fact]
    public void TryFormat_WithShortBuffer_ShouldReturnFalse()
    {
        var address = EmailAddress.Parse("hello@organization.example", CultureInfo.InvariantCulture);
        Span<char> buffer = stackalloc char[address.Length - 1];

        var success = address.TryFormat(buffer, out var charsWritten);

        Assert.False(success);
        Assert.Equal(0, charsWritten);
    }

    [Fact]
    public void Contains_DefaultComparison_ShouldIgnoreCase()
    {
        var address = EmailAddress.Parse("Hello@Organization.Example", CultureInfo.InvariantCulture);

#pragma warning disable CA1307 // Intentionally verifies the default comparison used by this overload.
        Assert.True(address.Contains("organization.example"));
#pragma warning restore CA1307
    }

    [Fact]
    public void Contains_WithOrdinalComparison_ShouldBeCaseSensitive()
    {
        var address = EmailAddress.Parse("Hello@Organization.Example", CultureInfo.InvariantCulture);

        Assert.False(address.Contains("organization.example", StringComparison.Ordinal));
        Assert.True(address.Contains("Organization".AsSpan(), StringComparison.Ordinal));
    }

    [Fact]
    public void Contains_WithNullString_ShouldThrowArgumentNullException()
    {
        var address = EmailAddress.Parse("hello@organization.example", CultureInfo.InvariantCulture);

        _ = Assert.Throws<ArgumentNullException>(() => address.Contains(null!, StringComparison.Ordinal));
    }

    [Fact]
    public void Equals_StringAndMemoryOverloads_ShouldUseOrdinalComparison()
    {
        var address = EmailAddress.Parse("hello@organization.example", CultureInfo.InvariantCulture);

        Assert.True(address.Equals("hello@organization.example"));
        Assert.True(address.Equals("hello@organization.example".AsMemory()));
        Assert.False(address.Equals("HELLO@ORGANIZATION.EXAMPLE"));
    }
}
