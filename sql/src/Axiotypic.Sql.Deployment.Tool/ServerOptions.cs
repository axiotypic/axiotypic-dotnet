// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary>
/// The options every command has: the settings, the server and how to sign in. A secret is never an option's value,
/// because other processes can read a command line. An option names the environment variable that holds it.
/// </summary>
internal sealed class ServerOptions
{
    private readonly Option<string?> _settings = new("--settings") { Description = "The settings file. Without one, the defaults apply." };
    private readonly Option<string> _server = new("--server") { Description = "The server.", Required = true };
    private readonly Option<string?> _connectionStringEnv = new("--connection-string-env") { Description = "Sign in with the credentials and options of the connection string in this environment variable. Its server and database are not used." };
    private readonly Option<string?> _accessTokenEnv = new("--access-token-env") { Description = "Sign in with the Microsoft Entra access token in this environment variable." };
    private readonly Option<bool> _azureCli = new("--azure-cli") { Description = "Sign in as the Azure CLI's current account." };

    public void AddTo(Command command)
    {
        command.Options.Add(_server);
        command.Options.Add(_connectionStringEnv);
        command.Options.Add(_accessTokenEnv);
        command.Options.Add(_azureCli);
        command.Options.Add(_settings);
        command.Validators.Add(result =>
        {
            // Read a value only after it has parsed. An explicit --azure-cli false does not select a sign-in.
            var azureCli = result.GetResult(_azureCli) is { } azure && !azure.Errors.Any() && azure.GetValueOrDefault<bool>();
            Option[] options = [_connectionStringEnv, _accessTokenEnv];
            if (options.Count(option => result.GetResult(option) is { Implicit: false }) + (azureCli ? 1 : 0) != 1)
            {
                result.AddError($"Give one of {_connectionStringEnv.Name}, {_accessTokenEnv.Name} and {_azureCli.Name}.");
            }
        });
    }

    public async Task<SqlDeploymentSettings> SettingsAsync(ParseResult parsed, CancellationToken cancellationToken) =>
        parsed.GetValue(_settings) is { } path
            ? await SqlDeploymentSettings.LoadAsync(path, cancellationToken).ConfigureAwait(false)
            : new SqlDeploymentSettings();

    public string Server(ParseResult parsed) => parsed.GetValue(_server)!;

    public SqlSignIn SignIn(ParseResult parsed) =>
        parsed.GetValue(_connectionStringEnv) is { } connectionString ? SqlSignIn.FromConnectionString(Variable(connectionString))
        : parsed.GetValue(_accessTokenEnv) is { } token ? SqlSignIn.FromAccessToken(Variable(token))
        : parsed.GetValue(_azureCli) ? SqlSignIn.FromAzureCli()
        : throw new SqlDeploymentException("No sign-in was selected.");

    private static string Variable(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new SqlDeploymentException($"The environment variable {name} is not set.");
}
