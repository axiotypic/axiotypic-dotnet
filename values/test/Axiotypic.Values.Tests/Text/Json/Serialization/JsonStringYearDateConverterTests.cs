// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values.Text.Json.Serialization;

public class JsonStringYearDateConverterTests
{
    [Theory]
    [InlineData("2", 2)]
    [InlineData("1990", 1990)]
    [InlineData("9999", 9999)]
    public void Deserialize_year_number(string json, int year)
    {
        var result = JsonSerializer.Deserialize<YearDate>(json);

        Assert.True(result.HasYearOnly);
        Assert.Equal(year, result.Year);
    }

    [Theory]
    [InlineData("""{"birthdate":1}""")]
    [InlineData("""{"birthdate":""}""")]
    public void Deserialize_legacy_and_current_birth_date_clear_values(string json)
    {
        var request = JsonSerializer.Deserialize<Dictionary<string, YearDate?>>(json);

        Assert.NotNull(request);
        Assert.Equal(YearDate.Empty, request["birthdate"]);
    }

    [Fact]
    public void Deserialize_full_date_string()
    {
        var result = JsonSerializer.Deserialize<YearDate>("\"2024-03-15\"");

        Assert.Equal(new YearDate(2024, 3, 15), result);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("10000")]
    [InlineData("99999999999999999999")]
    [InlineData("-99999999999999999999")]
    [InlineData("1990.5")]
    [InlineData("\"not-a-date\"")]
    [InlineData("true")]
    public void Deserialize_invalid_value_throws_JsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<YearDate>(json));
    }
}
