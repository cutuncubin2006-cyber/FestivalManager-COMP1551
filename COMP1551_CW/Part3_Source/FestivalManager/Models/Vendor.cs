// ============================================================================

// Architectural responsibility: Vendor subtype and protected category collection.

// ============================================================================
// Vendor category mapping:
// - VendorName represents the business or stall, not the contact's personal name.
// - Category strings have their own lookup table and M:N link table.
// - The exposed Categories list is read-only for encapsulation.
// - The service rejects duplicate labels with case-insensitive comparison.
// - The service requires exactly three distinct categories on save.

namespace FestivalManager.Models;

/// <summary>Vendor contact with a stall/business name and product categories.</summary>
public sealed class Vendor : FestivalPerson
{
    private string _vendorName;
    private readonly List<string> _categories = new();

    public override PersonRole Role => PersonRole.Vendor;

    public string VendorName
    {
        get => _vendorName;
        set => _vendorName = !string.IsNullOrWhiteSpace(value)
            ? value.Trim() : throw new ArgumentException("Vendor name cannot be empty.");
    }
    public IReadOnlyList<string> Categories => _categories.AsReadOnly();

    public override string Detail =>
        $"Stall: {VendorName}; Categories: {string.Join(", ", Categories)}";
    public Vendor(string name, string telephone, string email, string vendorName,
        IEnumerable<string> categories) : base(name, telephone, email)
    {
        _vendorName = string.Empty;
        VendorName = vendorName;
        SetCategories(categories);
    }
    // Categories are held as a many-value collection, never a CSV string
    // inside a database field. Each caller receives only a read-only view.
    // The repository hydrates the collection using vendor_category links.
    // Validation of exactly three distinct categories is in the service.
    public void SetCategories(IEnumerable<string> categories)
    {
        if (categories is null) throw new ArgumentNullException(nameof(categories));
        _categories.Clear();
        _categories.AddRange(categories.Select(x => x?.Trim() ?? string.Empty));
    }
}
