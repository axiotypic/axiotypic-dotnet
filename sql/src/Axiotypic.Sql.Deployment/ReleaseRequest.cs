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
    /// The repository that published the database last, when it is returning from that repository to this one.
    /// Otherwise a publish after another repository's is refused.
    /// </summary>
    public string? ReturnedFrom { get; init; }

    internal void Validate()
    {
        foreach (var (name, value) in ((string, string?)[])[("repository", Repository), ("repository the database returns from", ReturnedFrom ?? Repository), ("release tag", Tag), ("commit", Commit)])
        {
            if (string.IsNullOrEmpty(value) || value.Any(char.IsWhiteSpace))
            {
                throw new SqlDeploymentException($"The {name} is '{value}'. It must hold at least one character and no spaces.");
            }
        }

        if (string.Equals(ReturnedFrom, Repository, StringComparison.OrdinalIgnoreCase))
        {
            throw new SqlDeploymentException($"The database cannot return from {Repository}, the repository that is publishing it.");
        }
    }
}
