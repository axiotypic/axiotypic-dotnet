// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Modeling;

/// <summary>The folder in which a C# test and an F# test leave files for each other. The F# tests start both.</summary>
internal static class ExchangeFolder
{
    /// <summary>Runs a test in the folder that both languages share, or alone in one of its own.</summary>
    internal static void Use(Action<string, bool> test)
    {
        if (Environment.GetEnvironmentVariable("AXIOTYPIC_MODELING_EXCHANGE") is { } shared)
        {
            test(shared, true);
            return;
        }

        var folder = Directory.CreateTempSubdirectory("axiotypic-modeling-");
        try
        {
            test(folder.FullName, false);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
