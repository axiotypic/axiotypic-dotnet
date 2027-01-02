// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>The labels for the two interventions and the target population of an effect row.</summary>
/// <remarks>
/// You set each label by name, so it is harder to swap the treated and control labels than in a call with three strings in a
/// row. The rows of one comparison can share an instance.
/// </remarks>
/// <example>
/// <code language="csharp">
/// var labels = new EffectLabels { Treated = "tutoring = 1", Control = "tutoring = 0", Target = "All students" };
/// </code>
/// <code language="fsharp">
/// let labels = EffectLabels(Treated = "tutoring = 1", Control = "tutoring = 0", Target = "All students")
/// </code>
/// </example>
public sealed record EffectLabels
{
    /// <summary>Gets the label for the treated intervention.</summary>
    /// <exception cref="ArgumentException">The label is null or blank.</exception>
    public required string Treated
    {
        get;
        init
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            field = value;
        }
    }

    /// <summary>Gets the label for the control intervention, which is subtracted from the treated one in a difference.</summary>
    /// <exception cref="ArgumentException">The label is null or blank.</exception>
    public required string Control
    {
        get;
        init
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            field = value;
        }
    }

    /// <summary>Gets the population and weighting rule.</summary>
    /// <exception cref="ArgumentException">The label is null or blank.</exception>
    public required string Target
    {
        get;
        init
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            field = value;
        }
    }
}
