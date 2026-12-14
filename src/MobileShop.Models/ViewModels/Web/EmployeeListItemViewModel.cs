namespace MobileShop.Models.ViewModels.Web;

/// <summary>Represents an employee entry shown in the Reports distribution management list.</summary>
public sealed record EmployeeListItemViewModel(
    int Id,
    string FirstName,
    string LastName,
    string PhoneNumber,
    int SharePercent,
    DateTime HireDate,
    bool IsActive,
    string? Notes)
{
    /// <summary>Gets the employee's trimmed full name.</summary>
    public string FullName => $"{FirstName} {LastName}".Trim();
}
