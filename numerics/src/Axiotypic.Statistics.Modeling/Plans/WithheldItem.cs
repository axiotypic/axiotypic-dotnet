// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>One thing that a <see cref="PublicReport"/> leaves out, and what its reader cannot check without it.</summary>
public sealed class WithheldItem
{
    internal WithheldItem(WithheldPart part, string message, string? methodId = null) => (Part, Message, MethodId) = (part, message, methodId);

    /// <summary>Gets what the report leaves out.</summary>
    public WithheldPart Part { get; }

    /// <summary>Gets the name of the method, or null if the item is not about one.</summary>
    public string? MethodId { get; }

    /// <summary>Gets what the reader cannot check, in English and in the same form in every culture.</summary>
    /// <remarks>It has nothing from the study that is not in the report.</remarks>
    public string Message { get; }

    /// <summary>Gives the part, any method and the description.</summary>
    public override string ToString() => $"{Part}{(MethodId is null ? "" : $" of {PlanText.Show(MethodId)}")}: {PlanText.Escape(Message)}";
}
