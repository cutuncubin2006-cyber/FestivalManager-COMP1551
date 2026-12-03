
using System.Text.Json;

namespace FestivalManager.Configuration;

/// <summary>Loads an operator-supplied connection string without hardcoding secrets.</summary>
public static class ConnectionSettings
{
    // Environment settings override files for automated deployment.
    // Search both the command working directory and the application folder.
    // The example JSON is not an authentication credential.
    // The user's real appsettings.json must remain outside the shared ZIP.
    public static string? Load()
    {
        // The environment override is useful for production and automated tests.
        var value = Environment.GetEnvironmentVariable("FESTIVAL_DB_CONNECTION");
        if (!string.IsNullOrWhiteSpace(value)) return value.Trim();

        // During `dotnet run`, the project directory is usually the CWD; when
        // launched from bin/Debug, the copied configuration is near the EXE.
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json"),
            Path.Combine(AppContext.BaseDirectory, "appsettings.json")
        };
        var path = candidates.FirstOrDefault(File.Exists);
        if (path is null) return null;

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (!document.RootElement.TryGetProperty("Database", out var db) ||
            !db.TryGetProperty("ConnectionString", out var setting))
            throw new FormatException("appsettings.json needs Database.ConnectionString.");
        return setting.GetString();
    }
}
