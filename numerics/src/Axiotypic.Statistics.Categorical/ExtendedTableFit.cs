// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A maximum on a certified face. Ordinary coefficient estimates and chi-squared tests do not apply.</summary>
public sealed class ExtendedTableFit
{
    private readonly TableFit _face;

    internal ExtendedTableFit(TableBasis nominal, SupportResult.Found support, TableFit face) =>
        (NominalBasis, Support, _face) = (nominal, support, face);

    /// <summary>Gets the original experiment. Its support still distinguishes impossible cells from forced zeros.</summary>
    public LogLinearSpec Spec => NominalBasis.Design.Spec;

    /// <summary>Gets the proof of which active cells have zero mean.</summary>
    public SupportResult.Found Support { get; }

    /// <summary>Gets the design and aliases before removing forced zeros.</summary>
    public TableBasis NominalBasis { get; }

    /// <summary>Gets the new design and estimability decisions for rows with positive means.</summary>
    public TableBasis FaceBasis => _face.Basis;

    /// <summary>Gets the original active count less the original rank.</summary>
    public int NominalDegreesOfFreedom => Spec.Sample.ActiveCells.Length - NominalBasis.ColumnRank.Rank;

    /// <summary>Gets the number of supported rows less the recomputed rank.</summary>
    public int FaceDegreesOfFreedom => _face.DegreesOfFreedom;

    /// <summary>Gets the deviance, with zero contribution from forced zeros.</summary>
    public double Deviance => _face.Deviance;

    /// <summary>Gets the log likelihood under the original sampling plan.</summary>
    public double LogLikelihood => _face.LogLikelihood;

    /// <summary>Gets counts in original cell order, zero outside the certified face.</summary>
    public ReadOnlySpan<double> FittedCounts => _face.FittedCounts;

    internal TableFit Face => _face;
}
