// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A declaration whose values the sampler can move in either of two forms. Both describe the same model.</summary>
/// <remarks>
/// The sampled values are either the values themselves or standardized ones. Each part links them with
/// <c>value = location + scale × standardized</c>.
/// </remarks>
internal sealed class CoordinateChoice(string name, CoordinateKind kind, bool standardized)
{
    /// <summary>Gets the name that the caller gave to the declaration.</summary>
    internal string Name => name;
    internal CoordinateKind Kind => kind;

    /// <summary>Gets whether the model itself declares the standardized form.</summary>
    internal bool IsStandardized => standardized;

    /// <summary>Gets the sampled vectors. It is empty while the model cannot give the other form.</summary>
    internal CoordinatePart[] Parts { get; set; } = [];

    /// <summary>Gets the group effects that wait for their population coefficients, or null.</summary>
    internal GroupEffect? Effects { get; init; }

    /// <summary>Gets the enumeration that the declaration takes for its form.</summary>
    internal string Type => Kind switch
    {
        CoordinateKind.Group => nameof(GroupCoordinates),
        CoordinateKind.ZeroSum => nameof(ZeroSumCoordinates),
        _ => nameof(ParameterCoordinates),
    };

    /// <summary>Gives the name that a form has in that enumeration.</summary>
    internal string Describe(ParameterCoordinates form) => (Kind, form) switch
    {
        (CoordinateKind.Group, ParameterCoordinates.Values) => nameof(GroupCoordinates.GroupMeans),
        (CoordinateKind.Group, _) => nameof(GroupCoordinates.StandardNormal),
        (CoordinateKind.ZeroSum, ParameterCoordinates.Values) => nameof(ZeroSumCoordinates.EffectScale),
        (CoordinateKind.ZeroSum, _) => nameof(ZeroSumCoordinates.StandardNormal),
        _ => form.ToString(),
    };
}

/// <summary>The enumeration that a declaration takes for its form.</summary>
internal enum CoordinateKind { Parameter, Group, ZeroSum }

/// <summary>One sampled vector with the location and the scale that link its two forms. Each has one value or one per element.</summary>
internal sealed record CoordinatePart(Expr Parameter, Expr Location, Expr Scale);
