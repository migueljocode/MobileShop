namespace MobileShop.Models.ViewModels.Web;

/// <summary>Represents whether a shared field holds a single common value or differs across bulk-selected products.</summary>
/// <typeparam name="T">The field value type.</typeparam>
public sealed record BulkFieldState<T>(T? Value, bool IsMixed)
{
    /// <summary>An unset, non-mixed default field state.</summary>
    public static BulkFieldState<T> Empty => new(default, false);
}

/// <summary>Read-only summary row for one selected item inside the bulk edit workspace.</summary>
public sealed record BulkEditProductSummary(
    int ProductId,
    string Type,
    string Title,
    string Identifier,
    long? PaidPrice,
    long? FinishedPrice,
    bool HasBuyTransaction);

/// <summary>Loaded context for same-type bulk editing, including common vs mixed shared field metadata.</summary>
public sealed class BulkEditProductContextViewModel
{
    public bool Succeeded { get; init; } = true;
    public string? ErrorMessage { get; init; }
    public string Type { get; init; } = string.Empty;
    public int? SharedModelId { get; init; }
    public string? SharedManufacturerName { get; init; }
    public string? SharedModelName { get; init; }
    public bool AllHaveBuyTransaction { get; init; }
    public bool AnyHasBuyTransaction { get; init; }
    public bool IsDeviceType { get; init; }
    public bool SupportsColorAndGuarantee { get; init; }
    public IReadOnlyList<int> ProductIds { get; init; } = [];
    public IReadOnlyList<BulkEditProductSummary> SelectedProducts { get; init; } = [];

    public BulkFieldState<long?> PaidPrice { get; init; } = BulkFieldState<long?>.Empty;
    public BulkFieldState<long?> FinishedPrice { get; init; } = BulkFieldState<long?>.Empty;
    public BulkFieldState<string?> Notes { get; init; } = BulkFieldState<string?>.Empty;
    public BulkFieldState<int?> ColorId { get; init; } = BulkFieldState<int?>.Empty;
    public BulkFieldState<bool?> IsSecondHand { get; init; } = BulkFieldState<bool?>.Empty;
    public BulkFieldState<bool?> HasGuarantee { get; init; } = BulkFieldState<bool?>.Empty;
    public BulkFieldState<string?> GuaranteeCorporation { get; init; } = BulkFieldState<string?>.Empty;
    public BulkFieldState<DateTime?> GuaranteeExpiry { get; init; } = BulkFieldState<DateTime?>.Empty;
    public BulkFieldState<string?> GuaranteeNotes { get; init; } = BulkFieldState<string?>.Empty;

    // Phone
    public BulkFieldState<int?> PartNumberId { get; init; } = BulkFieldState<int?>.Empty;
    public BulkFieldState<bool?> SupportsDualSim { get; init; } = BulkFieldState<bool?>.Empty;
    public BulkFieldState<bool?> SupportsEsim { get; init; } = BulkFieldState<bool?>.Empty;

    // Laptop
    public BulkFieldState<string?> Cpu { get; init; } = BulkFieldState<string?>.Empty;
    public BulkFieldState<string?> Gpu { get; init; } = BulkFieldState<string?>.Empty;
    public BulkFieldState<decimal?> DisplaySize { get; init; } = BulkFieldState<decimal?>.Empty;

    // Cable
    public BulkFieldState<int?> Connector1Id { get; init; } = BulkFieldState<int?>.Empty;
    public BulkFieldState<int?> Connector2Id { get; init; } = BulkFieldState<int?>.Empty;
    public BulkFieldState<decimal?> CableLength { get; init; } = BulkFieldState<decimal?>.Empty;

    // Charger
    public BulkFieldState<int?> Wattage { get; init; } = BulkFieldState<int?>.Empty;
    public BulkFieldState<bool?> Pd { get; init; } = BulkFieldState<bool?>.Empty;
    public BulkFieldState<int?> PortCount { get; init; } = BulkFieldState<int?>.Empty;

    // Power Bank
    public BulkFieldState<int?> CapacityMah { get; init; } = BulkFieldState<int?>.Empty;
    public BulkFieldState<int?> MaxWattage { get; init; } = BulkFieldState<int?>.Empty;
    public BulkFieldState<IReadOnlyList<int>> PortTypes { get; init; } = new([], false);

    // Portable Storage
    public BulkFieldState<StorageKind?> StorageKind { get; init; } = BulkFieldState<StorageKind?>.Empty;
    public BulkFieldState<int?> StorageCapacityId { get; init; } = BulkFieldState<int?>.Empty;
    public BulkFieldState<int?> Speed { get; init; } = BulkFieldState<int?>.Empty;

    // Headphone
    public BulkFieldState<HeadphoneKind?> HeadphoneKind { get; init; } = BulkFieldState<HeadphoneKind?>.Empty;
    public BulkFieldState<HeadphoneConnection?> HeadphoneConnection { get; init; } = BulkFieldState<HeadphoneConnection?>.Empty;
    public BulkFieldState<bool?> HeadphoneNoiseCancelling { get; init; } = BulkFieldState<bool?>.Empty;
    public BulkFieldState<int?> HeadphoneConnectorId { get; init; } = BulkFieldState<int?>.Empty;
    public BulkFieldState<bool?> HeadphoneHasMicrophone { get; init; } = BulkFieldState<bool?>.Empty;

    // Case / Glass / Camera Lens Protector
    public BulkFieldState<IReadOnlyList<int>> CompatibleModels { get; init; } = new([], false);

    /// <summary>Creates a failed context carrying a user-facing validation message.</summary>
    public static BulkEditProductContextViewModel Failure(string errorMessage) => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage,
    };
}
