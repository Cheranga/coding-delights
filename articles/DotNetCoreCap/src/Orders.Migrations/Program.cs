using System.Reflection;
using Microsoft.Extensions.Configuration;
using Migrations.Common;

var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();

return MigrationRunner.Run(
    configuration.GetConnectionString("Orders"),
    configuration["Migrations:SqlPassword"],
    Assembly.GetExecutingAssembly()
);
