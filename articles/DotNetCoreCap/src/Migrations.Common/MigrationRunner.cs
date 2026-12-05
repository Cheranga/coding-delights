using System.Reflection;
using DbUp;
using Microsoft.Data.SqlClient;

namespace Migrations.Common;

/// <summary>Runs a service's embedded DbUp scripts against its configured database.</summary>
public static class MigrationRunner
{
    /// <summary>Creates the target database if necessary and applies pending scripts.</summary>
    /// <param name="connectionString">The database connection string.</param>
    /// <param name="sqlPassword">The SQL Server password to add to the connection string.</param>
    /// <param name="scriptsAssembly">The assembly containing the service's embedded SQL scripts.</param>
    /// <returns>Zero on success; otherwise, a nonzero exit code.</returns>
    public static int Run(string? connectionString, string? sqlPassword, Assembly scriptsAssembly)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Console.Error.WriteLine("connection string is required");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(sqlPassword))
        {
            Console.Error.WriteLine("Password is required");
            return 1;
        }

        SqlConnectionStringBuilder connection;
        try
        {
            connection = new SqlConnectionStringBuilder(connectionString);
            connection.Password = sqlPassword;
            connectionString = connection.ConnectionString;
        }
        catch (ArgumentException)
        {
            Console.Error.WriteLine("The supplied connection string is not a valid SQL Server connection string.");
            return 1;
        }

        try
        {
            EnsureDatabase.For.SqlDatabase(connectionString);
            var result = DeployChanges
                .To.SqlDatabase(connectionString)
                .WithScriptsEmbeddedInAssembly(scriptsAssembly)
                .JournalToSqlTable("dbo", "SchemaVersions")
                .WithTransactionPerScript()
                .LogToConsole()
                .Build()
                .PerformUpgrade();
            if (!result.Successful)
            {
                Console.Error.WriteLine($"Database migration failed: {result.Error}");
                return 1;
            }

            Console.WriteLine("Database migrations successful");
            return 0;
        }
        catch (SqlException exception)
        {
            Console.Error.WriteLine($"Error occurred when migrating the database: {exception.Message}");
            return 1;
        }
    }
}
