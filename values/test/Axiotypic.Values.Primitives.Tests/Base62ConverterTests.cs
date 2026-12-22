// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Axiotypic.Values.Primitives;

public class Base62ConverterTests
{
    private readonly ITestOutputHelper _output;

    public Base62ConverterTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void ToBase62String_FromBase62_roundtrip()
    {
        for (var i = 0; i < 100; i++)
        {
            var data = RandomNumberGenerator.GetBytes(8);
            var encoded = Base62Converter.ToBase62String(data);

            _output.WriteLine($"{Convert.ToHexString(data)} {encoded}");

            var decoded = Base62Converter.FromBase62(encoded);

            Assert.True(data.SequenceEqual(decoded));
        }
    }

    [Fact]
    public void Conversion_agrees_with_big_integer_arithmetic()
    {
        // 762 bytes take 1024 digits, the most that decoding accepts.
        for (var length = 0; length <= 762; length += length < 100 ? 1 : 17)
        {
            var data = new byte[length];
            AssertAgrees(data);

            data.AsSpan().Fill(byte.MaxValue);
            AssertAgrees(data);

            for (var i = 0; i < length; i++)
            {
                data[i] = (byte)((i * i * 31) + (i * 7) + length);
            }

            AssertAgrees(data);

            data.AsSpan(0, length / 3).Clear();
            AssertAgrees(data);
        }

        // Values on either side of a power of each base carry through every group of digits or bits.
        for (var i = 1; i <= 40; i++)
        {
            foreach (var power in new[] { BigInteger.Pow(62, i), BigInteger.Pow(2, 8 * i) })
            {
                AssertAgrees((power - 1).ToByteArray(isUnsigned: true, isBigEndian: true));
                AssertAgrees(power.ToByteArray(isUnsigned: true, isBigEndian: true));
            }
        }

        static void AssertAgrees(byte[] data)
        {
            var value = new BigInteger(data, isUnsigned: true, isBigEndian: true);
            var digits = new List<char>();

            for (; value > 0; value /= 62)
            {
                digits.Add("0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"[(int)(value % 62)]);
            }

            digits.AddRange(data.TakeWhile(b => b == 0).Select(_ => '0'));
            digits.Reverse();
            var expected = string.Concat(digits);

            Assert.Equal(expected, Base62Converter.ToBase62String(data));
            Assert.Equal(data, Base62Converter.FromBase62(expected));
        }
    }

    [Fact]
    public void Encoders_preserve_leading_zeroes_and_leave_short_destinations_untouched()
    {
        ReadOnlySpan<byte> data = [0, 0, 61];
        Span<char> chars = stackalloc char[3];
        Span<byte> utf8 = stackalloc byte[3];

        Assert.True(Base62Converter.TryEncodeToBase62(data, chars, out var charsWritten));
        Assert.True(Base62Converter.TryEncodeToBase62Utf8(data, utf8, out var bytesWritten));
        Assert.Equal("00z", chars[..charsWritten].ToString());
        Assert.Equal("00z", Encoding.UTF8.GetString(utf8[..bytesWritten]));

        Assert.False(Base62Converter.TryEncodeToBase62(data, chars[..2], out charsWritten));
        Assert.False(Base62Converter.TryEncodeToBase62Utf8(data, utf8[..2], out bytesWritten));
        Assert.Equal(0, charsWritten);
        Assert.Equal(0, bytesWritten);
        Assert.Equal("00z", chars.ToString());
        Assert.Equal("00z", Encoding.UTF8.GetString(utf8));
    }

    [Fact]
    public void ToBase62_ShouldCorrectlyEncode()
    {
        foreach (var (text, base62) in s_validTestCases)
        {
            if (!Base62Converter.TryFromBase62(base62, out var data))
            {
                Assert.Fail("Failed to decode input");
            }

            var actual = Base62Converter.ToBase62String(data);

            Assert.Equal(base62, actual);
            Assert.Equal(text, Encoding.UTF8.GetString(data));
        }
    }

    [Fact]
    public void TryFromBase62_WithEmpty_ShouldReturnTrueAndEmpty()
    {
        // Arrange
        var encoded = string.Empty;

        // Act
        var succeeded = Base62Converter.TryFromBase62(encoded, out var data);

        // Assert
        Assert.True(succeeded);
        Assert.Empty(data);
    }

    [Fact]
    public void TryFromBase62Chars_WithEmpty_ShouldReturnTrueAndEmpty()
    {
        // Arrange
        ReadOnlySpan<char> encoded = string.Empty;

        // Act
        var succeeded = Base62Converter.TryFromBase62Chars(encoded, out var data);

        // Assert
        Assert.True(succeeded);
        Assert.Empty(data);
    }

    [Fact]
    public void TryFromBase62Chars_WithInvalidData_ShouldReturnFalse()
    {
        // Arrange
        const string invalid = "!@#$%^&*()";

        // Act
        var succeeded = Base62Converter.TryFromBase62Chars(invalid, out var data);

        // Assert
        Assert.False(succeeded);
        Assert.Empty(data);
    }

    [Theory]
    [InlineData("5h7Ao8e5qPCZNKJEoACLAvJ2bT6srtfrllMyoqdDrmBRhyxAQjyPBz5yz3NEJMAnSmTgFATqRUulAchYsMGm5q")]
    public void TryParse(string encoded)
    {
        var succeeded = Base62Converter.TryFromBase62(encoded, out _);
        Assert.True(succeeded);
    }

    [Fact]
    public void TryFromBase62Chars_decodes_input_at_the_maximum_length()
    {
        var encoded = new string('z', Base62Converter.MaxDecodeLength);

        var succeeded = Base62Converter.TryFromBase62Chars(encoded, out var data);

        Assert.True(succeeded);
        Assert.Equal(encoded, Base62Converter.ToBase62String(data));
    }

    [Fact]
    public void TryFromBase62Chars_refuses_input_longer_than_the_maximum()
    {
        var encoded = new string('z', Base62Converter.MaxDecodeLength + 1);

        var succeeded = Base62Converter.TryFromBase62Chars(encoded, out var data);

        Assert.False(succeeded);
        Assert.Empty(data);
        _ = Assert.Throws<InvalidDataException>(() => Base62Converter.FromBase62(encoded));
    }

    [Fact]
    public async Task TryFromBase62Chars_refuses_a_very_long_input_without_decoding_it()
    {
        // The length limit must reject this input before quadratic decoding begins.
        // The timeout detects a regression that starts that work on millions of characters.
        var encoded = new string('1', 4 * 1024 * 1024);

        var succeeded = await Task.Run(() => Base62Converter.TryFromBase62Chars(encoded, out _))
            .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.False(succeeded);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 2)]
    [InlineData(8, 11)]
    [InlineData(64, 88)]
    public void GetMaxEncodedLength_bounds_every_encoding_of_that_many_bytes(int byteCount, int expected)
    {
        Assert.Equal(expected, Base62Converter.GetMaxEncodedLength(byteCount));

        for (var i = 0; i < 100 && byteCount > 0; i++)
        {
            var data = RandomNumberGenerator.GetBytes(byteCount);

            Assert.InRange(Base62Converter.ToBase62String(data).Length, 1, expected);
        }

        Assert.InRange(Base62Converter.ToBase62String(new byte[byteCount]).Length, 0, expected);
    }

    private static readonly Dictionary<string, string> s_validTestCases = new()
    {
        { "a", "1Z" },
        { "Z", "1S" },
        { "Hello, world!", "1wJfrzvdbthTq5ANZB" },
        {
            "Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore et dolore magna aliqua. Amet nisl suscipit adipiscing bibendum est ultricies integer quis. Sed risus pretium quam vulputate. Lorem ipsum dolor sit amet consectetur adipiscing elit pellentesque habitant. Ultricies mi quis hendrerit dolor. Proin sed libero enim sed faucibus turpis in eu. Sed vulputate odio ut enim. Quis hendrerit dolor magna eget est lorem ipsum. Vestibulum lorem sed risus ultricies tristique nulla aliquet. Elementum pulvinar etiam non quam lacus suspendisse faucibus interdum.",
            "7SV7pJHP2QYm18yr6naoggbJoylyTFryGTE5Q5kj58nU7A0mWg7J4A55C5qDmegD4Gp9P3AukZ3BjXfL9YnFlAcf73lxohbMKKERlljHdtmqW1jetkhaqMt6VEyBDFaR1Y3Pvd3ZsrIDV4164SZl5dkkFSGIQ1MXNTUUgzhExpo94XAz0OTobuqpTnZ8a8GLCT1y5p3KWjSH3k0l4FS26ZeJL5TahJqQ2fbKrBvZxn3vlekiuV5R5H9pMAfbcdce9jOJQBXjoMqysuw29PEavTOkK4yB3hMTjRDB0usdP5DMErbN468rxau2n3LasLmBoL1gJzKO8LHRhLYEdLrmACVyog5EWBcSHV2GCblTkr5OmO4RKQDQaZ4543FfH64tMfiRju4ValfqC346ULDdhqfWckE5DNNr4d08Do77HV4K5KnLND2JnpWkUPtBs8yjXGskPoEpgGeh0kLHqddLFdeSqqI84GiZzoinLIu8yawyAw4veClhexXVgX4Lyy3vabpd4witHLRMvDlU3hJIsY6f7FUcN0kwz4xMnMOjCoDjTJII3kmHm7G9I1JwVuNNJpqmriCqCoOmztA18HaKYhQIh4tduteaRvuD1rsAIlHQefoh52YNkeCLhYvIb7ZNqbgZkpc9J0boAf41rmZXwlKT5hkQLQPgZIngzqDLGgJxX1686KhAY3hUxGvUhZhFFKHQ65ud15ncqEYPFBeuteE3IH2qor7qiBVvp3jzrTyYgTHKrHC3o12COVVkEUdGvOtUauT7tpeiglFjsLpbPkGz8I2EiE8re"
        }
    };

    [Fact]
    public void RoundTrip_PreservesLeadingZeroBytes()
    {
        byte[] sample = [0, 0, 1, 2, 3, 255];
        var encoded = Base62Converter.ToBase62String(sample);
        Assert.Equal(sample, Base62Converter.FromBase62(encoded));
    }
}
