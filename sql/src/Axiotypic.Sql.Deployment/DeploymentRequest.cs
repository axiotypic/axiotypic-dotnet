// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>Checks a request and resolves all paths before a run can replace any files.</summary>
internal static class DeploymentRequest
{
    // A factory reports the offending parameter. A deployer receives the whole request as one argument.
    public static ReportRequest Validate(ReportRequest request, string? parameterName)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateNames(request.DatabaseId, request.Environment, parameterName);
        ArgumentNullException.ThrowIfNull(request.Target, parameterName ?? "target");
        if (request.DacpacPath is null == request.Release is null)
        {
            throw new ArgumentException("Give either a DACPAC path or a release to report on.", nameof(request));
        }

        return request with
        {
            DacpacPath = request.DacpacPath is { } path ? FullPath(path, "dacpacPath", parameterName) : null,
            Release = request.Release?.Validate(parameterName ?? "release"),
            OutputDirectory = FullPath(request.OutputDirectory, "outputDirectory", parameterName),
        };
    }

    public static PublishRequest Validate(PublishRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateNames(request.DatabaseId, request.Environment, nameof(request));
        ArgumentNullException.ThrowIfNull(request.Target, nameof(request));
        ArgumentNullException.ThrowIfNull(request.Release, nameof(request));
        if (request.RunUrl is { } url && (url.Length > 256 || !Uri.TryCreate(url, UriKind.Absolute, out _)))
        {
            throw new ArgumentException("The run URL must be an absolute URL of at most 256 characters.", nameof(request));
        }

        return request with
        {
            Release = request.Release.Validate(nameof(request)),
            ReviewedDirectory = FullPath(request.ReviewedDirectory, nameof(request.ReviewedDirectory), nameof(request)),
            OutputDirectory = FullPath(request.OutputDirectory, nameof(request.OutputDirectory), nameof(request)),
        };
    }

    public static UpgradeCheckRequest Validate(UpgradeCheckRequest request, string databaseSuffix)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateNames(request.DatabaseId, request.Environment, nameof(request));
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Server, nameof(request));
        ArgumentNullException.ThrowIfNull(request.SignIn, nameof(request));
        if (request.DatabaseId.Length + databaseSuffix.Length >= ThrowawayDatabase.MaximumNameLength)
        {
            throw new ArgumentException("The throwaway database name is too long. Use a shorter id or suffix.", nameof(request));
        }

        return request with
        {
            DacpacPath = FullPath(request.DacpacPath, nameof(request.DacpacPath), nameof(request)),
            PreviousDacpacPath = request.PreviousDacpacPath is { } previous ? FullPath(previous, nameof(request.PreviousDacpacPath), nameof(request)) : null,
            StepDirectory = request.StepDirectory is { } steps ? FullPath(steps, nameof(request.StepDirectory), nameof(request)) : null,
            OutputDirectory = FullPath(request.OutputDirectory, nameof(request.OutputDirectory), nameof(request)),
        };
    }

    private static void ValidateNames(string databaseId, string environment, string? parameterName)
    {
        ArgumentNullException.ThrowIfNull(databaseId, parameterName ?? nameof(databaseId));
        if (!BundleManifest.IdPattern().IsMatch(databaseId))
        {
            throw new ArgumentException("Use a database id of at most 100 letters, digits, '.', '_' and '-', starting and ending with a letter or digit.", parameterName ?? nameof(databaseId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(environment, parameterName ?? nameof(environment));
    }

    internal static string FullPath(string path, string member, string? parameterName)
    {
        ArgumentNullException.ThrowIfNull(path, parameterName ?? member);
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException($"Give a nonblank path for {member}.", parameterName ?? member);
        }

        try
        {
            return Path.GetFullPath(path);
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException($"Invalid path for {member}.", parameterName ?? member, exception);
        }
    }
}
