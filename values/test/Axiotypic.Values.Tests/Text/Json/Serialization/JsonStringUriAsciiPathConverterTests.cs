// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values.Text.Json.Serialization;

public class JsonStringUriAsciiPathConverterTests
{
    [Fact]
    public void Deserialize_RoundTrip()
    {
        var path = UriAsciiPath.Parse("path/to/page", CultureInfo.InvariantCulture);

        var json = JsonSerializer.Serialize(path);
        var deserialized = JsonSerializer.Deserialize<UriAsciiPath>(json);

        Assert.Equal(path, deserialized);
    }
}
