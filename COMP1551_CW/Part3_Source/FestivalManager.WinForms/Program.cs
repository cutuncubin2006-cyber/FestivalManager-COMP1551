

using FestivalManager.Business;
using FestivalManager.Configuration;
using FestivalManager.Data;
using MySqlConnector;

namespace FestivalManager.WinFormsApp;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Configure monitor-aware scaling before creating any desktop
        // controls. Visual styles and compatible text rendering settings
        // must also be applied before the main form is constructed.
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        try
        {
            // Read database configuration through the shared configuration
            // loader. Credentials belong in the local configuration or
            // environment, not in committed source or diagnostic text.
            string? connectionString = ConnectionSettings.Load();
            // Stop startup when no usable connection is configured. Give the
            // operator setup instructions rather than starting a desktop window
            // that cannot load real records.
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                MessageBox.Show(
                    "Database settings are missing.\n\nCopy appsettings.example.json to " +
                    "appsettings.json inside FestivalManager.WinForms, then set the " +
                    "festival_app password.\n\nDo not share the file with real credentials.",
                    "Connection settings required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Set the MySQL connector to report matched rows for updates. This
            // allows an edit with unchanged values to be distinguished from an
            // edit targeting a missing record.
            var builder = new MySqlConnectionStringBuilder(connectionString)
            {
                UseAffectedRows = false
            };
            // Open a short-lived connection to check that MySQL is reachable
            // before showing the application. Dispose it after the startup
            // check; repositories open their own connections for later
            // operations.
            using (var connection = new MySqlConnection(builder.ConnectionString))
            {
                connection.Open();
            }
            // Compose the business service with its concrete MySQL repository
            // after the connection check. Pass this service and the same
            // connection settings into the desktop shell.
            var service = new FestivalService(new MySqlPersonRepository(builder.ConnectionString));
            Application.Run(new MainForm(service, builder.ConnectionString));
        }
        // Report a database startup failure using the connector error number
        // and setup guidance. Avoid displaying connection-string contents or
        // credentials in the message.
        catch (MySqlException ex)
        {
            MessageBox.Show(
                $"MySQL connection failed (error {ex.Number}).\n\n" +
                "Confirm MySQL80 is running, festival_management exists, and the " +
                "festival_app password is correct.\n\nNo password is displayed here.",
                "Database unavailable", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            System.Text.Json.JsonException or FormatException or ArgumentException or InvalidOperationException)
        {
            MessageBox.Show(
                "Could not load the database configuration. Verify appsettings.json " +
                "and make sure it is valid JSON with Database.ConnectionString.",
                "Configuration error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
