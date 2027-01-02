// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Forms;

namespace StudyDesigner.Core.Kinds;

/// <summary>The chance of success that a person wants.</summary>
public sealed record TargetChance
{
    /// <summary>The chance in percent.</summary>
    public double TargetPercent { get; init; } = 80;

    internal double Target => TargetPercent / 100;

    /// <summary>The field for a target.</summary>
    internal static NumberField GetField(TargetChance target, FieldFactory<TargetChance> fields) => fields.Number(
        nameof(TargetPercent), "Target chance of success (%)", target.TargetPercent,
        static (old, value) => old with { TargetPercent = value });

    /// <summary>The row of the report.</summary>
    internal Assumption ToAssumption() => new("Target chance of success", StudyText.Target(this));
}
