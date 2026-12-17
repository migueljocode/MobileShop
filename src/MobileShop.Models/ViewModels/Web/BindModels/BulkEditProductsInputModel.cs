namespace MobileShop.Models.ViewModels.Web.BindModels;

/// <summary>Input submitted when bulk editing shared properties and pricing across same-type products.</summary>
public sealed class BulkEditProductsInputModel
{
    public List<int> ProductIds { get; set; } = [];

    [Required]
    public string Type { get; set; } = string.Empty;

    public bool UpdatePaidPrice { get; set; }

    [Range(0, MoneyLimits.MaxRials)]
    public long? PaidPrice { get; set; }

    public bool UpdateFinishedPrice { get; set; }

    [Range(0, MoneyLimits.MaxRials)]
    public long? FinishedPrice { get; set; }

    public bool UpdateNotes { get; set; }

    [StringLength(500)]
    public string? Notes { get; set; }

    public bool UpdateColorId { get; set; }
    public int? ColorId { get; set; }

    public bool UpdateIsSecondHand { get; set; }
    public bool? IsSecondHand { get; set; }

    public bool UpdateGuarantee { get; set; }
    public bool ClearGuarantee { get; set; }

    [StringLength(100)]
    public string? GuaranteeCorporation { get; set; }

    [DataType(DataType.Date)]
    public DateTime? GuaranteeExpiry { get; set; }

    [StringLength(500)]
    public string? GuaranteeNotes { get; set; }

    // Phone-specific
    public bool UpdatePartNumberId { get; set; }
    public int? PartNumberId { get; set; }

    public bool UpdateSupportsDualSim { get; set; }
    public bool? SupportsDualSim { get; set; }

    public bool UpdateSupportsEsim { get; set; }
    public bool? SupportsEsim { get; set; }

    // Laptop-specific
    public bool UpdateCpu { get; set; }
    public string? Cpu { get; set; }

    public bool UpdateGpu { get; set; }
    public string? Gpu { get; set; }

    public bool UpdateDisplaySize { get; set; }
    public decimal? DisplaySize { get; set; }

    // Cable-specific
    public bool UpdateConnector1Id { get; set; }
    public int? Connector1Id { get; set; }

    public bool UpdateConnector2Id { get; set; }
    public int? Connector2Id { get; set; }

    public bool UpdateCableLength { get; set; }
    public decimal? CableLength { get; set; }

    // Charger-specific
    public bool UpdateWattage { get; set; }
    public int? Wattage { get; set; }

    public bool UpdatePd { get; set; }
    public bool? Pd { get; set; }

    public bool UpdatePortCount { get; set; }
    public int? PortCount { get; set; }

    // Power Bank-specific
    public bool UpdateCapacityMah { get; set; }
    public int? CapacityMah { get; set; }

    public bool UpdateMaxWattage { get; set; }
    public int? MaxWattage { get; set; }

    public bool UpdatePortTypes { get; set; }
    public List<int> PortTypes { get; set; } = [];

    // Portable Storage-specific
    public bool UpdateStorageKind { get; set; }
    public StorageKind? StorageKind { get; set; }

    public bool UpdateStorageCapacityId { get; set; }
    public int? StorageCapacityId { get; set; }

    public bool UpdateSpeed { get; set; }
    public int? Speed { get; set; }

    // Headphone-specific
    public bool UpdateHeadphoneKind { get; set; }
    public HeadphoneKind? HeadphoneKind { get; set; }

    public bool UpdateHeadphoneConnection { get; set; }
    public HeadphoneConnection? HeadphoneConnection { get; set; }

    public bool UpdateHeadphoneNoiseCancelling { get; set; }
    public bool? HeadphoneNoiseCancelling { get; set; }

    public bool UpdateHeadphoneConnectorId { get; set; }
    public int? HeadphoneConnectorId { get; set; }

    public bool UpdateHeadphoneHasMicrophone { get; set; }
    public bool? HeadphoneHasMicrophone { get; set; }

    // Case / Glass / Camera Lens Protector-specific
    public bool UpdateCompatibleModels { get; set; }
    public List<int> CompatibleModels { get; set; } = [];
}
