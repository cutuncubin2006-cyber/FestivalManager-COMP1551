// ============================================================================

// Coursework module: COMP1551 Application Development, Term 1 2026–27.
// Architectural responsibility: Interactive workflow orchestration and menu action selection.

// ============================================================================

using FestivalManager.Business;
using FestivalManager.Models;
using FestivalManager.Views;

// Controller interaction contract:
// - The view asks questions and prints messages; the service makes decisions.
// - The controller assembles a concrete role object from prompted values.
// - Add/Edit/Delete do not use SQL and do not open MySQL connections.
// - File existence and export are delegated to business utilities.
// - Unrecoverable setup mistakes are reported at application startup.
// - Each menu action is caught separately so validation failures are local.
// - Delete requires a specific user confirmation before service invocation.

namespace FestivalManager.Controllers;

/// <summary>
/// MVC Controller: converts menu actions into business-service calls.
/// It never constructs SQL or opens a database connection.
/// </summary>
public sealed class FestivalController
{
    private readonly FestivalService _service;
    private readonly ConsoleView _view;
    // The controller receives a view and a business service.
    // It has no constructor parameter for a MySQL connection.
    // Each menu action can therefore be reasoned about independently.
    public FestivalController(FestivalService service, ConsoleView view)
    {
        _service = service;
        _view = view;
    }
    // A single loop keeps the console alive until the operator chooses 0.
    // Expected validation, storage and file exceptions become visible messages.
    // Exceptions are caught per action so a bad entry does not erase state.
    // Technical provider details and credentials are not printed.
    public void Run()
    {
        while (true)
        {
            // Read the menu choice inside the exception boundary: EOF is a normal exit.
            try
            {
                _view.Menu();
                var choice = _view.Ask("Select an option");
                if (choice == "0")
                {
                    _view.ShowMessage("Goodbye.");
                    return;
                }

                switch (choice)
                {
                    case "1": Add(); break;
                    case "2": ListAll(); break;
                    case "3": ListByRole(); break;
                    case "4": Edit(); break;
                    case "5": Delete(); break;
                    case "6": Search(); break;
                    case "7": Sort(); break;
                    case "8": Report(); break;
                    case "9": Export(); break;
                    default: _view.ShowMessage("Invalid menu choice. Select 0-9."); break;
                }
            }
            catch (FestivalValidationException ex)
            {
                _view.ShowMessage($"Validation: {ex.Message}");
            }
            catch (ArgumentException ex)
            {
                _view.ShowMessage($"Invalid details: {ex.Message}");
            }
            catch (EndOfStreamException)
            {
                _view.ShowMessage("Input ended. Closing safely.");
                return;
            }
            catch (IOException ex)
            {
                _view.ShowMessage($"File error: {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                _view.ShowMessage($"Permission error: {ex.Message}");
            }
            catch (FestivalPersistenceException ex)
            {
                // Never reveal SQL, credentials, or driver exception internals.
                _view.ShowMessage($"Storage error: {ex.Message}");
            }
            catch (Exception)
            {
                // An unexpected failure may leave the operation outcome uncertain.
                // Stop safely rather than retrying a potentially committed action.
                // Do not display sensitive exception details to the operator.
                _view.ShowMessage("Unexpected error. Closing safely; verify the last operation before retrying.");
                return;
            }
        }
    }
    // The selected role determines the concrete model constructed.
    // The database-generated PersonID is displayed only after Add succeeds.
    // A cancelled role choice has no side effects.
    private void Add()
    {
        _view.Title("ADD PERSON");
        var role = SelectRole();
        if (role is null) return;
        var person = ReadPerson(role.Value);
        var id = _service.Add(person);
        _view.ShowMessage($"Saved successfully with PersonID {id}.");
    }
    // The controller only obtains a list and tells the view to render it.
    // No ad-hoc SQL or Console.WriteLine appears in this method.
    // Empty result behaviour is delegated to ConsoleView.ShowPeople.
    private void ListAll()
    {
        _view.Title("ALL FESTIVAL PEOPLE");
        _view.ShowPeople(_service.GetAll());
    }
    // Use the same role selection workflow as the Add operation.
    // Null means the operator cancelled rather than requesting invalid data.
    // The service decides which stored people match that role.
    private void ListByRole()
    {
        _view.Title("FILTER BY ROLE");
        var role = SelectRole();
        if (role is not null) _view.ShowPeople(_service.ByRole(role.Value));
    }
    // The original record supplies default values for prompts.
    // Retaining a blank field is implemented in the view, not repository SQL.
    // A missing ID exits without changes; role conversion is disallowed.
    // After input, the service validates and commits the whole update.
    private void Edit()
    {
        _view.Title("EDIT PERSON");
        var id = _view.AskInt("PersonID to edit");
        var existing = _service.GetById(id);
        if (existing is null)
        {
            _view.ShowMessage("PersonID not found.");
            return;
        }
        _view.ShowPerson(existing);
        _view.ShowMessage("Leave a field blank to retain its existing value.");
        _view.ShowMessage("Role cannot be changed; to change role, create another record.");
        var updated = ReadPerson(existing.Role, existing);
        updated.PersonId = existing.PersonId;
        _view.ShowMessage(_service.Edit(updated)
            ? "Changes saved to the database." : "PersonID no longer exists.");
    }
    // Show the exact record before any destructive operation.
    // Only an affirmative confirmation reaches FestivalService.Delete.
    // Missing IDs and cancellation have separate user-visible messages.
    // Associated subtype records are handled by database cascading rules.
    private void Delete()
    {
        _view.Title("DELETE PERSON");
        var id = _view.AskInt("PersonID to delete");
        var person = _service.GetById(id);
        if (person is null)
        {
            _view.ShowMessage("PersonID not found; no record was deleted.");
            return;
        }
        _view.ShowPerson(person);
        if (!_view.Confirm($"PERMANENTLY delete {person.Name} (ID {id})?"))
        {
            _view.ShowMessage("Deletion cancelled.");
            return;
        }
        _view.ShowMessage(_service.Delete(id)
            ? "Record and related details deleted." : "PersonID no longer exists.");
    }
    // Search accepts a partial name or email address.
    // The view owns the prompt; matching belongs to the business layer.
    // The same ShowPeople renderer is reused for search results.
    private void Search()
    {
        _view.Title("SEARCH NAME / EMAIL");
        _view.ShowPeople(_service.Search(_view.Ask("Search text")));
    }
    // Alphabetical ordering is a read-only extension.
    // The service performs comparison; the view only formats output.
    // This avoids mixing sorting rules with console presentation code.
    private void Sort()
    {
        _view.Title("PEOPLE SORTED BY NAME");
        _view.ShowPeople(_service.SortByName());
    }
    // The cost summary is not computed from printed lines.
    // A typed CostSummary result keeps weekly crew costs distinct
    // from performance fees and from the three-day event duration.
    private void Report()
    {
        _view.ShowCostSummary(_service.CalculateCostSummary());
    }
    // Warn that CSV data includes private telephone/email values.
    // If the target exists, require overwrite confirmation first.
    // The controller does not directly read or write local files.
    // The service reports a fully qualified destination on success.
    private void Export()
    {
        _view.Title("EXPORT CSV");
        _view.ShowMessage("CSV includes telephone numbers and emails; store it securely.");
        var path = _view.Ask("Output path", "festival_people.csv");
        if (_service.ExportFileExists(path) && !_view.Confirm("File exists; overwrite it?"))
        {
            _view.ShowMessage("Export cancelled.");
            return;
        }
        var exportedTo = _service.ExportCsv(path);
        _view.ShowMessage($"Exported to: {exportedTo}");
    }
    // Translate the operator's numeric choice to the PersonRole enum.
    // Zero cancels a nested action without exiting the main loop.
    // Invalid enumeration values never create a model instance.
    private PersonRole? SelectRole()
    {
        _view.ShowMessage("1 = Performer; 2 = Crew; 3 = Vendor; 0 = Cancel");
        var input = _view.AskInt("Role");
        if (input == 0) return null;
        if (!Enum.IsDefined(typeof(PersonRole), input))
        {
            _view.ShowMessage("Unknown role; action cancelled.");
            return null;
        }
        return (PersonRole)input;
    }
    // Common fields are always requested before subtype fields.
    // On edit, previous values are displayed as suggested defaults.
    // Subtype construction, not the view, owns model state.
    private FestivalPerson ReadPerson(PersonRole role, FestivalPerson? previous = null)
    {
        // Capture input in the view; validating it is the responsibility of
        // the model's setters and the business service.
        var name = _view.Ask("Full name", previous?.Name);
        var phone = _view.Ask("Telephone", previous?.Telephone);
        var email = _view.Ask("Email", previous?.Email);

        return role switch
        {
            PersonRole.Performer => ReadPerformer(name, phone, email, previous as Performer),
            PersonRole.Crew => ReadCrew(name, phone, email, previous as Crew),
            PersonRole.Vendor => ReadVendor(name, phone, email, previous as Vendor),
            _ => throw new FestivalValidationException("Unsupported role.")
        };
    }
    // The fee is parsed using the view's decimal-safe prompt.
    // Genres are comma-separated; the business service requires exactly
    // two distinct entries, including during edits.
    private Performer ReadPerformer(string name, string phone, string email, Performer? previous)
    {
        var fee = _view.AskDecimal("Performance fee", previous?.Fee);
        // The service rejects fewer or more than two distinct genres.
        var genres = ReadLabels("Genres", 2, previous?.Genres);
        return new Performer(name, phone, email, fee, genres);
    }
    // The view shows hour ranges before requesting a schedule.
    // Model.SetSchedule rejects inconsistent type/hour combinations.
    // A failed construction is reported without touching the database.
    private Crew ReadCrew(string name, string phone, string email, Crew? previous)
    {
        var rate = _view.AskDecimal("Hourly rate", previous?.HourlyRate);
        _view.ShowMessage("Employment: 1 = FullTime (25-40 hours); 2 = PartTime (1-24 hours)");
        var typeChoice = _view.AskInt("Employment type", (int?)previous?.EmploymentType);
        if (!Enum.IsDefined(typeof(EmploymentType), typeChoice))
            throw new FestivalValidationException("Employment must be 1 (FullTime) or 2 (PartTime).");
        var hours = _view.AskInt("Weekly hours", previous?.WeeklyHours);
        return new Crew(name, phone, email, rate, (EmploymentType)typeChoice, hours);
    }
    // VendorName identifies the stall, separately from contact Name.
    // Exactly three distinct categories are required per vendor.
    // Validation and persistence occur after the complete model is built.
    private Vendor ReadVendor(string name, string phone, string email, Vendor? previous)
    {
        var stall = _view.Ask("Vendor / stall name", previous?.VendorName);
        var categories = ReadLabels("Product categories", 3, previous?.Categories);
        return new Vendor(name, phone, email, stall, categories);
    }
    // The console accepts comma-separated labels; the count must match the
    // role rule (two performer genres or three vendor categories).
    // Repopulate comma-separated values when editing an existing person.
    // Split with TrimEntries so label whitespace is not significant.
    // Keep empty entries visible to the service validator instead
    // of silently removing an operator mistake.
    private string[] ReadLabels(string label, int requiredCount, IReadOnlyList<string>? previous)
    {
        _view.ShowMessage($"{label}: enter exactly {requiredCount} different values, separated by commas.");
        var oldText = previous is null ? null : string.Join(", ", previous);
        return _view.Ask(label, oldText)
            .Split(',', StringSplitOptions.TrimEntries)
            .ToArray();
    }
}
