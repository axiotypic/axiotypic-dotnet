// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Writes a choice in a file as a word, which is its name in C# with a small first letter.</summary>
/// <remarks>A new name for a choice would change the file. The tests list every word.</remarks>
internal static class SavedWord
{
    public static string Of<T>(T value) where T : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(Enum.GetName(value) ?? throw new ArgumentOutOfRangeException(nameof(value), value, null));

    /// <exception cref="FormatException">The word is not one of the choices.</exception>
    public static T Read<T>(SavedField field) where T : struct, Enum
    {
        var word = field.Text();
        foreach (var value in Enum.GetValues<T>())
        {
            if (Of(value) == word)
            {
                return value;
            }
        }

        throw SavedFileError.Load(SavedFileError.UnknownType, $"The word at {field.Path} is unknown.");
    }
}
