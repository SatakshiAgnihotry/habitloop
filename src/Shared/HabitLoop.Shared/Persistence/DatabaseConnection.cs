using System.Data.Common;
using Microsoft.Extensions.Configuration;

namespace HabitLoop.Shared.Persistence;

/// <summary>
/// Lets a service get its Postgres connection string from parts instead of one string.
/// Needed on AWS: RDS keeps the master password in a Secrets Manager secret with separate <c>username</c> and
/// <c>password</c> fields, and ECS can inject one field per environment variable, but not a whole connection
/// string built from them.
///
/// Rule: if <c>ConnectionStrings:Default</c> is set (Docker Compose, tests), it is used as it is. Otherwise, when
/// <c>Database:Host</c> is set, the string is built from <c>Database:Host</c>, <c>Port</c> (5432), <c>Name</c>,
/// <c>Username</c>, <c>Password</c> and <c>SslMode</c> (<c>Require</c>; RDS for PostgreSQL 15+ only accepts SSL).
/// </summary>
public static class DatabaseConnection
{
    public const string SectionName = "Database";

    /// <summary>Returns the built connection string, or null when there is nothing to build (or nothing needed).</summary>
    public static string? BuildFromParts(IConfiguration configuration)
    {
        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")))
            return null;

        var section = configuration.GetSection(SectionName);
        var host = section["Host"];
        if (string.IsNullOrWhiteSpace(host))
            return null;

        var missing = new[] { "Name", "Username", "Password" }.Where(key => string.IsNullOrWhiteSpace(section[key])).ToList();
        if (missing.Count > 0)
            throw new InvalidOperationException(
                $"Database:Host is set, so these must be set too: {string.Join(", ", missing.Select(k => $"Database:{k}"))}.");

        var builder = new DbConnectionStringBuilder
        {
            ["Host"] = host.Trim(),
            ["Port"] = string.IsNullOrWhiteSpace(section["Port"]) ? "5432" : section["Port"]!.Trim(),
            ["Database"] = section["Name"]!.Trim(),
            ["Username"] = section["Username"],
            ["Password"] = section["Password"],
            ["SSL Mode"] = string.IsNullOrWhiteSpace(section["SslMode"]) ? "Require" : section["SslMode"]!.Trim(),
        };
        return builder.ConnectionString;
    }

    /// <summary>Adds <c>ConnectionStrings:Default</c> to the configuration when it can be built from parts.</summary>
    public static void Apply(IConfigurationManager configuration)
    {
        var built = BuildFromParts(configuration);
        if (built is not null)
            configuration.AddInMemoryCollection([new KeyValuePair<string, string?>("ConnectionStrings:Default", built)]);
    }
}
