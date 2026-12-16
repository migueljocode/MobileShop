namespace MobileShop.Models.ViewModels.Web.BindModels;

/// <summary>Input submitted when creating an Apple ID product.</summary>
public sealed class CreateAppleIdInputModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Select a seller.")]
    public int SellerId { get; set; }
    [Range(0, MoneyLimits.MaxRials)]
    public long? Price { get; set; }

    [Range(0, double.MaxValue)]
    public decimal? ProfitPercent { get; set; }

    [Range(0, MoneyLimits.MaxRials)]
    public long? ProfitAmount { get; set; }

    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string Password { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Notes { get; set; }

    [StringLength(100)]
    public string? SecurityAnswer1 { get; set; }

    [StringLength(100)]
    public string? SecurityAnswer2 { get; set; }

    [StringLength(100)]
    public string? SecurityAnswer3 { get; set; }
}
