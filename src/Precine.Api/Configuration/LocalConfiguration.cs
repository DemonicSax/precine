using System.Text.Json;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;

namespace Precine.Configuration;

// Linked into ServerHost so its preflight and the API use identical configuration rules.
public static class LocalConfiguration
{
    public static string LegacySettingsPath => Environment.GetEnvironmentVariable("PRECINE_SETTINGS_FILE")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Precine", "server-settings.json");

    public static void Load(ConfigurationManager configuration, string applicationDirectory, string environment, string legacySettingsPath)
    {
        // Tests must never inherit a developer's database or signing keys.
        if (environment == "Testing") return;
        try
        {
            if (File.Exists(legacySettingsPath))
            {
                var saved = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(legacySettingsPath))
                    ?? throw new JsonException();
                foreach (var key in new[] { "Auth__Employee__SigningKey", "Auth__Customer__SigningKey", "PRECINE_API_URL" })
                {
                    var configurationKey = key.Replace("__", ":");
                    if (configuration[configurationKey] == null && saved.TryGetValue(key, out var value))
                        configuration[configurationKey] = value;
                }
            }
            // Local values deliberately override stale environment variables. Legacy DB credentials are never loaded.
            configuration.AddJsonFile(Path.Combine(applicationDirectory, "appsettings.Local.json"), optional: true, reloadOnChange: false);
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or IOException or UnauthorizedAccessException or FormatException)
        {
            throw new InvalidOperationException("Cannot read local JSON configuration. Check JSON syntax and file permissions; credentials are not logged.");
        }
    }

    public static string ConnectionString(IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("Precine");
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("Missing ConnectionStrings:Precine. Configure src/Precine.Api/appsettings.Local.json (or environment/user secrets when no local file is present).");
        try
        {
            var parsed = new MySqlConnectionStringBuilder(connection);
            if (string.IsNullOrWhiteSpace(parsed.Server) || string.IsNullOrWhiteSpace(parsed.Database) || string.IsNullOrWhiteSpace(parsed.UserID))
                throw new ArgumentException();
            return connection;
        }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException)
        {
            throw new InvalidOperationException("Invalid ConnectionStrings:Precine. Check Server, Port, Database and User ID; credentials are not logged.");
        }
    }

    public static string MySqlFailure(int code) => $"MySQL connection failed (code {code}): " + (code switch
    {
        1045 => "Incorrect login details or the account is not allowed from this host.",
        1049 => "Database does not exist. Check the configured Database name.",
        2003 or 2002 or 1042 or 0 => "Cannot connect to MySQL Server. Check the service, Server and Port.",
        _ => "Check server availability, account permissions and the existing database."
    }) + " No migration, seed or reset was attempted; credentials are not logged.";
}
