// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security;
using System.Text.Json;
using Axiotypic.Processes;
using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// How to sign in to a server: with a connection string's credentials or with a Microsoft Entra access token. It
/// remembers every secret it has used, so that messages and logs can have them removed.
/// </summary>
public sealed class SqlSignIn
{
    private readonly Func<CancellationToken, Task<string>>? _getToken;
    private readonly SqlConnectionStringBuilder? _credentials;
    private readonly List<string> _secrets = [];

    private SqlSignIn(Func<CancellationToken, Task<string>>? getToken, SqlConnectionStringBuilder? credentials)
    {
        _getToken = getToken;
        _credentials = credentials;
        AddSecret(credentials?.Password);
    }

    /// <summary>
    /// Signs in with a connection string's credentials and options, such as
    /// <c>Integrated Security=true;TrustServerCertificate=true</c>. Its server, failover partner and database are not used.
    /// </summary>
    /// <param name="connectionString">
    /// The connection string. An <c>Authentication</c> of Microsoft Entra's needs the package
    /// <c>Microsoft.Data.SqlClient.Extensions.Azure</c> in the application, or a provider of its own.
    /// </param>
    /// <exception cref="SqlDeploymentException">
    /// The connection string cannot be read, or it signs in with Microsoft Entra and nothing provides that.
    /// </exception>
    public static SqlSignIn FromConnectionString(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        SqlConnectionStringBuilder credentials;
        try
        {
            credentials = new SqlConnectionStringBuilder(connectionString);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or KeyNotFoundException)
        {
            // The parser's message can quote the string, so it is neither repeated nor kept as the cause.
            throw new SqlDeploymentException("The connection string could not be read.");
        }

        // SqlClient has these sign-ins in a package of their own, and says so only once it connects.
        if (credentials.Authentication is not (SqlAuthenticationMethod.NotSpecified or SqlAuthenticationMethod.SqlPassword) &&
            SqlAuthenticationProvider.GetProvider(credentials.Authentication) is null)
        {
            throw new SqlDeploymentException(
                $"The connection string signs in with {credentials.Authentication}, for which there is no provider here. Sign in with the Azure CLI's account or an access token instead.");
        }

        // Each would lead to another database than the target.
        foreach (var keyword in (string[])["Failover Partner", "Failover Partner SPN", "AttachDbFilename"])
        {
            _ = credentials.Remove(keyword);
        }

        return new SqlSignIn(null, credentials);
    }

    /// <summary>Signs in with an access token.</summary>
    /// <param name="accessToken">The token. A publish that outlives it fails, so give a long one a provider instead.</param>
    public static SqlSignIn FromAccessToken(string accessToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        return FromAccessTokenProvider(_ => Task.FromResult(accessToken));
    }

    /// <summary>
    /// Signs in with a token taken before each action. A publish can outlast a token, and it must still confirm and
    /// record what it did.
    /// </summary>
    /// <param name="getAccessToken">Returns a nonempty token that is valid now. Concurrent actions can call it at the same time.</param>
    public static SqlSignIn FromAccessTokenProvider(Func<CancellationToken, Task<string>> getAccessToken)
    {
        ArgumentNullException.ThrowIfNull(getAccessToken);
        return new SqlSignIn(getAccessToken, null);
    }

    /// <summary>Signs in as the Azure CLI's current account. It takes a token from <c>az</c> before each action.</summary>
    public static SqlSignIn FromAzureCli() => new(GetAzureCliTokenAsync, null);

    // A sign-in can be shared. Each action keeps its own token even while another action takes one.
    internal async Task<string?> GetTokenAsync(CancellationToken cancellationToken)
    {
        if (_getToken is null)
        {
            return null;
        }

        var token = await _getToken(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new SqlDeploymentException("The sign-in provider returned an empty access token.");
        }

        AddSecret(token);
        return token;
    }

    internal string ConnectionString(string server, string database) =>
        new SqlConnectionStringBuilder(_credentials?.ConnectionString ?? "") { DataSource = server, InitialCatalog = database, Pooling = false }.ConnectionString;

    internal string Redact(string text)
    {
        lock (_secrets)
        {
            foreach (var secret in _secrets)
            {
                text = text.Replace(secret, "***", StringComparison.Ordinal);
            }
        }

        return text;
    }

    // Keeps the secret as it is and as a connection string, a response file, JSON and XML would write it, longest
    // first, so that no form is left partly replaced.
    private void AddSecret(string? secret)
    {
        if (string.IsNullOrEmpty(secret))
        {
            return;
        }

        var quoted = secret.Replace("\"", "\"\"", StringComparison.Ordinal);
        var forms = new HashSet<string>(StringComparer.Ordinal)
        {
            secret,
            quoted,
            secret.Replace("'", "''", StringComparison.Ordinal),
            SqlPackage.EscapeResponseQuotes(secret),
            SqlPackage.EscapeResponseQuotes(quoted),
            JsonEncodedText.Encode(secret).ToString(),
            SecurityElement.Escape(secret),
        };
        // The process runner redacts each line separately.
        if (secret.AsSpan().ContainsAny('\r', '\n'))
        {
            foreach (var form in forms.ToArray())
            {
                forms.UnionWith(form.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
            }
        }

        lock (_secrets)
        {
            forms.ExceptWith(_secrets);
            _secrets.AddRange(forms);
            _secrets.Sort(static (left, right) => right.Length.CompareTo(left.Length));
        }
    }

    private static async Task<string> GetAzureCliTokenAsync(CancellationToken cancellationToken)
    {
        string[] arguments = ["account", "get-access-token", "--resource", "https://database.windows.net/", "--query", "accessToken", "--output", "tsv"];
        ProcessTextResult result;
        try
        {
            // The Azure CLI is a batch file on Windows, which only a command shell starts. The shell looks in its own
            // directory before the path, so it starts in one that only an administrator can write to.
            var command = OperatingSystem.IsWindows()
                ? new ProcessCommand(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/d", "/c", "az", .. arguments])
                {
                    WorkingDirectory = Environment.SystemDirectory,
                    Encoding = SqlPackage.ConsoleEncoding,
                }
                : new ProcessCommand("az", arguments);
            result = await new ProcessRunner().RunAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch (ProcessStartException exception)
        {
            throw new SqlDeploymentException("The Azure CLI (az) could not be started. Install it, or sign in another way.", exception);
        }

        var token = result.StandardOutput.Trim();
        return result.ExitCode is 0 && token.Length > 0
            ? token
            : throw new SqlDeploymentException($"az account get-access-token failed (exit code {result.ExitCode}): {result.StandardError.Trim()} Sign in with az login.");
    }
}
