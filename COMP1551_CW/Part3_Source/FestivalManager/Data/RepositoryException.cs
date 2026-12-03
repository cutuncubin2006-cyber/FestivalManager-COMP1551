
using MySqlConnector;

namespace FestivalManager.Data;

/// <summary>Provider-neutral failure from a data adapter, with conflict flag.</summary>
public sealed class RepositoryException : Exception
{
    public bool IsConflict { get; }

    public RepositoryException(string message, Exception inner, bool isConflict = false)
        : base(message, inner) => IsConflict = isConflict;

    // MySQL error 1062 denotes a UNIQUE constraint conflict; 1452 denotes a
    // missing foreign-key reference. Only the first is treated as a duplicate.
    public static RepositoryException FromMySql(MySqlException exception) =>
        new("Database command failed.", exception, exception.Number == 1062);
}
