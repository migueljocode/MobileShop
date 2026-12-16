namespace MobileShop.Models.ViewModels.Web.BindModels;

public sealed class CreateLaptopInputModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Select a seller.")]
    public int SellerId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Select a manufacturer.")]
    public int ManufacturerId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Select a model.")]
    public int ModelId { get; set; }
    [Range(0, MoneyLimits.MaxRials)] public long? Price { get; set; }
    [Range(0, double.MaxValue)] public decimal? ProfitPercent { get; set; }
    [Range(0, MoneyLimits.MaxRials)] public long? ProfitAmount { get; set; }
    public bool IsSecondHand { get; set; }
    [Range(0, int.MaxValue)] public int? TestPeriodDays { get; set; }
    [StringLength(500)] public string? SecondHandNotes { get; set; }
    public bool HasGuarantee { get; set; }
    [StringLength(100)] public string? GuaranteeCorporation { get; set; }
    [DataType(DataType.Date)] public DateTime? GuaranteeExpiry { get; set; }
    [StringLength(500)] public string? GuaranteeNotes { get; set; }
    [StringLength(500)] public string? Notes { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Select a CPU.")]
    public int CpuId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Select a GPU.")]
    public int? GpuId { get; set; }
    [Range(0.1, double.MaxValue, ErrorMessage = "Display size must be greater than 0.")] public decimal DisplaySize { get; set; }
}
