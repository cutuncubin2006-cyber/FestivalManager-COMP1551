// ============================================================================

// Architectural responsibility: Performer subtype and polymorphic music details.

// ============================================================================
// Performer genre mapping:
// - Genres are a list because a performer may have multiple musical styles.
// - A read-only collection prevents outside code from appending unchecked tags.
// - Validation of genre count/uniqueness remains in the business layer.
// - Storage uses genre and performer_genre rather than a delimited column.
// - Another performer can reuse a genre lookup value without duplication.

namespace FestivalManager.Models;

/// <summary>A performer has a performance fee and a collection of music genres.</summary>
public sealed class Performer : FestivalPerson
{
    private decimal _fee;
    private readonly List<string> _genres = new();

    public override PersonRole Role => PersonRole.Performer;

    // The model verifies a non-negative amount; the business service validates
    // the complete object and the valid number of genres.
    public decimal Fee
    {
        get => _fee;
        set => _fee = value >= 0 ? value : throw new ArgumentException("Fee must not be negative.");
    }
    public IReadOnlyList<string> Genres => _genres.AsReadOnly();

    // Polymorphism: this description differs from Crew and Vendor at runtime.
    public override string Detail => $"Fee: {Fee:0.00}; Genres: {string.Join(", ", Genres)}";
    public Performer(string name, string telephone, string email, decimal fee,
        IEnumerable<string> genres) : base(name, telephone, email)
    {
        Fee = fee;
        SetGenres(genres);
    }
    // Build a separate list so callers cannot mutate the collection directly.
    // Whitespace is normalised here; label uniqueness, count and lengths
    // are evaluated by FestivalService before committing the object.
    // The repository also calls this after reading performer_genre links.
    public void SetGenres(IEnumerable<string> genres)
    {
        if (genres is null) throw new ArgumentNullException(nameof(genres));
        _genres.Clear();
        _genres.AddRange(genres.Select(x => x?.Trim() ?? string.Empty));
    }
}
