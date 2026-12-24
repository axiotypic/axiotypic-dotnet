// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Plot;

/// <summary>A figure has a problem that stops it from being drawn, or does not fit on its page.</summary>
public sealed class PlotException : Exception
{
    // An infinite value in every row would otherwise make a message as long as the data.
    private const int MaxListed = 10;

    internal PlotException(ImmutableArray<PlotDiagnostic> diagnostics)
        : base(Describe(diagnostics))
    {
        Diagnostics = diagnostics;
    }

    /// <summary>Gets every problem that was found. The message of the exception lists the first ten.</summary>
    public ImmutableArray<PlotDiagnostic> Diagnostics { get; }

    private static string Describe(ImmutableArray<PlotDiagnostic> diagnostics)
    {
        if (diagnostics.Length == 1)
        {
            return diagnostics[0].Message;
        }

        var lines = diagnostics.Take(MaxListed).Select(diagnostic => $"- {diagnostic.Message}").ToList();
        lines.Insert(0, string.Create(CultureInfo.InvariantCulture, $"The figure has {diagnostics.Length} problems."));
        if (diagnostics.Length > MaxListed)
        {
            lines.Add(string.Create(
                CultureInfo.InvariantCulture, $"- {diagnostics.Length - MaxListed} more, in {nameof(Diagnostics)}."));
        }

        return string.Join(Environment.NewLine, lines);
    }
}
