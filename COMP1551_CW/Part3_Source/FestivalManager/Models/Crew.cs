// ============================================================================

// Coursework module: COMP1551 Application Development, Term 1 2026–27.
// Architectural responsibility: Crew subtype with rate and employment fields.

// ============================================================================
// Crew-specific state model:
// - HourlyRate is non-negative so cost formulas never produce negative wages.
// - EmploymentType and WeeklyHours are mutually dependent values.
// - Exposing independent setters could leave invalid intermediate state.
// - SetSchedule validates the complete proposed combination first.
// - The database CHECK offers a second integrity defence after C# validation.

namespace FestivalManager.Models;

public enum EmploymentType
{
    FullTime = 1,
    PartTime = 2
}

/// <summary>Paid crew member, with a schedule and employment category.</summary>
public sealed class Crew : FestivalPerson
{
    private decimal _hourlyRate;

    public override PersonRole Role => PersonRole.Crew;

    public decimal HourlyRate
    {
        get => _hourlyRate;
        set => _hourlyRate = value >= 0 ? value :
            throw new ArgumentException("Hourly rate must not be negative.");
    }

    private EmploymentType _employmentType;
    private int _weeklyHours;

    // The type and hours describe one schedule. Both are changed together,
    // preventing a FullTime member from accidentally retaining PartTime hours.
    public EmploymentType EmploymentType => _employmentType;
    public int WeeklyHours => _weeklyHours;

    // Weekly hours are valid only in relation to the chosen employment type.
    // Validate both arguments before touching either backing field.
    // For example, moving from FullTime 40h to PartTime 20h succeeds,
    // whereas a proposed PartTime 40h change preserves the old schedule.

    public void SetSchedule(EmploymentType type, int hours)
    {
        if (!Enum.IsDefined(type))
            throw new ArgumentException("Employment type must be FullTime or PartTime.");

        var lower = type == global::FestivalManager.Models.EmploymentType.FullTime ? 25 : 1;
        var upper = type == global::FestivalManager.Models.EmploymentType.FullTime ? 40 : 24;
        if (hours < lower || hours > upper)
            throw new ArgumentException($"{type} must have {lower}-{upper} weekly hours.");

        // Assign only after all checks succeed, so a failed change preserves
        // the former valid schedule.
        _employmentType = type;
        _weeklyHours = hours;
    }

    public override string Detail =>
        $"Rate: {HourlyRate:0.00}/h; {EmploymentType}; {WeeklyHours} hours/week";
    public Crew(string name, string telephone, string email, decimal hourlyRate,
        EmploymentType employmentType, int weeklyHours) : base(name, telephone, email)
    {
        HourlyRate = hourlyRate;
        SetSchedule(employmentType, weeklyHours);
    }
}
