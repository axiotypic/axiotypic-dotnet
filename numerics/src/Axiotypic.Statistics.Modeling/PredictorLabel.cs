// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>Facts about a predictor that only its owner knows. The library stores them and never uses them.</summary>
public sealed class PredictorLabel
{
    /// <summary>Gets a name for the predictor, such as <c>pass rate, 2026</c>.</summary>
    /// <exception cref="ArgumentException">The name is blank.</exception>
    public string? Name
    {
        get;
        init
        {
            if (value is not null)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(value, nameof(Name));
            }

            field = value;
        }
    }

    /// <summary>Gets when the predictor was made. The library never reads the clock, so it leaves this to the caller.</summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>Gets the SHA-256 hash of the full file that the predictor came from, as 64 hexadecimal digits in lower case.</summary>
    /// <remarks>It links a small file in a service to the fit that has the diagnostics.</remarks>
    /// <exception cref="ArgumentException">The text is not 64 hexadecimal digits.</exception>
    public string? SourceSha256
    {
        get;
        init => field = value is null || IsHash(value) ? value?.ToLowerInvariant()
            : throw new ArgumentException("Supply 64 hexadecimal digits.", nameof(SourceSha256));
    }

    internal bool IsEmpty => Name is null && Created is null && SourceSha256 is null;

    internal static bool IsHash(string text) => text.Length == 64 && text.All(char.IsAsciiHexDigit);
}
