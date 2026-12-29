// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>The function that turns the mean of a response into the linear predictor of a <see cref="GlmSpec"/>.</summary>
/// <remarks>
/// The linear predictor is the sum of the column values times their coefficients, plus any offset. It can be any number,
/// but a probability or an expected count cannot, so a link maps one to the other. Compare links with ==, which compares
/// references.
/// </remarks>
public sealed class MeanLink
{
    private MeanLink(string name) => Name = name;

    /// <summary>Gets the link for which the mean is the linear predictor.</summary>
    public static MeanLink Identity { get; } = new("identity");

    /// <summary>Gets the link for which the log odds, <c>log(p / (1 - p))</c>, are the linear predictor.</summary>
    public static MeanLink Logit { get; } = new("logit");

    /// <summary>Gets the link for which the natural logarithm of the mean is the linear predictor.</summary>
    public static MeanLink Log { get; } = new("log");

    /// <summary>Gets the name used in messages.</summary>
    public string Name { get; }

    /// <summary>Returns the name.</summary>
    public override string ToString() => Name;
}
