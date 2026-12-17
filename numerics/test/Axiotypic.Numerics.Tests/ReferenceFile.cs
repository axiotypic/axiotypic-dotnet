// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics;

/// <summary>Reads the Python results that <c>ReferenceValues/generate.py</c> writes.</summary>
internal static class ReferenceFile
{
    public static JsonElement Load(string name)
    {
        return JsonElement.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", name)));
    }

    /// <summary>Gets the names of the entries of an array, one for each case of a theory.</summary>
    public static TheoryData<string> Names(JsonElement entries)
    {
        return [.. entries.EnumerateArray().Select(e => e.GetProperty("name").GetString()!)];
    }

    public static JsonElement Find(JsonElement entries, string name)
    {
        return entries.EnumerateArray().Single(e => e.GetProperty("name").GetString() == name);
    }

    public static double[] Doubles(JsonElement array)
    {
        return [.. array.EnumerateArray().Select(e => e.GetDouble())];
    }
}
