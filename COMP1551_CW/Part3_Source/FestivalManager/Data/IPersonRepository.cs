// ============================================================================

// Coursework module: COMP1551 Application Development, Term 1 2026–27.
// Architectural responsibility: Abstract persistence contract for inversion of dependencies.

// ============================================================================

using FestivalManager.Models;

namespace FestivalManager.Data;

/// <summary>
/// Persistence boundary. The service depends on this interface, not on MySQL.
/// Test doubles can therefore exercise business rules without a database.
/// </summary>
public interface IPersonRepository
{
    IReadOnlyList<FestivalPerson> GetAll();
    /// <summary>Retrieve only matching roles; MySQL implementation filters in SQL.</summary>
    IReadOnlyList<FestivalPerson> GetByRole(PersonRole role);
    FestivalPerson? GetById(int id);
    bool EmailExists(string email, int? excludingPersonId = null);
    int Create(FestivalPerson person);
    bool Update(FestivalPerson person);
    bool Delete(int id);
}
