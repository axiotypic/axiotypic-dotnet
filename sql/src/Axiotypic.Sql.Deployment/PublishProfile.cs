// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;

namespace Axiotypic.Sql.Deployment;

/// <summary>A profile as an action uses it: its name and hash, which a verdict records, and its file.</summary>
internal sealed record PublishProfile(string Name, string Sha256, string Path)
{
    private const string Suffix = ".publish.xml";

    // A publish under any of these would go somewhere other than the target, or drop the target first.
    private static readonly string[] s_targetProperties = ["TargetConnectionString", "TargetDatabaseName", "TargetServerName"];

    /// <summary>The profile an environment is published under, copied to <paramref name="directory"/>.</summary>
    public static Task<PublishProfile> ForPublishAsync(SqlDeploymentSettings settings, string environment, string directory, CancellationToken cancellationToken) =>
        CopyAsync(Find(settings, environment).PublishProfile, "publish", directory, cancellationToken);

    /// <summary>The profile an environment's upgraded database is compared under, copied to <paramref name="directory"/>.</summary>
    public static Task<PublishProfile> ForReportAsync(SqlDeploymentSettings settings, string environment, string directory, CancellationToken cancellationToken) =>
        CopyAsync(Find(settings, environment).UpgradeComparisonProfile, "report", directory, cancellationToken);

    internal static EnvironmentSettings Find(SqlDeploymentSettings settings, string environment) =>
        settings.Environments.Count is 0 ? new EnvironmentSettings()
        : settings.Environments.TryGetValue(environment, out var found) ? found
        : throw new SqlDeploymentException(
            $"The settings name no environment '{environment}'. They name {string.Join(", ", settings.Environments.Keys.Order(StringComparer.Ordinal))}.");

    // The copy is what sqlpackage reads, so the profile that was hashed is the one that is used.
    private static async Task<PublishProfile> CopyAsync(string? source, string builtIn, string directory, CancellationToken cancellationToken)
    {
        byte[] bytes;
        string name;
        if (source is null)
        {
            var resource = typeof(PublishProfile).Assembly.GetManifestResourceStream($"Profiles.{builtIn}{Suffix}")!;
            await using (resource.ConfigureAwait(false))
            {
                using var buffer = new MemoryStream();
                await resource.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
                bytes = buffer.ToArray();
            }

            name = $"built-in {builtIn}";
        }
        else
        {
            if (!File.Exists(source))
            {
                throw new SqlDeploymentException($"No profile at {source}.");
            }

            bytes = await File.ReadAllBytesAsync(source, cancellationToken).ConfigureAwait(false);
            name = System.IO.Path.GetFileName(source);
            name = name.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase) ? name[..^Suffix.Length] : name;
        }

        Check(bytes, source ?? name);
        // A checkout can give one profile either line ending.
        var text = System.Text.Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n", StringComparison.Ordinal);
        var path = System.IO.Path.Combine(directory, $"{builtIn}{Suffix}");
        await File.WriteAllBytesAsync(path, bytes, cancellationToken).ConfigureAwait(false);
        return new PublishProfile(name, Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text))), path);
    }

    private static void Check(byte[] bytes, string where)
    {
        XDocument document;
        try
        {
            document = XDocument.Load(new MemoryStream(bytes));
        }
        catch (XmlException exception)
        {
            throw new SqlDeploymentException($"The profile {where} is not well-formed XML: {exception.Message}", exception);
        }

        foreach (var property in document.Descendants().Where(element => !element.HasElements))
        {
            if (s_targetProperties.Contains(property.Name.LocalName, StringComparer.OrdinalIgnoreCase))
            {
                throw new SqlDeploymentException($"The profile {where} sets {property.Name.LocalName}. The target comes from the request alone, so remove it.");
            }

            if (property.Name.LocalName.Equals("CreateNewDatabase", StringComparison.OrdinalIgnoreCase) &&
                property.Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                throw new SqlDeploymentException($"The profile {where} sets CreateNewDatabase, which drops the database it publishes to. Remove it.");
            }
        }
    }
}
