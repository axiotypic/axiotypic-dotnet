// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Values.Text.Json.Serialization;

public class JsonStringConverterReadLimitTests
{
    [Fact]
    public void A_large_string_is_refused_without_a_buffer_for_it()
    {
        AssertRefused(JsonStringAgeInMonthsConverter.Default);
        AssertRefused(JsonStringCodeConverter.Default);
        AssertRefused(JsonStringDateMonthOnlyConverter.Default);
        AssertRefused(JsonStringEmailAddressConverter.Default);
        AssertRefused(JsonStringIdentifierConverter.Default);
        AssertRefused(JsonStringLabelConverter.Default);
        AssertRefused(JsonStringLikePatternConverter.Instance);
        AssertRefused(JsonStringTagConverter.Default);
        AssertRefused(JsonStringLengthConverter.Default);
        AssertRefused(JsonStringMassConverter.Default);
        AssertRefused(JsonStringVolumeConverter.Default);
        AssertRefused(JsonStringYearDateConverter.Default);

        static void AssertRefused<T>(JsonConverter<T> converter)
        {
            var options = CreateOptions(converter);
            var json = new byte[4 * 1024 * 1024];
            json.AsSpan().Fill((byte)'a');
            json[0] = json[^1] = (byte)'"';

            var before = GC.GetAllocatedBytesForCurrentThread();
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<T>(json, options));
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.True(allocated < json.Length, $"{converter.GetType().Name} allocated {allocated} bytes.");
        }
    }

    [Fact]
    public void White_space_around_a_value_counts_towards_the_limit()
    {
        AssertPadded(JsonStringAgeInMonthsConverter.Default, "12:06");
        AssertPadded(JsonStringCodeConverter.Default, "ABC");
        AssertPadded(JsonStringDateMonthOnlyConverter.Default, "2024-05-01");
        AssertPadded(JsonStringEmailAddressConverter.Default, "someone@example.com");
        AssertPadded(JsonStringLengthConverter.Default, "5 cm");
        AssertPadded(JsonStringMassConverter.Default, "5 kg");
        AssertPadded(JsonStringVolumeConverter.Default, "5 mL");
        AssertPadded(JsonStringYearDateConverter.Default, "2024-05-01");

        static void AssertPadded<T>(JsonConverter<T> converter, string text)
        {
            var options = CreateOptions(converter);

            Assert.Equal(Read(text), Read(text.PadLeft(300).PadRight(1024)));
            _ = Assert.Throws<JsonException>(() => Read(text.PadLeft(300).PadRight(1025)));

            T? Read(string value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value), options);
        }
    }

    [Fact]
    public void The_longest_values_are_read_when_every_character_is_escaped()
    {
        var label = new string('é', Label.MaxLength);
        Assert.Equal(new Label(label), Read(JsonStringLabelConverter.Default, label));

        var pattern = new string('é', LikePattern.MaxLength);
        Assert.Equal(new LikePattern(pattern), Read(JsonStringLikePatternConverter.Instance, pattern));

        // The default encoder writes each of these characters as six bytes.
        static T? Read<T>(JsonConverter<T> converter, string text)
        {
            var options = CreateOptions(converter);
            return JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(text), options);
        }
    }

    private static JsonSerializerOptions CreateOptions(JsonConverter converter)
    {
        return new() { Converters = { converter } };
    }
}
