using System.Text.Json;
using Npgsql;

namespace ParkRegistry;

internal sealed class PostgresSettings
{
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5432;
    public string Database { get; set; } = "park_registry";
    public string? Schema { get; set; }
    public string Username { get; set; } = "postgres";
    public string Password { get; set; } = "";

    public static string ReadConnection()
    {
        try
        {
            var env = Environment.GetEnvironmentVariable("PARK_POSTGRES");
            if (!string.IsNullOrWhiteSpace(env))
                return Validate(new NpgsqlConnectionStringBuilder(env));

            var path = Path.Combine(AppContext.BaseDirectory, "postgres.json");
            var file = JsonSerializer.Deserialize<PostgresSettings>(File.ReadAllText(path))
                ?? throw new JsonException();
            var settings = new NpgsqlConnectionStringBuilder
            {
                Host = file.Host, Port = file.Port, Database = file.Database,
                Username = file.Username, Password = file.Password,
                Timeout = 5, CommandTimeout = 8
            };
            if (file.Schema is not null)
            {
                if (string.IsNullOrWhiteSpace(file.Schema))
                    throw new ArgumentException();
                using var identifiers = new NpgsqlCommandBuilder();
                settings.SearchPath = identifiers.QuoteIdentifier(file.Schema);
            }
            return Validate(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or FormatException)
        {
            throw new RuleException(503, "Проверьте настройки PostgreSQL в postgres.json или PARK_POSTGRES.");
        }
    }

    private static string Validate(NpgsqlConnectionStringBuilder settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Host) || string.IsNullOrWhiteSpace(settings.Database)
            || string.IsNullOrWhiteSpace(settings.Username))
            throw new ArgumentException();
        return settings.ConnectionString;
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
