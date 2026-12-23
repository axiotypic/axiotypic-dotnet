// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// SQL Server's <c>contained database authentication</c> option. While it is off, a partially contained database cannot
/// be created or altered (Msg 12824). A new SQL Server container has it off.
/// </summary>
internal static class ContainedAuthentication
{
    public const string Option = "contained database authentication";

    /// <summary>
    /// Turns the option on when it is off, and says whether it did. Azure SQL Database has no such option, and always
    /// allows contained users.
    /// </summary>
    /// <exception cref="SqlDeploymentException">It is off and could not be turned on.</exception>
    public static async Task<bool> EnsureOnAsync(SqlServerTarget master, CancellationToken cancellationToken)
    {
        var connection = await master.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            using (var read = connection.CreateCommand())
            {
                read.CommandText = $"""
                    select case when cast(serverproperty('EngineEdition') as int) = 5 then 1
                        else (select cast(value_in_use as int) from sys.configurations where name = N'{Option}') end;
                    """;
                if (await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is 1)
                {
                    return false;
                }
            }

            try
            {
                using var enable = connection.CreateCommand();
                enable.CommandText = $"exec sys.sp_configure N'{Option}', 1; reconfigure;";
                _ = await enable.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (SqlException exception)
            {
                throw new SqlDeploymentException($"'{Option}' is off on {master.Server}, and turning it on failed: {exception.Message}");
            }

            return true;
        }
    }
}
