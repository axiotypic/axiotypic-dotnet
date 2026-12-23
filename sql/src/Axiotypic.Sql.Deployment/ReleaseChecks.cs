// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;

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
    /// The commit the tag names in your repository. The bundle must have been built from it. Take it from the
    /// repository rather than from the bundle, because it is what ties the bundle to your history.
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

/// <summary>The release that was checked, and how it orders against what the database has applied.</summary>
public sealed record ReleaseSection
{
    /// <summary>The bundle's repository.</summary>
    public required string Repository { get; init; }

    /// <summary>The release's tag.</summary>
    public required string Release { get; init; }

    /// <summary>The release's commit.</summary>
    public required string Commit { get; init; }

    /// <summary>The manifest's format.</summary>
    public required string BundleFormat { get; init; }

    /// <summary>The bundle's file for this database.</summary>
    public required DacpacSummary Dacpac { get; init; }

    /// <summary>What the journal held, or <see langword="null"/> when the bundle was refused.</summary>
    public PriorRelease? Prior { get; init; }
}

/// <summary>What the release checks found.</summary>
internal sealed record ReleaseCheck(Dacpac? Dacpac, IReadOnlyList<GateResult> Gates, ReleaseSection Section)
{
    public bool Refused => Gates.Any(gate => gate.Outcome is GateOutcome.Refused);
}

/// <summary>
/// Decides whether a release may be published to a database. A report makes these checks, so that nobody is asked to
/// approve a release that may not be published. A publish makes them again, because a row can be written while an
/// approval waits. They only read the database.
/// </summary>
internal static class ReleaseChecks
{
    public static async Task<ReleaseCheck> RunAsync(
        SqlDeploymentSettings settings, SqlServerTarget target, ReleaseRequest request, string database, string environment, string scratch,
        CancellationToken cancellationToken)
    {
        request.Validate();
        var bundle = Path.GetFullPath(request.BundleDirectory);
        var manifest = await BundleManifest.ReadAsync(bundle, settings.Bundle, cancellationToken).ConfigureAwait(false);
        var entry = manifest.Find(database) ?? throw new SqlDeploymentException(
            $"{manifest.Tag}'s bundle carries no DACPAC for {database}. It carries " +
            $"{(manifest.Databases.Count is 0 ? "no database" : string.Join(", ", manifest.Databases.Select(item => item.Id)))}.");
        var source = Path.Combine(bundle, entry.File);
        if (!File.Exists(source))
        {
            throw new SqlDeploymentException($"No DACPAC at {source}.");
        }

        // The file that is checked is the one every later step reads, whatever happens to the original.
        var snapshot = Path.Combine(scratch, entry.File);
        File.Copy(source, snapshot, overwrite: true);
        // A copy keeps the original's read-only mark, and could not then be deleted.
        File.SetAttributes(snapshot, FileAttributes.Normal);
        string sha256;
        var stream = File.OpenRead(snapshot);
        await using (stream.ConfigureAwait(false))
        {
            sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        }

        var section = new ReleaseSection
        {
            Repository = manifest.Repository,
            Release = manifest.Tag,
            Commit = manifest.Commit,
            BundleFormat = manifest.Format,
            Dacpac = new DacpacSummary(entry.File, sha256, Version: null),
        };

        // Anyone who can replace a release's files can replace its manifest too. So the manifest is held to the tag's
        // commit in the caller's own history, and the file to the manifest, before the file is opened.
        var problems = new List<string>();
        if (!string.Equals(manifest.Repository, request.Repository, StringComparison.OrdinalIgnoreCase))
        {
            problems.Add($"it is {manifest.Repository}'s, not {request.Repository}'s");
        }

        if (manifest.Tag != request.Tag)
        {
            problems.Add($"it is {manifest.Tag}'s, not {request.Tag}'s");
        }

        if (!string.Equals(manifest.Commit, request.Commit, StringComparison.OrdinalIgnoreCase))
        {
            problems.Add($"it says it was built from {manifest.Commit}, but {request.Tag} names {request.Commit}");
        }

        if (sha256 != entry.Sha256)
        {
            problems.Add($"{entry.File} has SHA-256 {sha256}, but {settings.Bundle.ManifestFile} records {entry.Sha256}, so it is not the file that was released");
        }

        if (problems.Count > 0)
        {
            return new ReleaseCheck(null, [GateResult.Refuse("bundle",
                $"The bundle in {bundle} is not {request.Repository}'s {request.Tag}: {string.Join("; ", problems)}. Nothing is published from it.")], section);
        }

        var dacpac = await Dacpac.OpenAsync(snapshot, cancellationToken).ConfigureAwait(false);
        section = section with { Dacpac = dacpac.Summary };
        var journal = new ReleaseJournal(settings.Journal);
        if ((journal.Problem(dacpac) ?? OnceOnlySteps.Problem(dacpac, settings.Journal)) is { } problem)
        {
            throw new SqlDeploymentException(problem);
        }

        var (exists, rows) = await journal.ReadAsync(target, cancellationToken).ConfigureAwait(false);
        var (gate, prior) = ReleaseOrdering.Evaluate(settings, $"{database} ({environment})", request, sha256, exists, rows);
        return new ReleaseCheck(dacpac, [GateResult.Pass("bundle"), gate], section with { Prior = prior });
    }
}
