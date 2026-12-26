// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>What a connection string may sign in with, and what is taken from it.</summary>
public sealed class SignInTests
{
    [Fact]
    public void A_connection_string_leads_only_to_the_target()
    {
        var signIn = SqlSignIn.FromConnectionString("Server=elsewhere;Failover Partner=another;Failover Partner SPN=spn;Database=other;AttachDbFilename=other.mdf;User ID=deployer;Password=secret;Encrypt=Strict");

        var connection = new SqlConnectionStringBuilder(signIn.ConnectionString("server", "shop"));

        Assert.Equal(("server", "shop", "", "", ""), (connection.DataSource, connection.InitialCatalog, connection.FailoverPartner, connection.FailoverPartnerSPN, connection.AttachDBFilename));
        Assert.Equal(("deployer", "secret", SqlConnectionEncryptOption.Strict), (connection.UserID, connection.Password, connection.Encrypt));
    }

    [Theory]
    [InlineData("Active Directory Default")]
    [InlineData("Active Directory Managed Identity")]
    [InlineData("ActiveDirectoryWorkloadIdentity")]
    public void A_sign_in_that_nothing_here_provides_is_refused_before_it_is_used(string authentication) =>
        Assert.Contains("there is no provider here", Assert.Throws<SqlDeploymentException>(() => SqlSignIn.FromConnectionString($"Authentication={authentication}")).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("Integrated Security=true")]
    [InlineData("Authentication=Sql Password;User ID=deployer;Password=secret")]
    public void A_sign_in_that_the_client_itself_provides_is_kept(string connectionString) =>
        Assert.Contains("Initial Catalog=shop", SqlSignIn.FromConnectionString(connectionString).ConnectionString("server", "shop"), StringComparison.Ordinal);

    [Fact]
    public void A_password_is_redacted_even_when_a_response_file_quotes_a_quoted_connection_string()
    {
        var signIn = SqlSignIn.FromConnectionString(new SqlConnectionStringBuilder { Password = "first'\"last" }.ConnectionString);
        var argument = SqlPackage.EncodeResponseArgument(signIn.ConnectionString("server", "shop"));

        Assert.Contains("***", signIn.Redact(argument), StringComparison.Ordinal);
        Assert.DoesNotContain("first", signIn.Redact(argument), StringComparison.Ordinal);
        Assert.DoesNotContain("last", signIn.Redact(argument), StringComparison.Ordinal);
    }

    [Fact]
    public void A_password_is_redacted_on_each_line_of_output()
    {
        var signIn = SqlSignIn.FromConnectionString(new SqlConnectionStringBuilder { Password = "first\r\nsecond\nthird" }.ConnectionString);

        Assert.Equal("Password=***", signIn.Redact("Password=first"));
        Assert.Equal("***", signIn.Redact("second"));
        Assert.Equal("***.", signIn.Redact("third."));
    }
}
