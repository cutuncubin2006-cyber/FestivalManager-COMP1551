// ============================================================================

// Coursework module: COMP1551 Application Development, Term 1 2026–27.
// Architectural responsibility: Deterministic regression tests with an in-memory repository double.

// ============================================================================

using FestivalManager.Business;
using FestivalManager.Data;
using FestivalManager.Models;

// Self-contained automated business tests. No external test framework or MySQL
// server is required. Integration checks against MySQL are listed separately.
// Offline test approach and limits:
// - The fake repository implements the same interface as the MySQL adapter.
// - These tests check validation and service decisions without network setup.
// - Each case starts from a new in-memory dictionary to avoid shared state.
// - Boundary tests cover both ends of each employment hours interval.
// - Duplicate-email and duplicate-category tests ignore letter case.
// - The test suite verifies polymorphic CRUD outcomes via the fake adapter.
// - CSV formulas are checked against bytes written to a temporary file.
// - The broken adapter deliberately confirms exception translation.
// - Passing this suite does not prove SQL syntax, transactions or connectivity.
// - MySQL integration cases are described in the submission README instead.

// Register the deterministic regression cases in a single table.
// Each named action is invoked by the same runner, producing a
// readable result for the coursework verification evidence.
var tests = new (string Name, Action Test)[]
{
    ("Create performer with two genres", TestCreatePerformer),
    ("Role filter delegates to repository", TestRoleRepositoryFilter),
    ("Reject duplicate email ignoring case", TestDuplicateEmail),
    ("Reject out-of-range FullTime hours", TestFullTimeHours),
    ("Reject out-of-range PartTime hours", TestPartTimeHours),
    ("Accept FullTime and PartTime boundaries", TestCrewBoundaries),
    ("Reject incorrect number of genres", TestGenreCount),
    ("Reject duplicate categories", TestCategories),
    ("Edit missing ID returns false", TestMissingEdit),
    ("Edit keeps same email", TestEditOwnEmail),
    ("Reject changing role", TestRoleChange),
    ("Case-insensitive search", TestSearch),
    ("Delete missing ID returns false", TestMissingDelete),
    ("Delete existing ID", TestDelete),
    ("Correct cost estimates", TestCosts),
    ("CSV protects formula-like values", TestCsv),
    ("Reject a third performer genre", TestExtraGenres),
    ("Reject a fourth vendor category", TestExtraCategories),
    ("Reject only two vendor categories", TestVendorCategoryCount),
    ("Crew schedule changes are atomic", TestCrewScheduleAtomic),
    ("Map repository failure to service exception", TestRepositoryFailure)
};

// Count a test as passed only after its action returns without an
// exception. Continue running the remaining cases when a test fails
// so the complete regression result is available.
var passed = 0;
foreach (var (name, test) in tests)
{
    try
    {
        test();
        Console.WriteLine($"PASS: {name}");
        passed++;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"FAIL: {name} -> {ex.Message}");
    }
}
Console.WriteLine($"Result: {passed}/{tests.Length} passed.");
// Use a nonzero process exit code if any case fails. This lets a
// shell or build pipeline detect failed regression checks without
// parsing console messages.
return passed == tests.Length ? 0 : 1;
// Create a fresh in-memory adapter per test unless the case
// explicitly needs to inspect its repository. This isolates each
// test from mutations performed by earlier cases.
static FestivalService NewService() => new(new FakePersonRepository());
// Provide a valid performer fixture with two distinct music genres.
// Tests can override its email to exercise duplicate detection
// without changing unrelated properties.
static Performer ValidPerformer(string email = "dj@example.org") =>
    new("DJ Example", "+447700900999", email, 550m, new[] { "House", "Techno" });
// Provide a valid vendor fixture with three distinct categories.
// Reusing a correct baseline makes a failing test attributable to
// the property deliberately changed by that test.
static Vendor ValidVendor(string email = "stall@example.org") =>
    new("Jamie Green", "+447700900991", email, "Green Kitchen",
        new[] { "Meals", "Drinks", "Snacks" });
// Provide a valid crew fixture with configurable employment type and
// weekly hours. Boundary tests can vary those arguments while
// keeping other contact details constant.
static Crew ValidCrew(EmploymentType type = EmploymentType.FullTime, int hours = 30) =>
    new("Pat Lee", "+447700900998", "pat@example.org", 20m, type, hours);
// Convert a false test condition into an exception understood by the
// runner. The message identifies the expected behaviour that was not
// observed.
static void Assert(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
// Require a business validation exception for the supplied invalid
// action. A normal return is a regression because the invalid
// operation should have been rejected.
static void ExpectValidation(Action action)
{
    try { action(); }
    catch (FestivalValidationException) { return; }
    throw new Exception("Expected a validation exception.");
}
// Model constructors should reject invalid schedules before any service call.
// Require the model to reject an invalid argument before service or
// persistence access. This checks the domain-level invariant
// separately from service validation.
static void ExpectInvalidModel(Action action)
{
    try { action(); }
    catch (ArgumentException) { return; }
    throw new Exception("Model accepted invalid input.");
}

// Creation returns a generated ID and correct subtype on retrieval.
// This checks service/repository contract, not SQL connectivity.

static void TestCreatePerformer()
{
    var service = NewService();
    var id = service.Add(ValidPerformer());
    Assert(id == 1 && service.GetById(id) is Performer, "Create/read failed.");
}
// The service must call GetByRole instead of GetAll for a role query.
// The in-memory double deliberately counts these requests; MySQL's adapter
// supplies the matching WHERE predicate for real integration runs.
static void TestRoleRepositoryFilter()
{
    var repo = new FakePersonRepository();
    var service = new FestivalService(repo);
    service.Add(ValidPerformer());
    service.Add(ValidCrew());
    var performers = service.ByRole(PersonRole.Performer);
    Assert(performers.Count == 1 && performers[0] is Performer,
        "Incorrect role filter results.");
    Assert(repo.GetByRoleCalls == 1 && repo.GetAllCalls == 0,
        "Role filtering fetched all records before filtering.");
}
// Cross-role duplicate addresses are forbidden.
// Case-only differences must not bypass uniqueness.
static void TestDuplicateEmail()
{
    var service = NewService();
    service.Add(ValidPerformer());
    ExpectValidation(() => service.Add(ValidVendor("DJ@EXAMPLE.ORG")));
}
// 24 hours is outside FullTime's required [25,40] interval.
// The model must reject it during construction.
static void TestFullTimeHours() =>
    ExpectInvalidModel(() => ValidCrew(EmploymentType.FullTime, 24));
// 25 hours is outside PartTime's required [1,24] interval.
// The model must reject it without consulting a repository.
static void TestPartTimeHours() =>
    ExpectInvalidModel(() => ValidCrew(EmploymentType.PartTime, 25));
// The first and last legal hours of each employment type are accepted.
// Boundary testing catches off-by-one comparisons.
static void TestCrewBoundaries()
{
    foreach (var hours in new[] { 25, 40 })
        FestivalService.Validate(ValidCrew(EmploymentType.FullTime, hours));
    foreach (var hours in new[] { 1, 24 })
        FestivalService.Validate(ValidCrew(EmploymentType.PartTime, hours));
}
// Fewer than the required two genres violates the fixed business rule.
// The extra-genre test below also verifies the upper bound.
static void TestGenreCount() =>
    ExpectValidation(() => FestivalService.Validate(
        new Performer("DJ", "+447700900998", "dj@example.org", 2m, new[] { "House" })));
// Case-insensitive duplicate categories are rejected.
// The test protects dictionary/junction integrity.
static void TestCategories() =>
    ExpectValidation(() => FestivalService.Validate(
        new Vendor("Lee", "+447700900998", "lee@example.org", "Stall",
            new[] { "Meals", "MEALS", "Drinks" })));
// An edit targeting a nonexistent ID returns false.
// No fabricated person is inserted as a side effect.
static void TestMissingEdit()
{
    var service = NewService();
    var person = ValidPerformer();
    person.PersonId = 300;
    Assert(!service.Edit(person), "Missing edit should return false.");
}
// Changing the name while keeping the same email is legal.
// The email lookup must exclude the current PersonID.
static void TestEditOwnEmail()
{
    var service = NewService();
    var first = ValidPerformer();
    first.PersonId = service.Add(first);
    var changed = ValidPerformer("DJ@EXAMPLE.ORG");
    changed.PersonId = first.PersonId;
    changed.Name = "DJ Changed";
    Assert(service.Edit(changed), "Edit refused existing person's email.");
    Assert(service.GetById(first.PersonId)?.Name == "DJ Changed", "Name did not persist.");
}
// Recasting a performer as a vendor would break subtype identity.
// The service rejects that operation on edit.
static void TestRoleChange()
{
    var service = NewService();
    var first = ValidPerformer();
    first.PersonId = service.Add(first);
    var vendor = ValidVendor();
    vendor.PersonId = first.PersonId;
    ExpectValidation(() => service.Edit(vendor));
}
// Partial email matches are case-insensitive.
// This is an optional extension independent of the DB adapter.
static void TestSearch()
{
    var service = NewService();
    service.Add(ValidPerformer());
    Assert(service.Search("EXAMPLE.ORG").Count == 1, "Search failed.");
}
// Deleting a nonexistent row must be harmless and return false.
static void TestMissingDelete() => Assert(!NewService().Delete(100), "Delete should fail.");
// After deleting an existing vendor, the fake repository can no longer read it.
static void TestDelete()
{
    var service = NewService();
    var id = service.Add(ValidVendor());
    Assert(service.Delete(id), "Delete failed.");
    Assert(service.GetById(id) is null, "Deleted record still exists.");
}
// The formula separates the performer's fixed fee from crew weekly pay.
// Expected values are concrete so a wrong coefficient is detected.
static void TestCosts()
{
    var service = NewService();
    service.Add(ValidPerformer());
    service.Add(ValidCrew());
    var result = service.CalculateCostSummary();
    Assert(result.PerformerFees == 550m && result.WeeklyCrewEstimate == 600m,
        "Amounts were calculated incorrectly.");
}
// A cell beginning with an Excel formula indicator must gain an apostrophe.
// This is validated on the actual written CSV bytes.
static void TestCsv()
{
    var file = Path.GetTempFileName();
    try
    {
        var person = ValidPerformer();
        person.Name = "=HYPERLINK(\"malicious\")";
        CsvExporter.Export(file, new FestivalPerson[] { person });
        Assert(File.ReadAllText(file).Contains("'=HYPERLINK", StringComparison.Ordinal),
            "CSV formula protection is missing.");
    }
    finally { File.Delete(file); }
}

// A third genre must be rejected, not silently accepted or truncated.
static void TestExtraGenres() => ExpectValidation(() => FestivalService.Validate(
    new Performer("Alex", "+447700900932", "alex@example.org", 100m,
        new[] { "House", "Techno", "Trance" })));
// A fourth category must be rejected by the same business-layer gate.
static void TestExtraCategories() => ExpectValidation(() => FestivalService.Validate(
    new Vendor("Kim", "+447700900943", "kim@example.org", "Cafe",
        new[] { "Coffee", "Tea", "Pastries", "Water" })));
// Two vendor categories are insufficient; the required count is three.
static void TestVendorCategoryCount() => ExpectValidation(() => FestivalService.Validate(
    new Vendor("Kim", "+447700900943", "kim@example.org", "Cafe",
        new[] { "Coffee", "Tea" })));
// Invalid update must leave both existing model fields unchanged.
// Valid reclassification updates the type and hours together.
static void TestCrewScheduleAtomic()
{
    var crew = ValidCrew(EmploymentType.FullTime, 40);
    // Require a clean user-facing message with no framework parameter suffix.
    try
    {
        crew.SetSchedule(EmploymentType.PartTime, 40);
        throw new Exception("Model accepted invalid input.");
    }
    catch (ArgumentException ex)
    {
        Assert(ex.GetType() == typeof(ArgumentException) &&
            ex.Message == "PartTime must have 1-24 weekly hours.",
            "Unexpected crew validation message.");
    }
    Assert(crew.EmploymentType == EmploymentType.FullTime && crew.WeeklyHours == 40,
        "Invalid schedule changed object state.");
    crew.SetSchedule(EmploymentType.PartTime, 20);
    Assert(crew.WeeklyHours == 20, "Valid schedule change failed.");
}
// A thrown provider-neutral repository error must emerge as
// FestivalPersistenceException from the service boundary.
static void TestRepositoryFailure()
{
    var service = new FestivalService(new BrokenRepository());
    try { service.GetAll(); }
    catch (FestivalPersistenceException) { return; }
    throw new Exception("Repository failure leaked through the business boundary.");
}

// Implement every repository operation as a deterministic failure.
// This isolates exception translation in the business service from
// network conditions and an actual MySQL installation.
file sealed class BrokenRepository : IPersonRepository
{
    private static Exception Broken() => new RepositoryException(
        "Connectivity failed.", new InvalidOperationException("Test database offline."));
    public IReadOnlyList<FestivalPerson> GetAll() => throw Broken();
    public IReadOnlyList<FestivalPerson> GetByRole(PersonRole role) => throw Broken();
    public FestivalPerson? GetById(int id) => throw Broken();
    public bool EmailExists(string email, int? excludingPersonId = null) => throw Broken();
    public int Create(FestivalPerson person) => throw Broken();
    public bool Update(FestivalPerson person) => throw Broken();
    public bool Delete(int id) => throw Broken();
}

/// <summary>
/// Minimal repository test double: supports the same public contract as MySQL.
/// The purpose is deterministic, offline testing of the service's decisions.
/// </summary>
file sealed class FakePersonRepository : IPersonRepository
{
    // Use a dictionary keyed by person identity as the fake persistence
    // store. Its increasing identifier models generated keys for tests
    // without relying on database auto-increment behaviour.
    private readonly Dictionary<int, FestivalPerson> _items = new();
    private int _nextId = 1;
    // Track the two query methods independently so a role-filter test
    // can detect when the service unnecessarily fetches every person
    // before filtering.
    public int GetAllCalls { get; private set; }
    public int GetByRoleCalls { get; private set; }
    public IReadOnlyList<FestivalPerson> GetAll()
    {
        GetAllCalls++;
        return _items.Values.ToArray();
    }
    public IReadOnlyList<FestivalPerson> GetByRole(PersonRole role)
    {
        GetByRoleCalls++;
        return _items.Values.Where(p => p.Role == role)
            .OrderBy(p => p.PersonId).ToArray();
    }
    public FestivalPerson? GetById(int id) => _items.GetValueOrDefault(id);
    // Mirror the business contract for duplicate emails, including case-
    // insensitive comparison and exclusion of an edited person's ID.
    // This allows offline tests to verify both creation and update
    // behaviour.
    public bool EmailExists(string email, int? excludingPersonId = null) =>
        _items.Values.Any(person => person.PersonId != excludingPersonId &&
            string.Equals(person.Email, email, StringComparison.OrdinalIgnoreCase));
    public int Create(FestivalPerson person)
    {
        person.PersonId = _nextId++;
        _items.Add(person.PersonId, person);
        return person.PersonId;
    }
    // Return false for an unknown key instead of inserting a new item.
    // An edit must preserve the distinction between an existing record
    // and one that does not exist.
    public bool Update(FestivalPerson person)
    {
        if (!_items.ContainsKey(person.PersonId)) return false;
        _items[person.PersonId] = person;
        return true;
    }
    public bool Delete(int id) => _items.Remove(id);
}
