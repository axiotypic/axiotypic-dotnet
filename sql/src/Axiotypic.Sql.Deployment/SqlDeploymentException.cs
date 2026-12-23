// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Work that could not be done: bad input, a sqlpackage failure or a document that cannot be read. A gate that
/// refuses a deployment is a result, not an exception.
/// </summary>
/// <remarks>The message reaches the verdict and the log, so it never carries a secret.</remarks>
public sealed class SqlDeploymentException : Exception
{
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
