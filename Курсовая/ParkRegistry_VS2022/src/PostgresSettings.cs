using System.Text.Json;
using Npgsql;

namespace ParkRegistry;

internal sealed class PostgresSettings
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5432;
    public string Database { get; set; } = "park_registry";
    public string Username { get; set; } = "postgres";
    public string Password { get; set; } = "";

    public static string? ReadConnection()
    {
        var env = Environment.GetEnvironmentVariable("PARK_POSTGRES");
        if (!string.IsNullOrWhiteSpace(env))
            return env;
        var path = Path.Combine(AppContext.BaseDirectory, "postgres.json");
        if (!File.Exists(path))
            return null;
        var file = JsonSerializer.Deserialize<PostgresSettings>(File.ReadAllText(path));
        if (file is not { Enabled: true })
            return null;
        return new NpgsqlConnectionStringBuilder
        {
            Host = file.Host, Port = file.Port, Database = file.Database,
            Username = file.Username, Password = file.Password,
            Timeout = 5, CommandTimeout = 12
        }.ConnectionString;
    }

    public static string TestConnection()
    {
        var raw = Environment.GetEnvironmentVariable("PARK_POSTGRES_TEST")
            ?? throw new InvalidOperationException("Set PARK_POSTGRES_TEST for a disposable database.");
        var connection = new NpgsqlConnectionStringBuilder(raw);
        if (connection.Host is not ("127.0.0.1" or "localhost") ||
            connection.Database?.StartsWith("park_test_", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("The test expects a local database with prefix park_test_.");
        return connection.ConnectionString;
    }
}
