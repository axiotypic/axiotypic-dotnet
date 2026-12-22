// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis.Diagnostics;

namespace Axiotypic.Generators;

/// <summary>
/// Reads the MSBuild properties that a project makes visible to the compiler.
/// </summary>
internal static class BuildProperty
{
    /// <summary>
    /// Gets the trimmed value of a property, or <see langword="null"/> if it is not set or blank.
    /// </summary>
    public static string? Read(AnalyzerConfigOptions options, string property)
    {
        return options.TryGetValue("build_property." + property, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;
    }
}
