namespace MobileShop.Models.ViewModels.Web.BindModels;

/// <summary>Input submitted when creating one or more screen-protector products.</summary>
public sealed class CreateGlassInputModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Select a seller.")]
    public int SellerId { get; set; }
    [Required]
    public int GlassManufacturerId { get; set; }

    /// <summary>The phone models the glass fits; they may come from several manufacturers.</summary>
    public List<int> CompatibleModelIds { get; set; } = [];

    [Range(0, MoneyLimits.MaxRials)]
    public long? Price { get; set; }

    [Range(0, double.MaxValue)]
    public decimal? ProfitPercent { get; set; }

    [Range(0, MoneyLimits.MaxRials)]
    public long? ProfitAmount { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Count must be at least 1.")]
    public int Count { get; set; } = 1;
}
