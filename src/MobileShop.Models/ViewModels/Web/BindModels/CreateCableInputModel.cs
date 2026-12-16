namespace MobileShop.Models.ViewModels.Web.BindModels;

public sealed class CreateCableInputModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Select a seller.")]
    public int SellerId { get; set; }
    [Required] public int ManufacturerId { get; set; }
    [Required] public int ModelId { get; set; }
    public int Connector1Id { get; set; }
    public int Connector2Id { get; set; }
    [Range(0, double.MaxValue)] public decimal Length { get; set; }
    [Range(0, MoneyLimits.MaxRials)] public long? Price { get; set; }
    [Range(0, double.MaxValue)] public decimal? ProfitPercent { get; set; }
    [Range(0, MoneyLimits.MaxRials)] public long? ProfitAmount { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Count must be at least 1.")] public int Count { get; set; } = 1;
}
