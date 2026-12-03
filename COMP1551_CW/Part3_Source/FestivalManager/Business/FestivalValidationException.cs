// ============================================================================

// Coursework module: COMP1551 Application Development, Term 1 2026–27.
// Architectural responsibility: Dedicated validation exception for user-facing feedback.

// ============================================================================

namespace FestivalManager.Business;

/// <summary>Expected validation failure; displayed without a technical stack trace.</summary>
public sealed class FestivalValidationException : Exception
{
    public FestivalValidationException(string message) : base(message) { }
    public FestivalValidationException(string message, Exception inner)
        : base(message, inner) { }
}
