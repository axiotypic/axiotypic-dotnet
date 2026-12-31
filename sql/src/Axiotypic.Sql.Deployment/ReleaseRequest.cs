// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>The release a deployment is for, and the bundle that holds it.</summary>
public sealed record ReleaseRequest
{
    /// <summary>The directory that holds the bundle's manifest and DACPACs.</summary>
    public required string BundleDirectory { get; init; }

    /// <summary>
    /// The repository that made the release, such as <c>owner/name</c>. The bundle must be this repository's, and
    /// releases are ordered only within one repository.
    /// </summary>
    public required string Repository { get; init; }

    /// <summary>The release's tag. The bundle must be this release's.</summary>
    public required string Tag { get; init; }

    /// <summary>
    /// The commit the tag names in your repository. The manifest must name that commit. Obtain the bundle
    /// from a trusted source, since this comparison cannot authenticate it.
    /// </summary>
    public required string Commit { get; init; }

    /// <summary>
    /// The repository that published the database last, when the database returns to this repository. For example,
    /// the first move from A to B needs no declaration. To move back to A, name B here in both report and publish.
    /// </summary>
    public string? ReturnedFrom { get; init; }

    internal ReleaseRequest Validate(string parameterName)
    {
        foreach (var (name, value) in ((string, string?)[])[("repository", Repository), ("repository the database returns from", ReturnedFrom ?? Repository), ("release tag", Tag), ("commit", Commit)])
        {
            ArgumentNullException.ThrowIfNull(value, parameterName);
            if (value.Length is 0 || value.Any(char.IsWhiteSpace))
            {
                throw new ArgumentException($"The {name} must hold at least one character and no spaces.", parameterName);
            }
        }

        if (string.Equals(ReturnedFrom, Repository, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"The database cannot return from {Repository}, the repository that is publishing it.", parameterName);
        }

        return this with { BundleDirectory = DeploymentRequest.FullPath(BundleDirectory, nameof(BundleDirectory), parameterName) };
    }
}
