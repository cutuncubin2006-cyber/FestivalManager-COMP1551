// ============================================================================

// Coursework module: COMP1551 Application Development, Term 1 2026–27.
// Architectural responsibility: Parameterized MySQL persistence, transactions and table mapping.

// ============================================================================

using FestivalManager.Models;
using MySqlConnector;

// Relational persistence strategy:
// - Parent festival_person stores unique identity, contacts and role.
// - Each role's extra fields live in one subtype table keyed by person_id.
// - Genre/category lookup tables avoid repeated text storage.
// - Junction primary keys prevent the same association appearing twice.
// - INSERT and UPDATE coordinate all participating tables transactionally.
// - DELETE of a parent delegates dependents to SQL FK cascades.
// - Parameters are used for values so user text cannot change query syntax.
// - ReadPeople queries the base/subtypes once and loads tags in two batches.
// - Connection and command objects use deterministic disposal.
// - Provider exceptions are translated before crossing the data boundary.

namespace FestivalManager.Data;

/// <summary>
/// MySQL persistence adapter. All SQL, parameters, database transactions and
/// table mappings live here, never in the ConsoleView or FestivalController.
/// </summary>
public sealed class MySqlPersonRepository : IPersonRepository
{
    private readonly string _connectionString;
    // Store a connection string for each short-lived database operation.
    // The adapter remains the only class permitted to issue SQL statements.
    // Construction itself does not establish a connection.
    public MySqlPersonRepository(string connectionString)
    {
        _connectionString = connectionString;
    }
    // The only place provider exceptions escape is this adapter boundary.
    // Higher layers receive RepositoryException, regardless of MySQL error codes.
    // Translate connector failures at the repository boundary so callers
    // can handle a consistent persistence exception. Retain the
    // underlying error as diagnostic context rather than leaking raw SQL
    // through the UI.
    private static T Translate<T>(Func<T> command)
    {
        try { return command(); }
        catch (MySqlException ex) { throw RepositoryException.FromMySql(ex); }
    }

    // Each repository method owns and disposes its connection.
    // Connections are pooled by the MySQL driver when enabled.
    // Using declarations ensure commands/readers release resources.

    // Open a new connection for an individual repository operation. The
    // caller disposes it after reading or writing data, keeping the
    // connection lifetime independent of UI state.
    private MySqlConnection Connect()
    {
        var conn = new MySqlConnection(_connectionString);
        conn.Open();
        return conn;
    }
    // The read mapper creates the correct subtype for each role.
    // The second phase loads tag links in batches instead of N+1 queries.
    public IReadOnlyList<FestivalPerson> GetAll() =>
        Translate(() => ReadPeople(null));
    // Push role filtering into MySQL; values are parameters, never SQL literals.
    // Both the base rows and their subtype fields still use one mapper.
    public IReadOnlyList<FestivalPerson> GetByRole(PersonRole role) =>
        Translate(() => ReadPeople(null, role));
    // The same hydration path is used for one record or all records.
    // A missing PersonID returns null without throwing.
    public FestivalPerson? GetById(int id) =>
        Translate(() => ReadPeople(id).FirstOrDefault());

    /// <summary>Database-level uniqueness complements the service pre-check.</summary>
    // The public wrapper delegates provider exceptions to Translate.
    // An optional ID excludes the person currently being edited.
    public bool EmailExists(string email, int? excludingPersonId = null) =>
        Translate(() => EmailExistsCore(email, excludingPersonId));

    // The unique email check is parameterised, not string formatted.
    // An excluded ID allows unchanged email while editing an existing person.
    // The UNIQUE index remains authoritative for concurrent transactions.

    // Check uniqueness through a parameterised query. When editing, omit
    // the current PersonID from the duplicate check so retaining one's
    // existing address is allowed.
    private bool EmailExistsCore(string email, int? excludingPersonId)
    {
        using var conn = Connect();
        const string sql = "SELECT COUNT(*) FROM festival_person " +
            "WHERE email = @email AND (@except IS NULL OR person_id <> @except)";
        using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@email", email);
        cmd.Parameters.AddWithValue("@except", excludingPersonId is null
            ? DBNull.Value : excludingPersonId.Value);
        return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
    }
    // Public command wraps a transactional insert in provider handling.
    // The caller only sees the resulting identity if all tables commit.
    public int Create(FestivalPerson person) => Translate(() => CreateCore(person));

    // Insert the base record and read MySQL's generated PersonID.
    // Insert the subtype and label links within that same transaction.
    // A failed link insert rolls back the parent, avoiding partial people.
    // Duplicate-key errors receive a conflict marker for the service.

    // Persist the common person row, concrete subtype and its tag
    // associations inside one transaction. A failure before commit must
    // not leave a partial contact or a disconnected role record.
    private int CreateCore(FestivalPerson person)
    {
        using var conn = Connect();
        using var transaction = conn.BeginTransaction();
        try
        {
            // Parent and subtype inserts must succeed or fail as one unit.
            const string addCommon = "INSERT INTO festival_person " +
                "(full_name, telephone, email, role) VALUES (@name,@phone,@email,@role)";
            using (var cmd = NewCommand(addCommon, conn, transaction))
            {
                BindPerson(cmd, person);
                cmd.ExecuteNonQuery();
                person.PersonId = checked((int)cmd.LastInsertedId);
            }

            InsertSpecific(conn, transaction, person);
            transaction.Commit();
            return person.PersonId;
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            transaction.Rollback();
            throw RepositoryException.FromMySql(ex);
        }
        catch (MySqlException ex)
        {
            transaction.Rollback();
            throw RepositoryException.FromMySql(ex);
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }
    // The wrapper handles connection failures outside the transaction.
    // The inner method controls the all-or-nothing update.
    public bool Update(FestivalPerson person) => Translate(() => UpdateCore(person));

    // Update only a row with matching ID AND immutable role.
    // If the parent no longer exists, roll back and report false.
    // Subtype changes and junction-table replacements are atomic.
    // A duplicate email cannot leave the record partly modified.

    // Use the existing person identity to update shared attributes and
    // the corresponding subtype. Related tag changes must be saved in
    // the same transaction as the other changes.
    private bool UpdateCore(FestivalPerson person)
    {
        using var conn = Connect();
        using var transaction = conn.BeginTransaction();
        try
        {
            // Match both ID and role: never accidentally convert a subtype.
            const string sql = "UPDATE festival_person SET " +
                "full_name=@name, telephone=@phone, email=@email " +
                "WHERE person_id=@id AND role=@role";
            using (var cmd = NewCommand(sql, conn, transaction))
            {
                BindPerson(cmd, person);
                cmd.Parameters.AddWithValue("@id", person.PersonId);
                if (cmd.ExecuteNonQuery() != 1)
                {
                    // MySQL normally reports matched rows for UPDATE, even if
                    // data is unchanged; force that behaviour in connection config.
                    transaction.Rollback();
                    return false;
                }
            }

            UpdateSpecific(conn, transaction, person);
            // After association replacement, safely remove only labels with
            // no remaining links. This is intentionally not a global RESET.
            if (person is Performer or Vendor)
                PruneUnusedLookups(conn, transaction);
            transaction.Commit();
            return true;
        }
        catch (MySqlException ex) when (ex.Number == 1062)
        {
            transaction.Rollback();
            throw RepositoryException.FromMySql(ex);
        }
        catch (MySqlException ex)
        {
            transaction.Rollback();
            throw RepositoryException.FromMySql(ex);
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }
    // The public entry point translates driver faults uniformly.
    // No client confirmation is performed inside data access.
    public bool Delete(int id) => Translate(() => DeleteCore(id));

    // Delete the parent plus any unreferenced genre/category lookup rows
    // in one transaction. Shared lookup labels remain if any other person
    // still references them. ON DELETE CASCADE removes subtype/link rows.
    // Remove the person within a transaction and clean up lookup labels
    // that no longer have references. The database foreign-key rules
    // handle dependent subtype and association rows.
    private bool DeleteCore(int id)
    {
        using var conn = Connect();
        using var transaction = conn.BeginTransaction();
        try
        {
            using var cmd = NewCommand(
                "DELETE FROM festival_person WHERE person_id=@id", conn, transaction);
            cmd.Parameters.AddWithValue("@id", id);
            if (cmd.ExecuteNonQuery() != 1)
            {
                transaction.Rollback();
                return false;
            }
            PruneUnusedLookups(conn, transaction);
            transaction.Commit();
            return true;
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }
    // A single outer-join query supplies shared and subtype columns.
    // The runtime Role enum selects the correct derived C# object.
    // Performers and vendors are hydrated from separate link queries,
    // so multiple genres/categories remain normalized in MySQL.
    // Hydrate polymorphic domain objects from the stored role and
    // related rows. Optional predicates narrow the query by identifier
    // or role before the results reach the business layer.
    private IReadOnlyList<FestivalPerson> ReadPeople(int? personId, PersonRole? role = null)
    {
        using var conn = Connect();
        var people = new List<FestivalPerson>();
        var sql = "SELECT p.person_id, p.full_name, p.telephone, p.email, p.role, " +
            "pf.fee, cr.hourly_rate, cr.employment_type, cr.weekly_hours, vd.vendor_name " +
            "FROM festival_person p " +
            "LEFT JOIN performer pf ON p.person_id=pf.person_id " +
            "LEFT JOIN crew cr ON p.person_id=cr.person_id " +
            "LEFT JOIN vendor vd ON p.person_id=vd.person_id " +
            (personId is not null ? "WHERE p.person_id=@id " :
             role is not null ? "WHERE p.role=@role " : "") +
            "ORDER BY p.person_id";

        using (var cmd = new MySqlCommand(sql, conn))
        {
            if (personId is not null) cmd.Parameters.AddWithValue("@id", personId.Value);
            if (role is not null) cmd.Parameters.AddWithValue("@role", role.Value.ToString());
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var id = reader.GetInt32("person_id");
                var name = reader.GetString("full_name");
                var phone = reader.GetString("telephone");
                var email = reader.GetString("email");
                var parsedRole = Enum.Parse<PersonRole>(reader.GetString("role"));

                // This switch instantiates the proper derived class at runtime.
                FestivalPerson person = parsedRole switch
                {
                    PersonRole.Performer => new Performer(name, phone, email,
                        reader.GetDecimal("fee"), Array.Empty<string>()),
                    PersonRole.Crew => new Crew(name, phone, email,
                        reader.GetDecimal("hourly_rate"),
                        Enum.Parse<EmploymentType>(reader.GetString("employment_type")),
                        reader.GetInt32("weekly_hours")),
                    PersonRole.Vendor => new Vendor(name, phone, email,
                        reader.GetString("vendor_name"), Array.Empty<string>()),
                    _ => throw new InvalidOperationException("Unrecognised database role.")
                };
                person.PersonId = id;
                people.Add(person);
            }
        }

        // Execute two lookup queries rather than one query per person. Both
        // associations are represented in normalized many-to-many link tables.
        var performers = people.OfType<Performer>().ToDictionary(p => p.PersonId);
        var vendors = people.OfType<Vendor>().ToDictionary(p => p.PersonId);
        var genresById = performers.Keys.ToDictionary(x => x, _ => new List<string>());
        var categoriesById = vendors.Keys.ToDictionary(x => x, _ => new List<string>());

        using (var cmd = new MySqlCommand(
            "SELECT pg.person_id, g.genre_name FROM performer_genre pg " +
            "JOIN genre g ON g.genre_id=pg.genre_id ORDER BY g.genre_name", conn))
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
            {
                var id = reader.GetInt32("person_id");
                if (genresById.TryGetValue(id, out var genres))
                    genres.Add(reader.GetString("genre_name"));
            }
        }
        using (var cmd = new MySqlCommand(
            "SELECT vc.person_id, c.category_name FROM vendor_category vc " +
            "JOIN product_category c ON c.category_id=vc.category_id " +
            "ORDER BY c.category_name", conn))
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
            {
                var id = reader.GetInt32("person_id");
                if (categoriesById.TryGetValue(id, out var categories))
                    categories.Add(reader.GetString("category_name"));
            }
        }

        foreach (var performer in performers.Values)
            performer.SetGenres(genresById[performer.PersonId]);
        foreach (var vendor in vendors.Values)
            vendor.SetCategories(categoriesById[vendor.PersonId]);
        return people;
    }
    // Associate each SQL statement with its active transaction.
    // Without that association a multi-table write could commit partially.
    private static MySqlCommand NewCommand(string sql, MySqlConnection conn,
        MySqlTransaction tx) => new(sql, conn, tx);
    // All user-supplied contact values are bound as parameters.
    // The role is set from a validated enumeration, never free-form SQL.
    // The helper is shared by both INSERT and UPDATE commands.
    // Keep values separate from the command text by binding contact
    // attributes to SQL parameters. This preserves names and email
    // strings as data rather than treating their contents as executable
    // SQL.
    private static void BindPerson(MySqlCommand cmd, FestivalPerson person)
    {
        // Parameterized values eliminate user-input SQL injection risks.
        cmd.Parameters.AddWithValue("@name", person.Name);
        cmd.Parameters.AddWithValue("@phone", person.Telephone);
        cmd.Parameters.AddWithValue("@email", person.Email);
        cmd.Parameters.AddWithValue("@role", person.Role.ToString());
    }
    // Switch on the concrete subtype instead of using a large generic table.
    // Performer and vendor insert their labels into junction tables.
    // Crew writes hourly pay, employment type and validated weekly hours.
    // Select the appropriate subtype statement from the concrete domain
    // model. Store only attributes that belong to the person's declared
    // role.
    private static void InsertSpecific(MySqlConnection conn,
        MySqlTransaction tx, FestivalPerson person)
    {
        switch (person)
        {
            case Performer performer:
                Execute(conn, tx, "INSERT INTO performer (person_id,fee) VALUES (@id,@value)",
                    ("@id", person.PersonId), ("@value", performer.Fee));
                StoreGenres(conn, tx, performer);
                break;
            case Crew crew:
                using (var cmd = NewCommand("INSERT INTO crew (person_id,hourly_rate," +
                    "employment_type,weekly_hours) VALUES (@id,@rate,@type,@hours)", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@id", person.PersonId);
                    cmd.Parameters.AddWithValue("@rate", crew.HourlyRate);
                    cmd.Parameters.AddWithValue("@type", crew.EmploymentType.ToString());
                    cmd.Parameters.AddWithValue("@hours", crew.WeeklyHours);
                    cmd.ExecuteNonQuery();
                }
                break;
            case Vendor vendor:
                Execute(conn, tx, "INSERT INTO vendor (person_id,vendor_name) VALUES (@id,@value)",
                    ("@id", person.PersonId), ("@value", vendor.VendorName));
                StoreCategories(conn, tx, vendor);
                break;
            default:
                throw new InvalidOperationException("Unsupported subtype.");
        }
    }
    // Replace existing tag associations to reflect the edited list.
    // The same transaction protects the parent, subtype and links.
    // Unreferenced lookup labels are removed before committing the update.
    // Update the matching subtype record and its role-specific
    // associations. Preserve the common identity and rebuild the
    // relevant tag links within the active transaction.
    private static void UpdateSpecific(MySqlConnection conn,
        MySqlTransaction tx, FestivalPerson person)
    {
        switch (person)
        {
            case Performer performer:
                Execute(conn, tx, "UPDATE performer SET fee=@value WHERE person_id=@id",
                    ("@id", person.PersonId), ("@value", performer.Fee));
                Execute(conn, tx, "DELETE FROM performer_genre WHERE person_id=@id",
                    ("@id", person.PersonId));
                StoreGenres(conn, tx, performer);
                break;
            case Crew crew:
                using (var cmd = NewCommand("UPDATE crew SET hourly_rate=@rate," +
                    "employment_type=@type,weekly_hours=@hours WHERE person_id=@id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@id", person.PersonId);
                    cmd.Parameters.AddWithValue("@rate", crew.HourlyRate);
                    cmd.Parameters.AddWithValue("@type", crew.EmploymentType.ToString());
                    cmd.Parameters.AddWithValue("@hours", crew.WeeklyHours);
                    cmd.ExecuteNonQuery();
                }
                break;
            case Vendor vendor:
                Execute(conn, tx, "UPDATE vendor SET vendor_name=@value WHERE person_id=@id",
                    ("@id", person.PersonId), ("@value", vendor.VendorName));
                Execute(conn, tx, "DELETE FROM vendor_category WHERE person_id=@id",
                    ("@id", person.PersonId));
                StoreCategories(conn, tx, vendor);
                break;
            default:
                throw new InvalidOperationException("Unsupported subtype.");
        }
    }
    // Remove orphaned lookup rows after a successful edit/delete. The LEFT
    // JOIN predicate makes this safe for labels shared by other people.
    // InnoDB FK constraints provide a final safeguard against deleting a
    // concurrently referenced row; any conflict rolls back the transaction.
    // Remove dictionary entries only when no association row references
    // them. This avoids deleting a genre or category that is still used
    // by another festival person.
    private static void PruneUnusedLookups(MySqlConnection conn, MySqlTransaction tx)
    {
        Execute(conn, tx,
            "DELETE g FROM genre AS g LEFT JOIN performer_genre AS pg " +
            "ON pg.genre_id=g.genre_id WHERE pg.genre_id IS NULL");
        Execute(conn, tx,
            "DELETE c FROM product_category AS c LEFT JOIN vendor_category AS vc " +
            "ON vc.category_id=c.category_id WHERE vc.category_id IS NULL");
    }

    // Find or create each genre once in the shared lookup dictionary.
    // Add a composite-key link for each performer/tag pair.
    // Business validation rejects duplicates before this step.
    // Resolve each performer genre to a dictionary identity before
    // inserting its association. The service validates the required
    // number and uniqueness of labels before persistence.
    private static void StoreGenres(MySqlConnection conn, MySqlTransaction tx, Performer person)
    {
        foreach (var genre in person.Genres)
        {
            // Reuse a lookup record if another performer already has that genre.
            var genreId = FindOrCreateLookup(conn, tx, "genre", "genre_id", "genre_name", genre);
            Execute(conn, tx, "INSERT INTO performer_genre (person_id,genre_id) " +
                "VALUES (@id,@value)", ("@id", person.PersonId), ("@value", genreId));
        }
    }
    // Shared category IDs allow several vendors to offer the same item.
    // The junction table stores each unique vendor/category pairing.
    // Business validation rejects duplicate labels before this step.
    // Resolve vendor category labels into reusable lookup rows and
    // create the corresponding links. Store those links using the
    // vendor's person identity within the current transaction.
    private static void StoreCategories(MySqlConnection conn, MySqlTransaction tx, Vendor person)
    {
        foreach (var category in person.Categories)
        {
            var categoryId = FindOrCreateLookup(conn, tx,
                "product_category", "category_id", "category_name", category);
            Execute(conn, tx, "INSERT INTO vendor_category (person_id,category_id) " +
                "VALUES (@id,@value)", ("@id", person.PersonId), ("@value", categoryId));
        }
    }
    // INSERT IGNORE avoids failing when a dictionary label already exists.
    // SELECT retrieves the stable surrogate key after the insert attempt.
    // Table/column identifiers come solely from hard-coded callers;
    // only the label text is taken from user data and parameterised.
    // Resolve a reusable lookup identifier for a validated label. Keep
    // dictionary creation and association insertion in the same
    // transaction to preserve consistency.
    private static int FindOrCreateLookup(MySqlConnection conn, MySqlTransaction tx,
        string table, string idColumn, string valueColumn, string name)
    {
        // Identifiers are hard-coded by callers, never constructed from user input.
        // INSERT IGNORE handles an existing label; the following SELECT retrieves
        // the stable surrogate key for use in the junction table.
        Execute(conn, tx, $"INSERT IGNORE INTO {table} ({valueColumn}) VALUES (@value)",
            ("@value", name));
        using var cmd = NewCommand(
            $"SELECT {idColumn} FROM {table} WHERE {valueColumn}=@value", conn, tx);
        cmd.Parameters.AddWithValue("@value", name);
        return Convert.ToInt32(cmd.ExecuteScalar() ??
            throw new InvalidOperationException("Failed to load lookup key."));
    }
    // Bind each supplied value as a command parameter.
    // The transaction is explicit, so helper statements join the parent's write.
    // The integer result is the number of affected database rows.
    // Execute a non-query command using the supplied connection and
    // transaction. Bind the provided values before execution and return
    // the affected-row result to the caller.
    private static int Execute(MySqlConnection conn, MySqlTransaction tx, string sql,
        params (string name, object value)[] parameters)
    {
        using var cmd = NewCommand(sql, conn, tx);
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value);
        return cmd.ExecuteNonQuery();
    }
}
