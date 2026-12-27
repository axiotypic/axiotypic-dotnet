// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>How to run sqlpackage.</summary>
public sealed record SqlPackageSettings
{
    /// <summary>
    /// The program to start: a name to find on the path, or a full path. In a settings file, a relative path starts at
    /// the file's directory. The default finds sqlpackage on the path. To use the version in a .NET tool manifest, set it
    /// to <c>dotnet</c> and <see cref="Arguments"/> to <c>tool</c>, <c>run</c>, <c>sqlpackage</c>, <c>--</c>.
    /// </summary>
    public string FileName { get; init; } = "sqlpackage";

    /// <summary>The arguments that come before sqlpackage's own.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>The directory to start it in, or <see langword="null"/> for the current one.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>
    /// The <c>/p:</c> and <c>/v:</c> arguments every action takes. sqlpackage ignores array-valued properties such
    /// as <c>ExcludeObjectTypes</c> in a profile file, so they belong here.
    /// </summary>
    public IReadOnlyList<string> Properties { get; init; } = ["/p:ExcludeObjectTypes=Users;RoleMembership", "/p:CommandTimeout=300"];

    internal void Validate()
    {
        SqlDeploymentSettings.Require(!string.IsNullOrWhiteSpace(FileName), "no sqlpackage program is named.");
        // It is given the database's credentials, so the current directory must not decide what it is.
        SqlDeploymentSettings.Require(
            Path.GetFileName(FileName) == FileName || Path.IsPathFullyQualified(FileName),
            $"the sqlpackage program '{FileName}' is a relative path, which would start at the current directory. Give its full path, or a name to find on the path.");
        SqlDeploymentSettings.Require(Arguments.All(argument => argument is not null), "a sqlpackage argument is null.");
        foreach (var property in Properties)
        {
            SqlDeploymentSettings.Require(
                property is not null && (property.StartsWith("/p:", StringComparison.OrdinalIgnoreCase) || property.StartsWith("/v:", StringComparison.OrdinalIgnoreCase)),
                $"the sqlpackage property '{property}' is not a /p: or /v: argument.");
            if (!property.StartsWith("/p:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = property.AsSpan(3);
            var end = name.IndexOf('=');
            name = (end < 0 ? name : name[..end]).Trim();
            SqlDeploymentSettings.Require(
                !name.Equals("CreateNewDatabase", StringComparison.OrdinalIgnoreCase),
                "CreateNewDatabase would drop the database it publishes to.");
            SqlDeploymentSettings.Require(
                !name.Equals("BlockOnPossibleDataLoss", StringComparison.OrdinalIgnoreCase),
                "BlockOnPossibleDataLoss follows from each request's data-loss allowance, and sqlpackage refuses a property given twice.");
        }
    }
}
