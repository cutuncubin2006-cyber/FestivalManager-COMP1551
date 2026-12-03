// ============================================================================

// Coursework module: COMP1551 Application Development, Term 1 2026–27.
// Architectural responsibility: Safe output serialization and CSV spreadsheet protection.

// ============================================================================

using System.Globalization;
using System.Text;
using FestivalManager.Models;

namespace FestivalManager.Business;

/// <summary>
/// Optional CSV export. It does not connect to the DB: the service returns
/// model objects, then this helper serializes a safe, Excel-friendly file.
/// </summary>
public static class CsvExporter
{
    // Used for explicit overwrite confirmation before export begins.
    // Probe the destination without opening or modifying it.
    // The controller asks for confirmation if the file already exists.
    public static bool TargetExists(string path) => File.Exists(path);

    // Every value is CSV-quoted to preserve commas and line breaks.
    // UTF-8 with BOM improves readability in Windows spreadsheet tools.
    // No SQL is executed by this serializer; it receives model objects.

    public static void Export(string path, IReadOnlyList<FestivalPerson> people)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new FestivalValidationException("Enter a destination file path.");

        var builder = new StringBuilder();
        builder.AppendLine("PersonID,Name,Telephone,Email,Role,RoleDetails");
        foreach (var person in people)
        {
            var values = new[]
            {
                person.PersonId.ToString(CultureInfo.InvariantCulture),
                person.Name, person.Telephone, person.Email,
                person.Role.ToString(), person.Detail
            };
            builder.AppendLine(string.Join(",", values.Select(Escape)));
        }

        // UTF-8 BOM helps Excel open non-ASCII names correctly on Windows.
        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(true));
    }
    // CSV injection is different from SQL injection: spreadsheet software
    // can evaluate leading =, +, -, or @ as formulas on opening.
    // Prefix suspicious cells with an apostrophe before standard quoting.
    // Embedded quotation marks are doubled per RFC 4180 conventions.
    private static string Escape(string value)
    {
        // Spreadsheet formula injection protection for cells beginning with
        // =, +, -, @ or control-space followed by a formula indicator.
        var trimmed = value.TrimStart();
        if (trimmed.Length > 0 && "=+-@".Contains(trimmed[0]))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
