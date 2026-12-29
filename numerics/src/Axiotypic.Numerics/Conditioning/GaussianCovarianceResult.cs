// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics.Conditioning;

/// <summary>The covariance of a Gaussian vector after an observation, or the reason why there is none.</summary>
/// <remarks>
/// The result owns its storage and never changes. If <see cref="Succeeded"/> is false, it holds no partial result, and
/// every property except <see cref="Status"/> and <see cref="Succeeded"/> throws.
/// </remarks>
public class GaussianCovarianceResult
{
    private readonly NumericMatrix<double> _covariance;

    internal GaussianCovarianceResult(GaussianConditioningStatus status, NumericMatrix<double> covariance)
    {
        Status = status;
        _covariance = covariance;
    }

    /// <summary>Whether the calculation succeeded, and if not, why.</summary>
    public GaussianConditioningStatus Status { get; }

    /// <summary>Whether the result is available.</summary>
    public bool Succeeded => Status == GaussianConditioningStatus.Success;

    /// <summary>
    /// The symmetric covariance of the vector after the observation, in the units of the covariance before it. It does
    /// not depend on the values observed.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calculation did not succeed.</exception>
    public ReadOnlyTensorSpan<double> Covariance
    {
        get
        {
            EnsureSucceeded();
            return _covariance.AsReadOnlyTensorSpan();
        }
    }

    private protected void EnsureSucceeded()
    {
        if (!Succeeded)
        {
            throw new InvalidOperationException(Status switch
            {
                GaussianConditioningStatus.InvalidCovariance =>
                    "There is no result. No random vector can have the covariances that were supplied.",
                GaussianConditioningStatus.SingularInnovation =>
                    "There is no result. Part of the observation was certain before it was seen, so its covariance is singular.",
                _ => "There is no result. Double precision cannot give a reliable one for these inputs.",
            });
        }
    }
}
