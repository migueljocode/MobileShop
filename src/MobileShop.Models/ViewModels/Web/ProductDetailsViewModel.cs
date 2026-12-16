namespace MobileShop.Models.ViewModels.Web;

public sealed record ProductDetailsViewModel(
    string Type,
    int ProductId,
    string Manufacturer,
    string Model,
    string Identifier,
    string? Color,
    string OwnerLabel,
    string GuaranteeLabel,
    bool IsSecondHand)
{
    /// <summary>
    /// The product's transaction history. Defaults to an empty list so callers that never populate it
    /// cannot dereference <see langword="null"/>.
    /// </summary>
    public IReadOnlyList<ProductTransactionViewModel> Transactions { get; init; } = [];

    /// <summary>
    /// The manufacturer part number code, or <c>N/A</c> when the phone carries no part number
    /// (or the product is not a phone).
    /// </summary>
    public string PartNumberLabel { get; init; } = "N/A";

    /// <summary>
    /// Whether the part number supports dual SIM, rendered as <c>Yes</c>/<c>No</c>. Stays <c>N/A</c>
    /// when there is no part number, so a missing part number is never shown as <c>No</c>.
    /// </summary>
    public string DualSimLabel { get; init; } = "N/A";

    /// <summary>
    /// Whether the part number supports eSIM, rendered as <c>Yes</c>/<c>No</c>. Stays <c>N/A</c>
    /// when there is no part number, so a missing part number is never shown as <c>No</c>.
    /// </summary>
    public string EsimLabel { get; init; } = "N/A";

    public string? Cpu { get; init; }
    public string? Gpu { get; init; }
    public decimal? DisplaySize { get; init; }
    public string? AppleIdPassword { get; init; }
    public string? SecurityAnswer1 { get; init; }
    public string? SecurityAnswer2 { get; init; }
    public string? SecurityAnswer3 { get; init; }
    public string? Notes { get; init; }
    public string? Connector1Name { get; init; }
    public string? Connector2Name { get; init; }
    public decimal? CableLength { get; init; }
    public int? Wattage { get; init; }
    public bool? Pd { get; init; }
    public int? PortCount { get; init; }
    public IReadOnlyList<string> PortTypes { get; init; } = [];
    public int? CapacityMah { get; init; }
    public int? MaxWattage { get; init; }
    public StorageKind? StorageKind { get; init; }
    public string? StorageCapacityLabel { get; init; }
    public int? Speed { get; init; }
    public HeadphoneKind? HeadphoneKind { get; init; }
    public HeadphoneConnection? HeadphoneConnection { get; init; }
    public bool? NoiseCancelling { get; init; }
    public string? HeadphoneConnectorName { get; init; }
    public bool? HasMicrophone { get; init; }
    public IReadOnlyList<string> CompatibleModels { get; init; } = [];

    // Edit-specific properties
    public int? ColorId { get; init; }
    public long? Price { get; init; }
    public long? PaidPrice { get; init; }
    public decimal? ProfitPercent { get; init; }
    public long? ProfitAmount { get; init; }
    public string? GuaranteeCorporation { get; init; }
    public DateTime? GuaranteeExpiry { get; init; }
    public string? GuaranteeNotes { get; init; }
    public string? IMEI1 { get; init; }
    public string? IMEI2 { get; init; }
    public int? PartNumberId { get; init; }
    public int? ModelId { get; init; }
    public int? TestPeriodDays { get; init; }
    public int? UsedDurationDays { get; init; }
    public string? SecondHandNotes { get; init; }
    public bool SupportsDualSim { get; init; }
    public bool SupportsEsim { get; init; }
    public int? StorageCapacityId { get; init; }
}
