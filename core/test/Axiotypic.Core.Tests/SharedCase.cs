// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Testing;

/// <summary>A case in a file that libraries in other languages also read. It has either JSON or text.</summary>
/// <remarks>A case that changes here changes a format, so those libraries must follow.</remarks>
internal sealed record SharedCase(
    string Name,
    string? Json = null,
    string? Text = null,
    string? Writes = null,
    bool Rejected = false)
{
    // A name that is misspelled must not turn a case into another one.
    private static readonly JsonSerializerOptions s_fileOptions = new(JsonSerializerOptions.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    /// <summary>Reads the lists of cases in a file, by name.</summary>
    public static Dictionary<string, SharedCase[]> ReadFile(string fileName)
    {
        using var file = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName)));

        return file.RootElement.EnumerateObject()
            .Where(static list => list.Name != "description")
            .ToDictionary(static list => list.Name, static list => list.Value.Deserialize<SharedCase[]>(s_fileOptions)!);
    }

    /// <summary>Gets the list and the name of every case.</summary>
    public static TheoryData<string, string> GetNames(Dictionary<string, SharedCase[]> lists)
    {
        return [.. lists.SelectMany(static list => list.Value, static (list, @case) => (list.Key, @case.Name))];
    }

    /// <summary>Checks what the serializer does with the JSON.</summary>
    public void CheckJson<T>(JsonSerializerOptions options)
    {
        Assert.NotNull(Json);

        if (Rejected)
        {
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<T>(Json, options));
        }
        else
        {
            Assert.Equal(
                Writes ?? Json,
                JsonSerializer.Serialize(JsonSerializer.Deserialize<T>(Json, options), options));
        }
    }

    /// <summary>Checks how the text is parsed and formatted with the invariant culture.</summary>
    public void CheckText<T>()
        where T : ISpanParsable<T>
    {
        Assert.NotNull(Text);
        Assert.Equal(!Rejected, T.TryParse(Text, CultureInfo.InvariantCulture, out var value));

        if (!Rejected)
        {
            Assert.Equal(Writes ?? Text, string.Create(CultureInfo.InvariantCulture, $"{value}"));
        }
    }
}
