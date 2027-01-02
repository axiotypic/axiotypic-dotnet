// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A declaration whose values the sampler can move in either of two forms. Both describe the same model.</summary>
/// <remarks>
/// The sampled values are either the values themselves or standardized ones. Each part links them with
/// <c>value = location + scale × standardized</c>.
/// </remarks>
/// <param name="Name">The name that the caller gave to the declaration. In a compiled model, no two choices have the same one.</param>
/// <param name="Kind">What was declared.</param>
/// <param name="IsStandardized">Whether the model itself declares the standardized form.</param>
internal sealed record CoordinateChoice(string Name, CoordinateKind Kind, bool IsStandardized)
{
    /// <summary>Gets the sampled vectors. It is empty while the model cannot give the other form.</summary>
    internal CoordinatePart[] Parts { get; init; } = [];

    /// <summary>Gets the group effects that wait for the regression that uses them, or null.</summary>
    internal GroupEffect? Effects { get; init; }

    /// <summary>Gets a name that nothing else in the model can have, or null if <see cref="Name"/> is one already.</summary>
    internal string? OwnName { get; init; }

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
