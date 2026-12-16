namespace MobileShop.Web.Pages;

public class IndexModel(IHomeDataService dataService, IProductsDataService productsService) : PageModel
{
    private static readonly HashSet<string> ValidTypes = new(StringComparer.Ordinal)
    {
        "phone",
        "appleid",
        "glass",
        "tablet",
        "smartwatch",
        "laptop",
        "cable",
        "charger",
        "powerbank",
        "portablestorage",
        "headphone",
        "case",
        "cameralensprotector"
    };

    public DashboardStockSummary Stock { get; private set; } = new(0, 0, 0, 0);
    public IReadOnlyList<TransactionCardViewModel> RecentTransactions { get; private set; } = [];

    [BindProperty(SupportsGet = true)]
    public string? Q { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Type { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Availability { get; set; }

    public IReadOnlyList<ProductListItemViewModel> SearchResults { get; private set; } = [];
    public int TotalSearchMatches { get; private set; }
    public bool HasSearched { get; private set; }

    public IReadOnlyList<SelectListItem> TypeOptions { get; } =
    [
        new("All types", "all"),
        new("Phones", "phone"),
        new("Apple IDs", "appleid"),
        new("Glasses", "glass"),
        new("Tablets", "tablet"),
        new("Smart Watches", "smartwatch"),
        new("Laptops", "laptop"),
        new("Cables", "cable"),
        new("Chargers", "charger"),
        new("Power Banks", "powerbank"),
        new("Portable Storages", "portablestorage"),
        new("Headphones", "headphone"),
        new("Cases", "case"),
        new("Camera Lens Protectors", "cameralensprotector")
    ];

    public IReadOnlyList<SelectListItem> AvailabilityOptions { get; } =
    [
        new("All", "all"),
        new("Available", "available"),
        new("Sold", "sold")
    ];

    public static string ToTypeKey(string? type)
        => (type ?? string.Empty).Trim().Replace(" ", string.Empty).ToLowerInvariant();

    public async Task OnGetAsync()
    {
        Stock = await dataService.GetStockAsync();
        RecentTransactions = await dataService.GetRecentTransactionsAsync();

        var normalizedType = ToTypeKey(Type);
        Type = ValidTypes.Contains(normalizedType) ? normalizedType : "all";

        var normalizedAvailability = Availability?.Trim().ToLowerInvariant();
        Availability = normalizedAvailability is "available" or "sold" ? normalizedAvailability : "all";

        if (!string.IsNullOrWhiteSpace(Q) || Type != "all" || Availability != "all")
        {
            HasSearched = true;
            var search = await productsService.SearchInventoryAsync(Q, Type, Availability, take: 20);
            SearchResults = search.Items;
            TotalSearchMatches = search.TotalCount;
        }
    }

    public async Task<IActionResult> OnGetSearchInventoryAsync(
        string? q,
        string? type = null,
        string? availability = null)
    {
        var result = await productsService.SearchInventoryAsync(q, type, availability, take: 20);

        return new JsonResult(new
        {
            totalCount = result.TotalCount,
            items = result.Items.Select(item => new
            {
                productId = item.ProductId,
                type = item.Type,
                typeKey = ToTypeKey(item.Type),
                name = item.Name,
                identifier = item.Identifier,
                partNumberLabel = item.PartNumberLabel,
                color = string.IsNullOrWhiteSpace(item.Color) ? "N/A" : item.Color,
                priceLabel = item.SuggestedPrice.ToTomanOrPlaceholder(),
                isSold = item.IsSold,
                isSecondHand = item.IsSecondHand
            })
        });
    }

    public async Task<IActionResult> OnGetProductDetailsAsync(int id, string type)
    {
        var details = await productsService.GetDetailsAsync(id, type ?? string.Empty);
        if (details is null)
            return NotFound();

        var isSold = !string.Equals(details.OwnerLabel, "Not sold", StringComparison.Ordinal);
        var title = string.IsNullOrWhiteSpace(details.Manufacturer)
            ? details.Model
            : $"{details.Manufacturer} {details.Model}".Trim();

        var dto = new DashboardProductDetailsViewModel(
            ProductId: details.ProductId,
            Type: details.Type,
            TypeKey: ToTypeKey(details.Type),
            Title: title,
            Identifier: details.Identifier,
            PriceLabel: details.Price.ToTomanOrPlaceholder(),
            Color: string.IsNullOrWhiteSpace(details.Color) ? "N/A" : details.Color,
            OwnerLabel: details.OwnerLabel,
            IsSold: isSold,
            IsSecondHand: details.IsSecondHand,
            GuaranteeLabel: details.GuaranteeLabel,
            Specs: BuildSpecs(details),
            CompatibleModels: details.CompatibleModels,
            Transactions: details.Transactions
                .Select(t => new DashboardProductTransactionItem(
                    t.Date.ToJalaliDateString(),
                    t.Direction.ToString(),
                    t.FinishedPrice.ToTomanOrPlaceholder(),
                    t.SellerLabel,
                    t.CustomerLabel))
                .ToList());

        return new JsonResult(dto);
    }

    private static string OrNa(string? value)
        => string.IsNullOrWhiteSpace(value) ? "N/A" : value;

    private static IReadOnlyList<ProductDetailSpecItem> BuildSpecs(ProductDetailsViewModel details)
    {
        return details.Type switch
        {
            "Phone" =>
            [
                new("Part number", details.PartNumberLabel),
                new("Dual SIM", details.DualSimLabel),
                new("eSIM", details.EsimLabel)
            ],
            "Apple ID" =>
            [
                new("Password", OrNa(details.AppleIdPassword)),
                new("Q1 (best friend)", OrNa(details.SecurityAnswer1)),
                new("Q2 (dream job)", OrNa(details.SecurityAnswer2)),
                new("Q3 (parents meet)", OrNa(details.SecurityAnswer3)),
                new("Notes", OrNa(details.Notes))
            ],
            "Laptop" =>
            [
                new("CPU", OrNa(details.Cpu)),
                new("GPU", OrNa(details.Gpu)),
                new("Screen size", details.DisplaySize.HasValue ? $"{details.DisplaySize.Value:0.##} inches" : "N/A"),
                new("Device notes", OrNa(details.Notes))
            ],
            "Tablet" or "Smart Watch" =>
            [
                new("Device notes", OrNa(details.Notes))
            ],
            "Cable" =>
            [
                new("Connector 1", OrNa(details.Connector1Name)),
                new("Connector 2", OrNa(details.Connector2Name)),
                new("Length", details.CableLength.HasValue ? details.CableLength.Value.ToString(CultureInfo.InvariantCulture) : "N/A"),
                new("Notes", OrNa(details.Notes))
            ],
            "Charger" =>
            [
                new("Wattage", details.Wattage.HasValue ? $"{details.Wattage.Value} W" : "N/A"),
                new("PD", details.Pd == true ? "Yes" : "No"),
                new("Ports", details.PortCount?.ToString(CultureInfo.InvariantCulture) ?? "N/A"),
                new("Notes", OrNa(details.Notes))
            ],
            "Power Bank" =>
            [
                new("Capacity", details.CapacityMah.HasValue ? $"{details.CapacityMah.Value} mAh" : "N/A"),
                new("Max wattage", details.MaxWattage.HasValue ? $"{details.MaxWattage.Value} W" : "N/A"),
                new("PD", details.Pd == true ? "Yes" : "No"),
                new("Ports", details.PortCount?.ToString(CultureInfo.InvariantCulture) ?? "N/A"),
                new("Port types", details.PortTypes.Count > 0 ? string.Join(", ", details.PortTypes) : "N/A"),
                new("Notes", OrNa(details.Notes))
            ],
            "Portable Storage" =>
            [
                new("Storage kind", details.StorageKind?.ToString() ?? "N/A"),
                new("Capacity", OrNa(details.StorageCapacityLabel)),
                new("Speed", details.Speed.HasValue ? $"{details.Speed.Value} MB/s" : "N/A"),
                new("Notes", OrNa(details.Notes))
            ],
            "Headphone" =>
            [
                new("Kind", details.HeadphoneKind?.ToString() ?? "N/A"),
                new("Connection", details.HeadphoneConnection?.ToString() ?? "N/A"),
                new("Noise cancelling", details.NoiseCancelling == true ? "Yes" : "No"),
                new("Connector", OrNa(details.HeadphoneConnectorName)),
                new("Microphone", details.HasMicrophone.HasValue ? (details.HasMicrophone.Value ? "Yes" : "No") : "N/A"),
                new("Notes", OrNa(details.Notes))
            ],
            "Case" or "Glass" or "Camera Lens Protector" =>
            [
                new("Notes", OrNa(details.Notes))
            ],
            _ => []
        };
    }
}
