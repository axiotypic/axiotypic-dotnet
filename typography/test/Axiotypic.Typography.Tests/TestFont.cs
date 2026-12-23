// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;

namespace Axiotypic.Typography.Tests;

/// <summary>Loads the committed fonts, each only once unless a test needs a new one.</summary>
internal static class TestFont
{
    private static readonly ConcurrentDictionary<string, FontFace> s_faces = new();

    public static FontFace Load(string file)
    {
        return s_faces.GetOrAdd(file, LoadNew);
    }

    public static FontFace LoadNew(string file)
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fonts", file));
        return FontFace.Load(stream);
    }
}
