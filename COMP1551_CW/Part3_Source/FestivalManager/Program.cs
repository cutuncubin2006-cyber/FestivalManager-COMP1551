// ============================================================================

// Coursework module: COMP1551 Application Development, Term 1 2026–27.
// Architectural responsibility: Application composition, configuration and startup error reporting.

// ============================================================================

using FestivalManager.Business;
using FestivalManager.Configuration;
using FestivalManager.Controllers;
using FestivalManager.Data;
using FestivalManager.Views;
using MySqlConnector;

// Application composition root. Real dependencies are assembled here; the
// Controller only knows the View and Service, never a MySQL connection.
Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("COMP1551 | MUSIC FESTIVAL MANAGEMENT SYSTEM");

// Do not embed passwords in source code, screenshots, or a submission ZIP.
// Instructions in README explain how to create a restricted database user.
string? connectionString;
try { connectionString = ConnectionSettings.Load(); }
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
    System.Text.Json.JsonException or FormatException or InvalidOperationException)
{
    Console.Error.WriteLine("Could not read appsettings.json. Check its JSON structure and access permissions.");
    return 4;
}
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine("No database connection is configured.");
    Console.Error.WriteLine("Copy appsettings.example.json to appsettings.json and set credentials, or set FESTIVAL_DB_CONNECTION.");
    return 1;
}

try
{
    var builder = new MySqlConnectionStringBuilder(connectionString)
    {
        // UPDATE should count matched rows, including no-change edits.
        UseAffectedRows = false
    };

    // Test connectivity before showing the interactive main menu.
    using (var connection = new MySqlConnection(builder.ConnectionString))
    {
        connection.Open();
        Console.WriteLine("Database connection established.");
    }

    var repository = new MySqlPersonRepository(builder.ConnectionString);
    var service = new FestivalService(repository);
    var controller = new FestivalController(service, new ConsoleView());
    controller.Run();
    return 0;
}
catch (MySqlException ex)
{
    Console.Error.WriteLine($"Cannot connect to MySQL ({ex.Number}).");
    Console.Error.WriteLine("Verify MySQL, database permissions, scripts and connection settings.");
    return 2;
}
catch (ArgumentException)
{
    Console.Error.WriteLine("The connection string is invalid. See the README.");
    return 3;
}
