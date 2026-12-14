namespace MobileShop.Models.ViewModels.Web.BindModels;

/// <summary>Input submitted when creating or updating an employee.</summary>
public sealed class EmployeeInputModel
{
    /// <summary>Gets or sets the employee's first name.</summary>
    [Required(ErrorMessage = "First name is required.")]
    [StringLength(50, ErrorMessage = "First name cannot exceed 50 characters.")]
    public string FirstName { get; set; } = string.Empty;

    /// <summary>Gets or sets the employee's last name.</summary>
    [Required(ErrorMessage = "Last name is required.")]
    [StringLength(50, ErrorMessage = "Last name cannot exceed 50 characters.")]
    public string LastName { get; set; } = string.Empty;

    /// <summary>Gets or sets the employee's phone number.</summary>
    [Required(ErrorMessage = "Phone number is required.")]
    [StringLength(20, ErrorMessage = "Phone number cannot exceed 20 characters.")]
    public string PhoneNumber { get; set; } = string.Empty;

    /// <summary>Gets or sets the employee's profit distribution share percentage.</summary>
    [Range(0, 100, ErrorMessage = "Share percent must be between 0 and 100.")]
    public int SharePercent { get; set; }

    /// <summary>Gets or sets the employee's hire date.</summary>
    [Required(ErrorMessage = "Hire date is required.")]
    public DateTime? HireDate { get; set; }

    /// <summary>Gets or sets whether the employee is currently active in profit distribution.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>Gets or sets optional notes about the employee.</summary>
    [StringLength(500, ErrorMessage = "Notes cannot exceed 500 characters.")]
    public string? Notes { get; set; }
}
