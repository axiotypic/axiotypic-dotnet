// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// A deployment error or a verdict rejected by <see cref="DeploymentVerdict.EnsurePermitted"/>.
/// </summary>
/// <remarks>Keep secrets out of the message. It can appear in the verdict and the log.</remarks>
public sealed class SqlDeploymentException : Exception
{
    /// <summary>
    /// The full result when <see cref="DeploymentVerdict.EnsurePermitted"/> threw, otherwise <see langword="null"/>.
    /// Check the publish phase before retrying.
    /// </summary>
    public DeploymentVerdict? Verdict { get; internal init; }

    /// <summary>Initializes an exception with a default message.</summary>
    public SqlDeploymentException()
    {
    }

    /// <summary>Initializes an exception.</summary>
    /// <param name="message">What could not be done, and what to do about it.</param>
    public SqlDeploymentException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes an exception with its cause.</summary>
    /// <param name="message">What could not be done, and what to do about it.</param>
    /// <param name="innerException">The cause.</param>
    public SqlDeploymentException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
