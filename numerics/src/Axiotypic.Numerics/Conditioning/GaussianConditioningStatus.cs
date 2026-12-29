// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Conditioning;

/// <summary>Whether a Gaussian vector could be conditioned on an observation, and if not, why.</summary>
/// <remarks>
/// An input with the wrong shape or an entry that is not finite has no status, because it throws a
/// <see cref="NumericsArgumentException"/>.
/// </remarks>
public enum GaussianConditioningStatus
{
    /// <summary>The result is available.</summary>
    Success,
    /// <summary>
    /// No random vector can have these covariances. A variance is negative, or some weighted sum of the coordinates
    /// would have a negative variance by more than rounding explains.
    /// </summary>
    InvalidCovariance,
    /// <summary>
    /// Before it is seen, part of the observation is already certain, so its density does not exist. The innovation
    /// covariance, which is the covariance of the observation around its predicted mean, is singular.
    /// </summary>
    SingularInnovation,
    /// <summary>
    /// The inputs are valid, but double precision cannot give a reliable result. The innovation covariance is too close
    /// to singular, or a result is too large.
    /// </summary>
    LossOfPrecision,
}
