// ============================================================================

// Architectural responsibility: Encapsulated common data and abstract base-class contract.

// ============================================================================
// Shared entity invariants and identity lifecycle:
// - Required text is trimmed once at the domain boundary.
// - Email is normalised before the repository enforces UNIQUE.
// - PersonId is assigned by the database after a successful INSERT.
// - A base-class reference can point to any of the three concrete roles.
// - Role and Detail are abstract so no meaningless generic person is stored.
// - Contact syntax/length checks are intentionally a separate service concern.

namespace FestivalManager.Models;

/// <summary>
/// Common person data shared by every festival role. This abstract base class
/// demonstrates inheritance: no generic, role-less person can be created.
/// </summary>
public abstract class FestivalPerson
{
    private string _name;
    private string _telephone;
    private string _email;

    // The database assigns the ID. The repository sets it after INSERT or read.
    public int PersonId { get; set; }

    // Encapsulated properties prevent callers from bypassing basic invariants.
    public string Name
    {
        get => _name;
        set => _name = RequireText(value, "Name");
    }

    public string Telephone
    {
        get => _telephone;
        set => _telephone = RequireText(value, "Telephone");
    }

    public string Email
    {
        get => _email;
        set => _email = RequireText(value, "Email").ToLowerInvariant();
    }

    // Each concrete subtype supplies its own role and description.
    public abstract PersonRole Role { get; }
    public abstract string Detail { get; }
    // The base constructor calls the same public setters used on edits.
    // If a name, phone or email is blank, the object is never constructed.
    // A derived role therefore cannot bypass the shared text invariant.
    protected FestivalPerson(string name, string telephone, string email)
    {
        _name = string.Empty;
        _telephone = string.Empty;
        _email = string.Empty;
        Name = name;
        Telephone = telephone;
        Email = email;
    }
    // Trim before storing to avoid emails/names differing by whitespace.
    // The caller supplies the property name for a contextual error.
    // This guard is intentionally independent of console prompts.
    private static string RequireText(string? value, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{label} cannot be empty.");
        return value.Trim();
    }
}

public enum PersonRole
{
    Performer = 1,
    Crew = 2,
    Vendor = 3
}
