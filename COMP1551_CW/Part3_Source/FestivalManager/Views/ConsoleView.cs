// ============================================================================

// Coursework module: COMP1551 Application Development, Term 1 2026–27.
// Architectural responsibility: All visible prompts, menus and text formatting.

// ============================================================================

using System.Globalization;
using FestivalManager.Business;
using FestivalManager.Models;

// Console presentation details:
// - The core five actions stay visible even when optional features are added.
// - TryParse loops protect against invalid whole numbers and decimals.
// - InvariantCulture allows reproducible examples for a mixed-language team.
// - Blank edits keep old values, but blank new-record entries remain invalid.
// - View methods receive domain objects and do not require database types.
// - Polymorphic Detail centralises role-dependent output formatting.

namespace FestivalManager.Views;

/// <summary>
/// MVC View: prompts, menus and formatted output only. No SQL or persistence
/// calls appear in this class; the Controller handles each menu selection.
/// </summary>
public sealed class ConsoleView
{
    // A fixed-width heading helps an operator recognise each action.
    // This method does not know about storage or validation state.
    public void Title(string title)
    {
        Console.WriteLine();
        Console.WriteLine(new string('=', 72));
        Console.WriteLine(title);
        Console.WriteLine(new string('=', 72));
    }
    // Core options 1-5 match the assignment numbering.
    // Optional commands 6-9 are visually labelled as extensions.
    // Zero exits the long-running menu loop.
    public void Menu()
    {
        Title("THREE-DAY MUSIC FESTIVAL | PEOPLE MANAGEMENT");
        Console.WriteLine(" 1. Add a person");
        Console.WriteLine(" 2. View all people");
        Console.WriteLine(" 3. View people by role");
        Console.WriteLine(" 4. Edit a person by PersonID");
        Console.WriteLine(" 5. Delete a person by PersonID");
        Console.WriteLine(" 6. Search by name or email [extension]");
        Console.WriteLine(" 7. Sort by name [extension]");
        Console.WriteLine(" 8. Cost summary [extension]");
        Console.WriteLine(" 9. Export CSV [extension]");
        Console.WriteLine(" 0. Exit");
    }
    // The optional current value is used when editing records.
    // An empty response keeps the old text only when an old value exists.
    // New records receive an empty string, which models/services reject.
    public string Ask(string question, string? current = null)
    {
        Console.Write(current is null ? $"{question}: " : $"{question} [{current}]: ");
        // Ctrl+Z/EOF must stop the menu rather than cause an infinite retry loop.
        var raw = Console.ReadLine() ?? throw new EndOfStreamException("Input stream closed.");
        var answer = raw.Trim();
        return answer.Length == 0 && current is not null ? current : answer;
    }
    // TryParse avoids exceptions on letters or malformed numbers.
    // Invariant culture keeps IDs portable between Windows locales.
    // The loop repeats until an actual integer is entered.
    public int AskInt(string question, int? current = null)
    {
        while (true)
        {
            var input = Ask(question, current?.ToString(CultureInfo.InvariantCulture));
            if (int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out var result)) return result;
            ShowMessage("Enter a valid whole number.");
        }
    }
    // Amounts are parsed as decimal rather than floating point.
    // This avoids binary rounding artefacts for fee and wage values.
    // A dot decimal separator is displayed in error guidance.
    public decimal AskDecimal(string question, decimal? current = null)
    {
        while (true)
        {
            var input = Ask(question, current?.ToString(CultureInfo.InvariantCulture));
            if (decimal.TryParse(input, NumberStyles.AllowDecimalPoint |
                NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var result)
                && decimal.Round(result, 2) == result)
                return result;
            ShowMessage("Enter a valid number with at most two decimal places (example: 250.50).");
        }
    }
    // Only y/yes and n/no are accepted; ambiguous text repeats.
    // The method returns false on a clear negative answer.
    // A destructive action must never assume confirmation.
    public bool Confirm(string question)
    {
        while (true)
        {
            var answer = Ask($"{question} (y/n)").ToLowerInvariant();
            if (answer is "y" or "yes") return true;
            if (answer is "n" or "no") return false;
            ShowMessage("Please answer y or n.");
        }
    }
    public void ShowMessage(string message) => Console.WriteLine(message);
    // Polymorphic Detail produces role-specific output without casts.
    // Every person still shows stable ID and contact information.
    // This is an OOP demonstration point for the spoken video.
    public void ShowPerson(FestivalPerson person)
    {
        // Runtime polymorphism selects the appropriate Role and Detail fields.
        Console.WriteLine($"ID: {person.PersonId} | {person.Name} | {person.Role}");
        Console.WriteLine($"  Telephone: {person.Telephone} | Email: {person.Email}");
        Console.WriteLine($"  {person.Detail}");
    }
    // An empty list produces a friendly message, not a blank screen.
    // Every item is rendered through the single ShowPerson method.
    // The count helps verify seeded rows and filters.
    public void ShowPeople(IReadOnlyList<FestivalPerson> people)
    {
        if (people.Count == 0)
        {
            ShowMessage("No matching records were found.");
            return;
        }
        ShowMessage($"Records found: {people.Count}");
        foreach (var person in people) ShowPerson(person);
    }
    // The estimate period is explicit: weekly wages, not festival days.
    // Separated monetary totals avoid accidentally adding unlike costs.
    // People counts cross-check the query results.
    public void ShowCostSummary(CostSummary data)
    {
        Title("COST SUMMARY (ESTIMATES)");
        ShowMessage($"People: {data.PeopleCount}; performers: {data.PerformerCount}; " +
            $"crew: {data.CrewCount}; vendors: {data.VendorCount}");
        ShowMessage($"Total performer fees: {data.PerformerFees:0.00}");
        ShowMessage($"Crew estimate for ONE working week: {data.WeeklyCrewEstimate:0.00}");
        ShowMessage("NOTE: Weekly crew estimate is NOT a 3-day festival payroll estimate.");
    }
}
