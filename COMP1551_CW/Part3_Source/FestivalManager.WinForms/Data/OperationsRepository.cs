
using MySqlConnector;

namespace FestivalManager.WinFormsApp;

internal enum TaskProgress { ToDo, InProgress, Done }
internal enum TaskPriority { Low, Medium, High }

internal sealed record FestivalTask(
    int Id, string Title, string Stage, DateTime ScheduledAt, TaskPriority Priority,
    TaskProgress Status, int? OwnerId, string Notes);

internal sealed record AuditEvent(
    long Id, string EntityType, int? EntityId, string Action, string Summary, DateTime HappenedAt);

internal sealed class OperationsRepository
{
    private readonly string _connectionString;
    // Retain the supplied database connection string for the optional
    // operations adapter. The repository isolates task and audit SQL
    // from the controls that initiate those operations, while sharing
    // the same MySQL database as core people management.
    public OperationsRepository(string connectionString) => _connectionString = connectionString;

    // Create and open a connection for one repository operation. Callers
    // own the returned connection and use deterministic disposal so
    // database resources are released when the query or command
    // completes.
    private MySqlConnection Open()
    {
        var connection = new MySqlConnection(_connectionString);
        try { connection.Open(); return connection; }
        catch { connection.Dispose(); throw; }
    }

    // Check the current database metadata for the two required extension
    // tables. This lets the desktop application keep its core pages
    // available when a user has installed only the base coursework
    // schema.
    public bool ExtensionsInstalled()
    {
        // Acquire a connection for this repository operation only. Dispose
        // it after the command completes so the UI does not retain an open
        // connection between interactions.
        using var c = Open();
        using var cmd = new MySqlCommand(@"SELECT COUNT(*) FROM information_schema.tables
WHERE table_schema = DATABASE() AND table_name IN ('festival_task', 'festival_audit_log')", c);
        return Convert.ToInt32(cmd.ExecuteScalar()) == 2;
    }

    // Read task records in scheduled order and hydrate each row into a
    // FestivalTask. Parse the stored status and priority enums and
    // preserve a nullable owner rather than replacing missing
    // assignments with an invented ID.
    public IReadOnlyList<FestivalTask> GetTasks()
    {
        // Acquire a connection for this repository operation only. Dispose
        // it after the command completes so the UI does not retain an open
        // connection between interactions.
        using var c = Open();
        using var cmd = new MySqlCommand(@"SELECT task_id, title, stage, scheduled_at, priority, task_status,
owner_person_id, notes
FROM festival_task ORDER BY scheduled_at ASC, task_id ASC", c);
        // Read the result sequentially while the connection remains open.
        // Convert each returned row to a domain or audit record before
        // disposing the reader.
        using var reader = cmd.ExecuteReader();
        var tasks = new List<FestivalTask>();
        while (reader.Read())
            tasks.Add(new FestivalTask(reader.GetInt32("task_id"), reader.GetString("title"),
                reader.GetString("stage"), reader.GetDateTime("scheduled_at"),
                Enum.Parse<TaskPriority>(reader.GetString("priority")),
                Enum.Parse<TaskProgress>(reader.GetString("task_status")),
                reader.IsDBNull(reader.GetOrdinal("owner_person_id")) ? null : reader.GetInt32("owner_person_id"),
                reader.GetString("notes")));
        return tasks;
    }

    // Insert a task using the common parameter-binding helper. Return
    // the generated task identifier after the command succeeds so the
    // caller can refer to the exact persisted record in its activity
    // messages.
    public int Create(FestivalTask item)
    {
        // Acquire a connection for this repository operation only. Dispose
        // it after the command completes so the UI does not retain an open
        // connection between interactions.
        using var c = Open();
        using var cmd = new MySqlCommand(@"INSERT INTO festival_task (title, stage, scheduled_at, priority, task_status, owner_person_id, notes)
VALUES (@title, @stage, @at, @priority, @status, @owner, @notes)", c);
        Bind(cmd, item);
        cmd.ExecuteNonQuery();
        return checked((int)cmd.LastInsertedId);
    }

    // Update the existing task identified by its primary key, binding
    // all editable values as parameters. Return the command's
    // affected-row result so the presentation can distinguish a missing
    // record from a recognised update.
    public bool Update(FestivalTask item)
    {
        // Acquire a connection for this repository operation only. Dispose
        // it after the command completes so the UI does not retain an open
        // connection between interactions.
        using var c = Open();
        using var cmd = new MySqlCommand(@"UPDATE festival_task SET title=@title, stage=@stage, scheduled_at=@at,
priority=@priority, task_status=@status, owner_person_id=@owner, notes=@notes
WHERE task_id=@id", c);
        Bind(cmd, item);
        cmd.Parameters.AddWithValue("@id", item.Id);
        // Use the command result to indicate whether the requested row was
        // found and affected. The caller can decide how to report the result
        // instead of assuming persistence succeeded.
        return cmd.ExecuteNonQuery() > 0;
    }

    // Change just the task status without replacing its schedule, title
    // or owner. Parameterise both the identifier and enum value; the
    // caller uses the returned result to determine whether to write a
    // success audit entry.
    public bool SetStatus(int id, TaskProgress status)
    {
        // Acquire a connection for this repository operation only. Dispose
        // it after the command completes so the UI does not retain an open
        // connection between interactions.
        using var c = Open();
        using var cmd = new MySqlCommand("UPDATE festival_task SET task_status=@status WHERE task_id=@id", c);
        cmd.Parameters.AddWithValue("@status", status.ToString());
        cmd.Parameters.AddWithValue("@id", id);
        // Use the command result to indicate whether the requested row was
        // found and affected. The caller can decide how to report the result
        // instead of assuming persistence succeeded.
        return cmd.ExecuteNonQuery() > 0;
    }

    // Delete the task matching the supplied primary key. Return whether
    // a row was affected so the UI can handle a task removed by another
    // operation without claiming that a second deletion succeeded.
    public bool Delete(int id)
    {
        // Acquire a connection for this repository operation only. Dispose
        // it after the command completes so the UI does not retain an open
        // connection between interactions.
        using var c = Open();
        using var cmd = new MySqlCommand("DELETE FROM festival_task WHERE task_id=@id", c);
        cmd.Parameters.AddWithValue("@id", id);
        // Use the command result to indicate whether the requested row was
        // found and affected. The caller can decide how to report the result
        // instead of assuming persistence succeeded.
        return cmd.ExecuteNonQuery() > 0;
    }

    // Retrieve recent audit events in descending log-ID order, bounded
    // by a clamped request limit. Convert nullable entity identifiers
    // and stored timestamps into the audit model used by the history
    // grid.
    public IReadOnlyList<AuditEvent> GetAudit(int limit = 200)
    {
        // Acquire a connection for this repository operation only. Dispose
        // it after the command completes so the UI does not retain an open
        // connection between interactions.
        using var c = Open();
        using var cmd = new MySqlCommand(@"SELECT log_id, entity_type, entity_id, action_name, summary, happened_at
FROM festival_audit_log ORDER BY log_id DESC LIMIT @count", c);
        // Bound the audit result size independently of the caller's
        // requested limit. Parameter binding keeps the limit separate from
        // the SQL command text.
        cmd.Parameters.AddWithValue("@count", Math.Clamp(limit, 1, 1000));
        // Read the result sequentially while the connection remains open.
        // Convert each returned row to a domain or audit record before
        // disposing the reader.
        using var reader = cmd.ExecuteReader();
        var result = new List<AuditEvent>();
        while (reader.Read())
            result.Add(new AuditEvent(reader.GetInt64("log_id"), reader.GetString("entity_type"),
                reader.IsDBNull(reader.GetOrdinal("entity_id")) ? null : reader.GetInt32("entity_id"),
                reader.GetString("action_name"), reader.GetString("summary"), reader.GetDateTime("happened_at")));
        return result;
    }

    // Persist one application activity event with a parameterised
    // INSERT. Keep the entity reference nullable so history can describe
    // actions without a current record, including operations on entities
    // subsequently deleted.
    public void WriteAudit(string entityType, int? entityId, string action, string description)
    {
        // Acquire a connection for this repository operation only. Dispose
        // it after the command completes so the UI does not retain an open
        // connection between interactions.
        using var c = Open();
        using var cmd = new MySqlCommand(@"INSERT INTO festival_audit_log (entity_type, entity_id, action_name, summary)
VALUES (@type, @id, @action, @summary)", c);
        cmd.Parameters.AddWithValue("@type", entityType);
        cmd.Parameters.AddWithValue("@id", (object?)entityId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@action", action);
        cmd.Parameters.AddWithValue("@summary", description);
        cmd.ExecuteNonQuery();
    }

    // Bind task properties consistently for both insert and update
    // statements. Convert the enum values to their stored names, and use
    // database NULL for an unassigned owner rather than sending an
    // invalid foreign-key value.
    private static void Bind(MySqlCommand command, FestivalTask item)
    {
        command.Parameters.AddWithValue("@title", item.Title);
        command.Parameters.AddWithValue("@stage", item.Stage);
        command.Parameters.AddWithValue("@at", item.ScheduledAt);
        command.Parameters.AddWithValue("@priority", item.Priority.ToString());
        command.Parameters.AddWithValue("@status", item.Status.ToString());
        // Represent missing assignments with SQL NULL. This respects the
        // nullable foreign key and avoids substituting a person ID that may
        // not exist.
        command.Parameters.AddWithValue("@owner", (object?)item.OwnerId ?? DBNull.Value);
        command.Parameters.AddWithValue("@notes", item.Notes);
    }
}
