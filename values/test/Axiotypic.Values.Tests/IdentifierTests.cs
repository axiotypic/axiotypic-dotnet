// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values;

public class IdentifierTests
{
    [Theory]
    [InlineData("sg_YTRBuEVPtNac6vF")]
    public void EqualsReturnsTrueForEqualValues(string id)
    {
        var id1 = Identifier.Parse(id, CultureInfo.InvariantCulture);
        var id2 = Identifier.Parse(id, CultureInfo.InvariantCulture);
        Assert.Equal(id1, id2);
    }

    [Theory]
    [InlineData("sg_YTRBuEVPtNac6vF")]
    public void GetHasCodeReturnsEqualValueForSameIdValues(string id)
    {
        var hash1 = Identifier.Parse(id, CultureInfo.InvariantCulture).GetHashCode();
        var hash2 = Identifier.Parse(id, CultureInfo.InvariantCulture).GetHashCode();
        Assert.Equal(hash1, hash2);
    }

    [Fact]
    public void Factory_errors_name_the_callers_argument()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>("length", () => Identifier.New(1));
        _ = Assert.Throws<ArgumentOutOfRangeException>("idLength", () => Identifier.New(1, "ab"));
        _ = Assert.Throws<ArgumentException>("prefix", () => Identifier.New("_bad"));
        _ = Assert.Throws<ArgumentException>("prefix", () => Identifier.FromUuid("_bad", Guid.Empty));
        _ = Assert.Throws<ArgumentException>("utf8Prefix", () => Identifier.New(20, "_bad"u8));
        _ = Assert.Throws<ArgumentException>("utf8Prefix", () => Identifier.FromUuid("_bad"u8, Guid.Empty));
    }

    [Fact]
    public void Factories_allocate_only_the_result_storage()
    {
        _ = Identifier.New(Identifier.UuidIdLength, "book"u8);
        var encoded = Identifier.FromUuid("book", Guid.Empty);

        var before = AllocationCounter.Start();
        var storage = AsciiString.Parse(encoded.AsBytes(), CultureInfo.InvariantCulture);
        var expected = GC.GetAllocatedBytesForCurrentThread() - before;

        before = AllocationCounter.Start();
        var random = Identifier.New(Identifier.UuidIdLength, "book"u8);
        var randomBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        before = AllocationCounter.Start();
        encoded = Identifier.FromUuid("book", Guid.Empty);
        var encodedBytes = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(storage.Length, random.Length);
        Assert.Equal(storage.Length, encoded.Length);
        Assert.Equal(expected, randomBytes);
        Assert.Equal(expected, encodedBytes);
    }

    [Fact]
    public void New_ShouldReturnDistinctValidIdentifiersOfDefaultLength()
    {
        var ids = Enumerable.Range(0, 50).Select(_ => Identifier.New()).ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(ids, id => Assert.Equal(Identifier.DefaultLength, id.Length));
        Assert.All(ids, id => Assert.True(Identifier.IsValid(id.ToString())));
    }

    [Fact]
    public void New_WithPrefixOnly_ShouldReturnValidIdentifierWithIdOfDefaultLength()
    {
        const string prefix = "prefix";

        var id = Identifier.New(prefix);

        Assert.Equal(prefix.Length + 1 + Identifier.DefaultLength, id.Length);
        Assert.True(id.StartsWith(prefix + Identifier.PrefixDelimiter));
        Assert.True(Identifier.IsValid(id.ToString()));
    }

    [Fact]
    public void New_WithMaximumLength_ShouldReturnValidIdentifierOfRequestedLength()
    {
        var id = Identifier.New(Identifier.MaxIdLength);

        Assert.Equal(Identifier.MaxIdLength, id.Length);
        Assert.True(Identifier.IsValid(id.ToString()));
    }

    [Fact]
    public void New_WithMaximumPrefixAndIdLength_ShouldReturnValidIdentifierOfMaximumTotalLength()
    {
        var prefix = new string('a', Identifier.MaxPrefixLength);

        var id = Identifier.New(Identifier.MaxIdLength, prefix);

        Assert.Equal(Identifier.MaxLength, id.Length);
        Assert.True(Identifier.IsValid(id.ToString()));
    }

    [Fact]
    public void New_WithPrefix_ShouldReturnValidIdentifierWithExpectedLength()
    {
        const string prefix = "prefix";

        var id = Identifier.New(Identifier.MinIdLength, prefix);

        Assert.Equal(prefix.Length + 1 + Identifier.MinIdLength, id.Length);
        Assert.True(id.StartsWith(prefix + Identifier.PrefixDelimiter));
        Assert.True(Identifier.IsValid(id.ToString()));
    }

    // Taking each random byte modulo 62 without rejecting any would make eight of the characters 21% too common.
    // A character's count has a standard deviation of 1.5% here, so a fair choice fails less than once in 10^8 runs.
    [Fact]
    public void New_ShouldChooseEveryLetterAndDigitEquallyOften()
    {
        const int identifierCount = 1000;
        var counts = new Dictionary<char, int>();

        for (var i = 0; i < identifierCount; i++)
        {
            foreach (var c in Identifier.New(Identifier.MaxIdLength).ToString())
            {
                counts[c] = counts.GetValueOrDefault(c) + 1;
            }
        }

        const double expected = identifierCount * Identifier.MaxIdLength / 62.0;
        Assert.Equal(62, counts.Count);
        Assert.All(counts, pair => Assert.True(char.IsAsciiLetterOrDigit(pair.Key)));
        Assert.All(counts, pair => Assert.InRange(pair.Value, expected * 0.9, expected * 1.1));
    }

    [Fact]
    public void ToStringParseEquals()
    {
        for (var i = 0; i < 50; i++)
        {
            var id1 = Identifier.New();
            var id1Str = id1.ToString();
            Assert.True(Identifier.TryParse(id1Str, out var id2));
            Assert.Equal(id1, id2);
        }
    }

    [Fact]
    public void ToStringParseEqualsPrefix()
    {
        for (var i = 0; i < 50; i++)
        {
            var id1 = Identifier.New();
            var id1Str = "pre_fix_" + id1;
            Assert.True(Identifier.TryParse(id1Str, out _));
        }
    }

    [Theory]
    [InlineData("a2oZ6OmS7aO9HrrppH5Jth3CICti8fan0gHuRUJ66CQVyuRm")]
    [InlineData("1Thm00exvYX2me2MyJYqk8uYaudlt2scEWthgJLRQNdacqIf")]
    [InlineData("ZY3KBZnj42RRC0gTWMDjIXhnndZ0br8NQv2QpQSqkXIoveLs")]
    [InlineData("8rYvGTPddMvAV1eiOxoI1ya3a7r9qKFdPBLvs4VF8PexpyGq")]
    [InlineData("PeFtqLJZdAn30WQQictqZSTZVefiP66HPWlkEEQPxr0hKQ7d")]
    [InlineData("xmDUNsRSgYmA8Zacl86dMkqtOIGA0IZupgQtdP2cFMFF7ERn")]
    [InlineData("pXfx6HhWpB7iG9KCfn8sI8S8GEIxEkWmomB7vioSo5s67nXM")]
    [InlineData("bi9WcoBcddGpr9GuiyUu5EWraDy2gErPDojrDA7r0yKeJOwp")]
    [InlineData("aDE361irj1wUn1CO1P9QwvR9I6EbjLGe29ediMiE4QlAxX7D")]
    [InlineData("jNFgVRPrScE61Kl2RKObWyZXRqDfte6LeLUNsJuegIm6ILl1")]
    [InlineData("oNBu0vtmlhTRT8bdW1m03xo4F8soeVgAilxAOLuY1GkGRLC5")]
    [InlineData("Oac8ADVPX5aVqoRgHeVL2cIyKKx7r1jWbonfjrMQWqgJoTxg")]
    [InlineData("1xgc56VaXQqCKceVIkZDEmlKcuc32voL9YUswhVGOncXkHiY")]
    [InlineData("1lVtHNpkuUUvJPFVNAi3P1m6DppErkWZ7MCitQoAhSVyBfPF")]
    [InlineData("UZo9jidQn2O5lk8Wn0LPEYj3Himsn4DQXQ3SMxnj2iqiMWkH")]
    [InlineData("ZUQ5R3HU44Dp6efVpajx0CPcN3xQMixVaIbTqX1yZT98n7H3")]
    [InlineData("hqB9WcaKwNGdmWSMRVZuygL9vPblAw0mpOptOK3oQvgNgxtp")]
    [InlineData("8gM1dYjJGtmKqNotgpsV9gq2y3hvlYuxocIu5emIcmwT7NMd")]
    [InlineData("Tq9pGnvZjO7n6uRoxa2j0g7xKCpqZEf80wUNvKol8gHpm0om")]
    [InlineData("KwPxTF6DkoFsE5NjhX2K3LWcKlg8umcKpDbqp8hSl3Z2a6sr")]
    [InlineData("iioupAEuwTZHl1ZvDWAsNRidAZ4ZFWvXFYK5Iocts9Ajfue2")]
    [InlineData("4GjaCs9oinLlEhyNWNlnKBaAr3o8WTlaPdGMkaxQ03sOqGxD")]
    [InlineData("AAQj5Po1MMN16LuK3jjNyipiRcE9KJMm0M8jfEOJfvsoGXiG")]
    [InlineData("ELiieyIjs6M9NxYFWTyUX8NLCfiFrBY1X8C2W5aB1lIsBI4H")]
    [InlineData("TtnOnfI5WhI004vuE02tWxNdY7vNGFLmbbrREfwMrICxh42m")]
    [InlineData("wmenWIZvjEhH2k2M5Tf9hKOlxNeRFVBlTGFSxH8PyhX7hnCv")]
    [InlineData("9gTDJgTdhG8urv1y21gdr77SBEXeC5cPnqHv1oYqY2TD8uUk")]
    [InlineData("ltvmsdF0iiUSDSbOdiaqwCc3mbHrTDBv3HiHA0SEtoIoWtMv")]
    [InlineData("9nL8sU6ONBh8LBcK6A9vfqy2bD5DCmlCNpEUSEm58BxJ6jim")]
    [InlineData("JMyLTWa2hXLaD15XJ5tMS4oeEASZD1dOXDkNYGcLJ2hQkvsj")]
    [InlineData("Q1wrILujiUlyMbRTjUZFm8uo07s3PX3PfAxfG2ggBTnZElwX")]
    [InlineData("k6bWiZe1Ed2VrfcuTQOTqH7a4V1R9eH4wjCJaH03dKOkoPpS")]
    [InlineData("1R8aurDO6vMSH6OTNo7S8isMTKa2S9jG6NbXZh5CD4w0MI1L")]
    [InlineData("IeEdle2Q4qILBjyZOR5uhtjhQ3EgRp6qqBSQnhC25xaKYS8v")]
    [InlineData("DyqMtbCphT0Z495pIRUcfZHx9BJlPP9kW3ogBun9xanObgGU")]
    [InlineData("2Mt78Ps38ieWik90GQTIcYSt3lYCyfsPCu7ToS5YUacHNCur")]
    [InlineData("5EwBtcYQJdoovWjSJJUKw5L7yIBKPAVeSJwA1Sxi9WCd75V8")]
    [InlineData("htRBaMHnRpDsngMBSqYlcPupdF8Ir5DfsWDBYAQd5rFWOdQ3")]
    [InlineData("VauxOkUZeNWdxgEUgti3u1qJhLKpoyCpy8vKjPXFwk3vRPmS")]
    [InlineData("dngyuSU4l0UVIoufSKy8eSsqQTfhTIwni7ugRtdpoSQXJGr8")]
    [InlineData("gHfPMrcK2m3VVe0Vnij9HOisWhxRrLHimSKMpGmVjstwd2UK")]
    [InlineData("fofbJugqpdP8n8fA79ULgjeHlbqg1HK2A0uB8SIjHgfRUsOR")]
    [InlineData("9E7W5Zusb1KMvkJ4eSK6BugOZp6JoDE2Rx9fYbg4G4dbwTuT")]
    [InlineData("rjwT9qSfdI5bH14wWC3D0hSv9pMPAEJ4iZEqE61TZeDdrDQ8")]
    [InlineData("nIULQC0Lrifcr3YTpETbQS5QXypbrCQitutOfCKWBMGuUNOa")]
    [InlineData("wOlGZ8uha4VasT0BEpHZtOE3OuQaJeHiMTvhETgfpZMrpVlc")]
    [InlineData("uIsmV2EbTWdwoVfS8qXlvnuawdyckfiKeiEBhugQTRV3j2Ph")]
    [InlineData("3VmMlc8IKMNqqPvjh1K65pZWAWaj7tZA3S1W7l6QaWtNZ2cK")]
    [InlineData("HhQHBLIq94CgLpvx39VtnNtZxLiswAOSv8Vuk9ntJ9w4Of99")]
    [InlineData("BsGP27ATn0QNS6ZNxPggLKTj1qPKYCdyGAj35mWlQCH04KqO")]
    [InlineData("in_0A1b2C3d4E5f6G7h8I9j0K1L")]
    [InlineData("stripe_in_0A1b2C3d4E5f6G7h8I9j0K1L")]
    public void TryParseValid(string value)
    {
        var success = Identifier.TryParse(value, out var uid);
        Assert.True(success);
        Assert.NotEqual(Identifier.Empty, uid);
    }

    [Theory]
    [InlineData("app_sub_0123456789AbCdEfGhIjKlMnOpQrStUv")]
    [InlineData("12345678901234567890123_0123456789AbCdEfGhIjKlMnOpQrStUv")]
    [InlineData("0123456789AbCdEfGhIjKlMnOpQrStUv")]
    [InlineData("12_4567_9012_45678_0123_0123456789AbCdEfGhIjKlMnOpQrStUv")]
    public void IsValid(string value)
    {
        Assert.True(Identifier.IsValid(value));
    }

    [Theory]
    [InlineData("SkPeQL71M1")]
    [InlineData("123456789012345678901234_0123456789AbCdEfGhIjKlMnOpQrStUv")]
    [InlineData("_2345678901234567890123_0123456789AbCdEfGhIjKlMnOpQrStUv")]
    public void IsNotValid(string value)
    {
        Assert.False(Identifier.IsValid(value));
    }

    [Theory]
    [InlineData("origin_id_C7bj8qkIIAfCnKlhbqatRt8ibFtVmFDT1qU1uM")]
    public void TryParseValidWithPrefix(string value)
    {
        var success = Identifier.TryParse(value, out var uid);
        Assert.True(success);
        Assert.NotEqual(Identifier.Empty, uid);
    }

    [Theory]
    [InlineData("a2oZ6OmS7aO9!!rppH5Jth3CICti8fan0gHuRUJ66CQVyuRm")]
    [InlineData("1Thm00exvYX2me2MyJYqk8uYaudlt2sc(Wthg)LRQNdacqIf")]
    [InlineData("ZY3KBZnj4^2RR&C0gTDjIXhnndZ0br8NQv2QpQSqkXIoveLs")]
    [InlineData("PeFtqL")]
    [InlineData("xm_dMk_upgQt")]
    public void TryParseInvalid(string value)
    {
        var success = Identifier.TryParse(value, out var uid);
        Assert.False(success);
        Assert.Equal(Identifier.Empty, uid);
    }

    [Fact]
    public void TryParse_WithNullString_ShouldReturnFalse()
    {
        // Arrange
        string? val = null;

        // Act
        var success = Identifier.TryParse(val, out _);

        // Assert
        Assert.False(success);
    }

    [Fact]
    public void Parse_WithInvalidCode_ShouldThrowFormatException()
    {
        // Arrange
        const string code = "invalid";

        // Assert
        _ = Assert.Throws<FormatException>(() => Identifier.Parse(code, null));
    }

    [Fact]
    public void New_WithIdLengthTooLong_ShouldThrowArgumentOutOfRangeException()
    {
        // Arrange
        const int length = Identifier.MaxIdLength + 1;

        // Act
        static void New()
        {
            _ = Identifier.New(length, Span<char>.Empty);
        }

        // Assert
        _ = Assert.Throws<ArgumentOutOfRangeException>(New);
    }

    [Fact]
    public void NewWith_WithIdLengthTooShort_ShouldThrowArgumentOutOfRangeException()
    {
        // Arrange
        const int length = Identifier.MinIdLength - 1;

        // Act
        static void New()
        {
            _ = Identifier.New(length, Span<char>.Empty);
        }

        // Assert
        _ = Assert.Throws<ArgumentOutOfRangeException>(New);
    }

    [Fact]
    public void New_WithInvalidPrefixCharacters_ShouldThrowArgumentException()
    {
        // Arrange
        const string prefix = "aa*";

        // Act
        static void New()
        {
            _ = Identifier.New(Identifier.MaxIdLength, prefix);
        }

        // Assert
        _ = Assert.Throws<ArgumentException>(New);
    }

    [Fact]
    public void New_WithPrefixTooShort_ShouldThrowArgumentException()
    {
        // Arrange
        var prefix = new string('a', Identifier.MinPrefixLength - 1);

        // Act
        void New()
        {
            _ = Identifier.New(Identifier.MaxIdLength, prefix);
        }

        // Assert
        _ = Assert.Throws<ArgumentException>(New);
    }

    [Fact]
    public void New_WithPrefixTooLong_ShouldThrowArgumentException()
    {
        // Arrange
        var prefix = new string('a', Identifier.MaxPrefixLength + 1);

        // Act
        void New()
        {
            _ = Identifier.New(Identifier.MaxIdLength, prefix);
        }

        // Assert
        _ = Assert.Throws<ArgumentException>(New);
    }

    [Fact]
    public void New_WithValidPrefix_ShouldFillWithRandomBytes()
    {
        // Arrange
        var prefix = new string('a', Identifier.MinPrefixLength);

        // Act
        var code = Identifier.New(Identifier.MaxIdLength, prefix);

        // Assert
        Assert.StartsWith(prefix, code.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void New_WithTrailingUnderscorePrefix_ProducesValidIdentifier()
    {
        var id = Identifier.New(32, "blog_"u8);

        Assert.True(Identifier.IsValid(id.ToString()));
        Assert.StartsWith("blog__", id.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void New_WithLeadingUnderscorePrefix_ShouldThrowArgumentException()
    {
        _ = Assert.Throws<ArgumentException>(() => Identifier.New(32, "_blog"u8));
    }

    [Fact]
    public void Split_WithValidCode_ShouldSplitCorrectly()
    {
        // Arrange
        const string prefixText = "prefix";
        var code = Identifier.New(Identifier.MaxIdLength, prefixText);

        // Act
        var (prefix, id) = Identifier.Split(code.ToString().AsMemory());

        // Assert
        Assert.Equal(prefixText, prefix.ToString());
        Assert.Equal(Identifier.MaxIdLength, id.Length);
    }

    [Fact]
    public void EqualsRosByte_WithEqual_ShouldReturnTrue()
    {
        // Arrange
        var identifier = Identifier.New();
        var bytes = identifier.AsBytes();

        // Act
        var result = identifier.Equals(bytes);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void EqualsRosByte_WithNotEqual_ShouldReturnFalse()
    {
        // Arrange
        var identifier = Identifier.New();
        var identifier2Bytes = Identifier.New().AsBytes();

        // Act
        var result = identifier.Equals(identifier2Bytes);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void EqualsString_WithNull_ShouldReturnFalse()
    {
        // Arrange
        string? nullString = null;

        // Act
#pragma warning disable CA1508 // Always false - good!
        var result = Identifier.New().Equals(nullString);
#pragma warning restore CA1508

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void EqualsString_WithEqual_ShouldReturnTrue()
    {
        // Arrange
        var identifier = Identifier.New();
        var str = identifier.ToString();

        // Act
        var result = identifier.Equals(str);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void EqualsRosChar_WithEqual_ShouldReturnTrue()
    {
        // Arrange
        var identifier = Identifier.New();
        var chars = ((AsciiString)identifier).ToCharArray();

        // Act
        var result = identifier.Equals(new ReadOnlySpan<char>(chars));

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void EqualsRosChar_WithNotEqual_ShouldReturnFalse()
    {
        // Arrange
        var identifier = Identifier.New();
        var identifier2Str = Identifier.New().ToString();

        // Act
        var result = identifier.Equals(identifier2Str.AsSpan());

        // Assert
        Assert.False(result);
    }

    /// <summary>
    /// Known-value vectors for the base-62 encoding, computed independently of the
    /// implementation. Fixed bit patterns rather than random values: encoding walks the 128
    /// bits in base-62 digits, so a single-byte pattern at each position pins byte order and
    /// off-by-one errors reproducibly — where random Guids would only find them
    /// intermittently. The bodies are persisted and deduplicated across processes, so a
    /// change that breaks these must introduce a new encoding rather than alter what
    /// existing values map to.
    /// </summary>
    public static TheoryData<Guid, string> UuidEncodingVectors()
    {
        return new TheoryData<Guid, string>
        {
            { Guid.AllBitsSet, "7n42DGM5Tflk9n8mt7Fhc7" },
            { new Guid("00000000-0000-0000-0000-000000000001"), "0000000000000000000001" },
            { new Guid("ffffffff-ffff-ffff-ffff-fffffffffffe"), "7n42DGM5Tflk9n8mt7Fhc6" },
            { new Guid("01234567-89ab-cdef-0123-456789abcdef"), "0296tiiBb3U904RIpygpjj" },
            { new Guid("6f9619ff-8b86-d011-b42d-00c04fc964ff"), "3OYkBO56n1bqfelRQgSTeR" },
            { new Guid("018f3a2b-7c4d-7e8f-9a0b-1c2d3e4f5a6b"), "02wRjcYpzpkFd5gq1zhaEV" },

            // 0xFF at each of the 16 byte positions, most significant first.
            { new Guid("ff000000-0000-0000-0000-000000000000"), "7lB2gl36uRJhnTKcWcSxfc" },
            { new Guid("00ff0000-0000-0000-0000-000000000000"), "01sXBn6YAsM7C3kKyfo0ES" },
            { new Guid("0000ff00-0000-0000-0000-000000000000"), "000SDqkHZOul0ly0550R7o" },
            { new Guid("000000ff-0000-0000-0000-000000000000"), "00006pn6Mf1fq4Xthc2fHE" },
            { new Guid("00000000-ff00-0000-0000-000000000000"), "000001edV5UHMF24KktECu" },
            { new Guid("00000000-00ff-0000-0000-000000000000"), "0000000Or9wy84tx6rSnDc" },
            { new Guid("00000000-0000-ff00-0000-000000000000"), "0000000061FUGV1Bc378QS" },
            { new Guid("00000000-0000-00ff-0000-000000000000"), "0000000001SOZuJ8WMIBto" },
            { new Guid("00000000-0000-0000-ff00-000000000000"), "00000000000LtMG3fIUaNE" },
            { new Guid("00000000-0000-0000-00ff-000000000000"), "0000000000005IjapGIWau" },
            { new Guid("00000000-0000-0000-0000-ff0000000000"), "00000000000001HcAN4Qlc" },
            { new Guid("00000000-0000-0000-0000-00ff00000000"), "000000000000000JHTdUcS" },
            { new Guid("00000000-0000-0000-0000-0000ff000000"), "00000000000000004fWqfo" },
            { new Guid("00000000-0000-0000-0000-000000ff0000"), "00000000000000000187TE" },
            { new Guid("00000000-0000-0000-0000-00000000ff00"), "0000000000000000000Gyu" },
            { new Guid("00000000-0000-0000-0000-0000000000ff"), "0000000000000000000047" },

            // 0x01 at each byte position: the low bit of a byte straddles base-62 digit
            // boundaries differently from a full byte, so both patterns are needed.
            { new Guid("01000000-0000-0000-0000-000000000000"), "01szWVIyZES2MJoAMUmjwW" },
            { new Guid("00010000-0000-0000-0000-000000000000"), "000SKiCQOM5vAG3pNoyji4" },
            { new Guid("00000100-0000-0000-0000-000000000000"), "00006rS8oxBA9U5pIjyIaG" },
            { new Guid("00000001-0000-0000-0000-000000000000"), "000001f2SI9UJPXvb7vdJ2" },
            { new Guid("00000000-0100-0000-0000-000000000000"), "0000000OxCfCxAVrGN2P68" },
            { new Guid("00000000-0001-0000-0000-000000000000"), "0000000062iEp5bu9VZbsW" },
            { new Guid("00000000-0000-0100-0000-000000000000"), "0000000001SkYaaiXSSTS4" },
            { new Guid("00000000-0000-0001-0000-000000000000"), "00000000000LygHa16AHYG" },
            { new Guid("00000000-0000-0000-0100-000000000000"), "0000000000005K1WLnfhB2" },
            { new Guid("00000000-0000-0000-0001-000000000000"), "00000000000001HvWXNAa8" },
            { new Guid("00000000-0000-0000-0000-010000000000"), "000000000000000JMAIjoW" },
            { new Guid("00000000-0000-0000-0000-000100000000"), "00000000000000004gfFC4" },
            { new Guid("00000000-0000-0000-0000-000001000000"), "0000000000000000018OWG" },
            { new Guid("00000000-0000-0000-0000-000000010000"), "0000000000000000000H32" },
            { new Guid("00000000-0000-0000-0000-000000000100"), "0000000000000000000048" },
        };
    }

    [Theory]
    [MemberData(nameof(UuidEncodingVectors))]
    public void FromUuid_ProducesTheExpectedBody(Guid value, string expectedBody)
    {
        // Act
        var prefixed = Identifier.FromUuid("app_evt", value);
        var unprefixed = Identifier.FromUuid(value);

        // Assert: the prefix shifts the body but must not perturb it.
        Assert.Equal("app_evt_" + expectedBody, prefixed.ToString());
        Assert.Equal(expectedBody, unprefixed.ToString());
    }

    [Fact]
    public void FromUuid_IsDeterministic()
    {
        // Arrange
        var value = new Guid("01234567-89ab-cdef-0123-456789abcdef");

        // Act
        var identifier1 = Identifier.FromUuid("app_evt", value);
        var identifier2 = Identifier.FromUuid("app_evt", value);

        // Assert
        Assert.Equal(identifier1, identifier2);
        Assert.Equal(identifier1.ToString(), identifier2.ToString());
    }

    [Fact]
    public void FromUuid_ProducesValidIdentifierWithFixedLengthBody()
    {
        // Arrange
        const string prefix = "app_evt";

        // Act
        var identifier = Identifier.FromUuid(prefix, new Guid("01234567-89ab-cdef-0123-456789abcdef"));

        // Assert
        Assert.Equal(prefix.Length + 1 + Identifier.UuidIdLength, identifier.Length);
        Assert.True(identifier.StartsWith(prefix + Identifier.PrefixDelimiter));
        Assert.True(Identifier.IsValid(identifier.ToString()));
    }

    [Fact]
    public void FromUuid_WithGuidEmpty_ProducesAllZeroBody()
    {
        // Act
        var identifier = Identifier.FromUuid(Guid.Empty);

        // Assert
        Assert.Equal(new string('0', Identifier.UuidIdLength), identifier.ToString());
    }

    [Theory]
    [InlineData(Identifier.MaxIdLength, true)]
    [InlineData(Identifier.MaxIdLength + 1, false)]
    [InlineData(Identifier.MaxLength, false)]
    [InlineData(Identifier.MaxLength + 1, false)]
    public void TryParse_WithoutPrefix_ShouldLimitTheIdLength(int length, bool expected)
    {
        var text = new string('a', length);

        Assert.Equal(expected, Identifier.TryParse(text, null, out _));
        Assert.Equal(expected, Identifier.IsValid(text));
        Assert.Equal(expected, Identifier.TryParse("ab_" + text, null, out _));
    }

    [Fact]
    public void Is_a_dictionary_key_when_its_string_converter_is_in_the_options()
    {
        var options = new JsonSerializerOptions { Converters = { JsonStringIdentifierConverter.Default } };
        var counts = new Dictionary<Identifier, int> { [Identifier.New("id")] = 1 };

        var json = JsonSerializer.Serialize(counts, options);

        Assert.Equal(JsonSerializer.Serialize(counts), json);
        Assert.Equal(counts, JsonSerializer.Deserialize<Dictionary<Identifier, int>>(json, options));
    }
}
