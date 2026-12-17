namespace MobileShop.Services.DataServices.Dal;

/// <summary>Provides the catalog and creation operations for the Products area.</summary>
/// <remarks>
/// The repositories cover product types, shared catalog entities (including CPU/GPU lookups), and transactions. There is no
/// <see cref="Product"/> repo because each create path builds the product row inline and it is persisted by
/// cascade through the phone or Apple-ID insert, and no <see cref="SecondHand"/> repo (the second-hand profile is
/// a <see cref="Product"/> navigation, not a separate write).
/// </remarks>
public class ProductsDataService(
    IBaseRepo<Phone> phones,
    IBaseRepo<AppleId> appleIds,
    IBaseRepo<Seller> sellers,
    IBaseRepo<Customer> customers,
    IBaseRepo<Person> people,
    IBaseRepo<Manufacturer> manufacturers,
    IBaseRepo<Model> models,
    IBaseRepo<Category> categories,
    IBaseRepo<MobileShop.Models.Entities.Color> colors,
    IBaseRepo<Guarantee> guarantees,
    IBaseRepo<Transaction> transactions,
    IBaseRepo<PartNumber> partNumbers,
    IBaseRepo<Product> products,
    IBaseRepo<StorageCapacity> storageCapacities,
    IBaseRepo<Cpu> cpus,
    IBaseRepo<Gpu> gpus,
    IBaseRepo<Connector> connectors,
    ILogger<ProductsDataService> logger)
    : IProductsDataService
{
    // Product creation represents stock intake, so its paid cost is recorded as a Buy leg.
    private const string PhoneCategoryName = "Phone";

    private static readonly string[] EditIncludes =
    [
        "ModelNavigation",
        "ModelNavigation.ManufacturerNavigation",
        "Transactions",
        "ColorNavigation",
        "SecondHandProfile",
        "GuaranteeProfile",
        "PhoneProfile",
        "PhoneProfile.PartNumberNavigation",
        "TabletProfile",
        "SmartWatchProfile",
        "LaptopProfile",
        "LaptopProfile.CpuNavigation",
        "LaptopProfile.GpuNavigation",
        "AppleIdProfile",
        "CableProfile",
        "ChargerProfile",
        "PowerBankProfile",
        "PowerBankProfile.Ports",
        "PortableStorageProfile",
        "PortableStorageProfile.StorageCapacityNavigation",
        "HeadphoneProfile",
        "CaseProfile",
        "CaseProfile.ModelFits",
        "CaseProfile.ModelFits.ModelNavigation",
        "GlassProfile",
        "GlassProfile.ModelFits",
        "GlassProfile.ModelFits.ModelNavigation",
        "CameraLensProtectorProfile",
        "CameraLensProtectorProfile.ModelFits",
        "CameraLensProtectorProfile.ModelFits.ModelNavigation"
    ];

    /// <summary>Gets the structured logger for this products service.</summary>
    protected ILogger<ProductsDataService> Logger { get; } = logger;

    private sealed record InventorySearchEntry(
        ProductListItemViewModel Item,
        string? SecondaryIdentifier,
        string? Barcode)
    {
        public List<string>? CompatibleModels { get; init; }
    }

    /// <inheritdoc />
    public async Task<InventorySearchResult> SearchInventoryAsync(
        string? query,
        string? type = null,
        string? availability = null,
        int take = 20)
    {
        var normalizedType = NormalizeDetailsType(type);
        var normalizedAvailability = availability?.Trim().ToLowerInvariant();
        var normalizedQuery = query?.Trim();
        var limit = Math.Clamp(take, 1, 100);
        var showAll = normalizedType is not (
            "phone" or "appleid" or "glass" or "tablet" or "smartwatch" or "laptop" or
            "cable" or "charger" or "powerbank" or "portablestorage" or "headphone" or
            "case" or "cameralensprotector");

        if (string.IsNullOrWhiteSpace(normalizedQuery) &&
            showAll &&
            normalizedAvailability is not ("available" or "sold"))
        {
            return new InventorySearchResult([], 0);
        }

        var entries = new List<InventorySearchEntry>();

        if (showAll || normalizedType == "phone")
        {
            entries.AddRange(await phones.SelectAllAsync(phone => new InventorySearchEntry(
                new ProductListItemViewModel(
                    phone.Id,
                    phone.ProductId,
                    "Phone",
                    phone.ProductNavigation.ModelNavigation.ManufacturerNavigation.Name + " " + phone.ProductNavigation.ModelNavigation.Name,
                    "IMEI: " + phone.IMEI1,
                    phone.ProductNavigation.ColorNavigation == null ? null : phone.ProductNavigation.ColorNavigation.Name,
                    phone.ProductNavigation.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                    phone.ProductNavigation.SecondHandProfile != null)
                {
                    PartNumberLabel = phone.PartNumberNavigation == null ? "N/A" : phone.PartNumberNavigation.Code,
                    SuggestedPrice = phone.ProductNavigation.Price,
                    ManufacturerId = phone.ProductNavigation.ModelNavigation.ManufacturerId,
                    ManufacturerName = phone.ProductNavigation.ModelNavigation.ManufacturerNavigation.Name,
                    ModelId = phone.ProductNavigation.ModelId,
                    ModelName = phone.ProductNavigation.ModelNavigation.Name,
                },
                phone.IMEI2,
                phone.ProductNavigation.Barcode)));
        }

        if (showAll || normalizedType == "appleid")
        {
            entries.AddRange(await appleIds.SelectAllAsync(appleId => new InventorySearchEntry(
                new ProductListItemViewModel(
                    appleId.Id,
                    appleId.ProductId,
                    "Apple ID",
                    appleId.ProductNavigation.Transactions
                        .Where(t => t.Direction == TransactionDirection.Sell)
                        .OrderByDescending(t => t.Date)
                        .Select(t => t.CustomerNavigation.PersonNavigation == null ? null : t.CustomerNavigation.PersonNavigation.FirstName + " " + t.CustomerNavigation.PersonNavigation.LastName)
                        .FirstOrDefault() ?? "N/A",
                    appleId.Email,
                    null,
                    appleId.ProductNavigation.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                    appleId.ProductNavigation.SecondHandProfile != null)
                {
                    SuggestedPrice = appleId.ProductNavigation.Price,
                    ManufacturerId = appleId.ProductNavigation.ModelNavigation.ManufacturerId,
                    ManufacturerName = appleId.ProductNavigation.ModelNavigation.ManufacturerNavigation.Name,
                    ModelId = appleId.ProductNavigation.ModelId,
                    ModelName = appleId.ProductNavigation.ModelNavigation.Name,
                },
                null,
                appleId.ProductNavigation.Barcode)));
        }

        if (showAll || normalizedType == "glass")
        {
            entries.AddRange(await products.SelectAllAsync(
                product => product.GlassProfile != null,
                product => new InventorySearchEntry(
                    new ProductListItemViewModel(
                        product.Id,
                        product.Id,
                        "Glass",
                        product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name,
                        "Barcode: " + product.Barcode,
                        null,
                        product.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                        product.SecondHandProfile != null)
                    {
                        SuggestedPrice = product.Price,
                        ManufacturerId = product.ModelNavigation.ManufacturerId,
                        ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name,
                        ModelId = product.ModelId,
                        ModelName = product.ModelNavigation.Name,
                    },
                    null,
                    product.Barcode)
                {
                    CompatibleModels = product.GlassProfile!.ModelFits
                        .Where(f => !f.IsDeleted)
                        .Select(f => f.ModelNavigation.ManufacturerNavigation.Name + " " + f.ModelNavigation.Name)
                        .ToList(),
                }));
        }

        if (showAll || normalizedType == "tablet")
        {
            entries.AddRange(await products.SelectAllAsync(
                product => product.TabletProfile != null,
                product => new InventorySearchEntry(
                    new ProductListItemViewModel(
                        product.Id,
                        product.Id,
                        "Tablet",
                        product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name,
                        "Barcode: " + product.Barcode,
                        product.ColorNavigation == null ? null : product.ColorNavigation.Name,
                        product.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                        product.SecondHandProfile != null)
                    {
                        SuggestedPrice = product.Price,
                        ManufacturerId = product.ModelNavigation.ManufacturerId,
                        ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name,
                        ModelId = product.ModelId,
                        ModelName = product.ModelNavigation.Name,
                    },
                    null,
                    product.Barcode)));
        }

        if (showAll || normalizedType == "smartwatch")
        {
            entries.AddRange(await products.SelectAllAsync(
                product => product.SmartWatchProfile != null,
                product => new InventorySearchEntry(
                    new ProductListItemViewModel(
                        product.Id,
                        product.Id,
                        "Smart Watch",
                        product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name,
                        "Barcode: " + product.Barcode,
                        product.ColorNavigation == null ? null : product.ColorNavigation.Name,
                        product.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                        product.SecondHandProfile != null)
                    {
                        SuggestedPrice = product.Price,
                        ManufacturerId = product.ModelNavigation.ManufacturerId,
                        ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name,
                        ModelId = product.ModelId,
                        ModelName = product.ModelNavigation.Name,
                    },
                    null,
                    product.Barcode)));
        }

        if (showAll || normalizedType == "laptop")
        {
            entries.AddRange(await products.SelectAllAsync(
                product => product.LaptopProfile != null,
                product => new InventorySearchEntry(
                    new ProductListItemViewModel(
                        product.Id,
                        product.Id,
                        "Laptop",
                        product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name,
                        "Barcode: " + product.Barcode,
                        product.ColorNavigation == null ? null : product.ColorNavigation.Name,
                        product.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                        product.SecondHandProfile != null)
                    {
                        SuggestedPrice = product.Price,
                        ManufacturerId = product.ModelNavigation.ManufacturerId,
                        ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name,
                        ModelId = product.ModelId,
                        ModelName = product.ModelNavigation.Name,
                    },
                    null,
                    product.Barcode)));
        }

        if (showAll || normalizedType == "cable")
        {
            entries.AddRange(await products.SelectAllAsync(
                product => product.CableProfile != null,
                product => new InventorySearchEntry(
                    new ProductListItemViewModel(
                        product.Id,
                        product.Id,
                        "Cable",
                        product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name,
                        "Barcode: " + product.Barcode,
                        null,
                        product.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                        product.SecondHandProfile != null)
                    {
                        SuggestedPrice = product.Price,
                        ManufacturerId = product.ModelNavigation.ManufacturerId,
                        ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name,
                        ModelId = product.ModelId,
                        ModelName = product.ModelNavigation.Name,
                    },
                    null,
                    product.Barcode)));
        }

        if (showAll || normalizedType == "charger")
        {
            entries.AddRange(await products.SelectAllAsync(
                product => product.ChargerProfile != null,
                product => new InventorySearchEntry(
                    new ProductListItemViewModel(
                        product.Id,
                        product.Id,
                        "Charger",
                        product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name,
                        "Barcode: " + product.Barcode,
                        null,
                        product.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                        product.SecondHandProfile != null)
                    {
                        SuggestedPrice = product.Price,
                        ManufacturerId = product.ModelNavigation.ManufacturerId,
                        ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name,
                        ModelId = product.ModelId,
                        ModelName = product.ModelNavigation.Name,
                    },
                    null,
                    product.Barcode)));
        }

        if (showAll || normalizedType == "powerbank")
        {
            entries.AddRange(await products.SelectAllAsync(
                product => product.PowerBankProfile != null,
                product => new InventorySearchEntry(
                    new ProductListItemViewModel(
                        product.Id,
                        product.Id,
                        "Power Bank",
                        product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name,
                        "Barcode: " + product.Barcode,
                        null,
                        product.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                        product.SecondHandProfile != null)
                    {
                        SuggestedPrice = product.Price,
                        ManufacturerId = product.ModelNavigation.ManufacturerId,
                        ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name,
                        ModelId = product.ModelId,
                        ModelName = product.ModelNavigation.Name,
                    },
                    null,
                    product.Barcode)));
        }

        if (showAll || normalizedType == "portablestorage")
        {
            entries.AddRange(await products.SelectAllAsync(
                product => product.PortableStorageProfile != null,
                product => new InventorySearchEntry(
                    new ProductListItemViewModel(
                        product.Id,
                        product.Id,
                        "Portable Storage",
                        product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name,
                        "Barcode: " + product.Barcode,
                        null,
                        product.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                        product.SecondHandProfile != null)
                    {
                        SuggestedPrice = product.Price,
                        ManufacturerId = product.ModelNavigation.ManufacturerId,
                        ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name,
                        ModelId = product.ModelId,
                        ModelName = product.ModelNavigation.Name,
                    },
                    null,
                    product.Barcode)));
        }

        if (showAll || normalizedType == "headphone")
        {
            entries.AddRange(await products.SelectAllAsync(
                product => product.HeadphoneProfile != null,
                product => new InventorySearchEntry(
                    new ProductListItemViewModel(
                        product.Id,
                        product.Id,
                        "Headphone",
                        product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name,
                        "Barcode: " + product.Barcode,
                        product.ColorNavigation == null ? null : product.ColorNavigation.Name,
                        product.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                        product.SecondHandProfile != null)
                    {
                        SuggestedPrice = product.Price,
                        ManufacturerId = product.ModelNavigation.ManufacturerId,
                        ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name,
                        ModelId = product.ModelId,
                        ModelName = product.ModelNavigation.Name,
                    },
                    null,
                    product.Barcode)));
        }

        if (showAll || normalizedType == "case")
        {
            entries.AddRange(await products.SelectAllAsync(
                product => product.CaseProfile != null,
                product => new InventorySearchEntry(
                    new ProductListItemViewModel(
                        product.Id,
                        product.Id,
                        "Case",
                        product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name,
                        "Barcode: " + product.Barcode,
                        null,
                        product.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                        product.SecondHandProfile != null)
                    {
                        SuggestedPrice = product.Price,
                        ManufacturerId = product.ModelNavigation.ManufacturerId,
                        ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name,
                        ModelId = product.ModelId,
                        ModelName = product.ModelNavigation.Name,
                    },
                    null,
                    product.Barcode)
                {
                    CompatibleModels = product.CaseProfile!.ModelFits
                        .Where(f => !f.IsDeleted)
                        .Select(f => f.ModelNavigation.ManufacturerNavigation.Name + " " + f.ModelNavigation.Name)
                        .ToList(),
                }));
        }

        if (showAll || normalizedType == "cameralensprotector")
        {
            entries.AddRange(await products.SelectAllAsync(
                product => product.CameraLensProtectorProfile != null,
                product => new InventorySearchEntry(
                    new ProductListItemViewModel(
                        product.Id,
                        product.Id,
                        "Camera Lens Protector",
                        product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name,
                        "Barcode: " + product.Barcode,
                        null,
                        product.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                        product.SecondHandProfile != null)
                    {
                        SuggestedPrice = product.Price,
                        ManufacturerId = product.ModelNavigation.ManufacturerId,
                        ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name,
                        ModelId = product.ModelId,
                        ModelName = product.ModelNavigation.Name,
                    },
                    null,
                    product.Barcode)
                {
                    CompatibleModels = product.CameraLensProtectorProfile!.ModelFits
                        .Where(f => !f.IsDeleted)
                        .Select(f => f.ModelNavigation.ManufacturerNavigation.Name + " " + f.ModelNavigation.Name)
                        .ToList(),
                }));
        }

        IEnumerable<InventorySearchEntry> filtered = normalizedAvailability switch
        {
            "available" => entries.Where(entry => !entry.Item.IsSold),
            "sold" => entries.Where(entry => entry.Item.IsSold),
            _ => entries,
        };

        if (!string.IsNullOrWhiteSpace(normalizedQuery))
        {
            var tokens = normalizedQuery.Split(
                (char[]?)null,
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            filtered = filtered.Where(entry =>
            {
                var compatibleText = entry.CompatibleModels is { Count: > 0 }
                    ? string.Join(" ", entry.CompatibleModels)
                    : null;

                return tokens.All(token =>
                    ContainsToken(entry.Item.Type, token) ||
                    ContainsToken(entry.Item.Name, token) ||
                    ContainsToken(entry.Item.ManufacturerName, token) ||
                    ContainsToken(entry.Item.ModelName, token) ||
                    ContainsToken(entry.Item.Identifier, token) ||
                    ContainsToken(entry.Item.Color, token) ||
                    ContainsToken(entry.Item.PartNumberLabel, token) ||
                    ContainsToken(entry.SecondaryIdentifier, token) ||
                    ContainsToken(entry.Barcode, token) ||
                    ContainsToken(compatibleText, token));
            });
        }

        var matches = filtered
            .OrderBy(entry => entry.Item.IsSold)
            .ThenBy(entry => entry.Item.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Item.ProductId)
            .ToList();

        return new InventorySearchResult(
            matches.Take(limit).Select(entry => entry.Item).ToList(),
            matches.Count);
    }

    private static bool ContainsToken(string? source, string token)
        => !string.IsNullOrWhiteSpace(source) && source.Contains(token, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductListItemViewModel>> GetInventoryRowsAsync(string? type = null, int? partNumberId = null, string? availability = null)
    {
        var rows = new List<ProductListItemViewModel>();
        var normalizedType = type?.Trim().ToLowerInvariant();
        var showAll = string.IsNullOrEmpty(normalizedType) || normalizedType == "all" || normalizedType is not ("phone" or "appleid" or "glass" or "tablet" or "smartwatch" or "laptop" or "cable" or "charger" or "powerbank" or "portablestorage" or "headphone" or "case" or "cameralensprotector");
        var hasPartNumberFilter = partNumberId is > 0;
        if (showAll || normalizedType == "phone")
        {
            Expression<Func<Phone, ProductListItemViewModel>> project = phone => new ProductListItemViewModel(
                phone.Id,
                phone.ProductId,
                "Phone",
                phone.ProductNavigation.ModelNavigation.ManufacturerNavigation.Name + " " + phone.ProductNavigation.ModelNavigation.Name,
                "IMEI: " + phone.IMEI1,
                phone.ProductNavigation.ColorNavigation == null ? null : phone.ProductNavigation.ColorNavigation.Name,
                phone.ProductNavigation.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                phone.ProductNavigation.SecondHandProfile != null)
            {
                PartNumberLabel = phone.PartNumberNavigation == null ? "N/A" : phone.PartNumberNavigation.Code,
                SuggestedPrice = phone.ProductNavigation.Price,
            };

            // The predicate is only applied when a part number is actually selected, so a
            // zero/negative id can never silently drop every phone.
            var phoneRows = hasPartNumberFilter
                ? await phones.SelectAllAsync(phone => phone.PartNumberId == partNumberId, project)
                : await phones.SelectAllAsync(project);

            rows.AddRange(phoneRows.OrderBy(row => row.ProductId));
        }

        // Apple IDs never carry a part number, so an active part-number filter excludes them entirely.
        if ((showAll || normalizedType == "appleid") && !hasPartNumberFilter)
            rows.AddRange((await appleIds.SelectAllAsync(
                appleId => new ProductListItemViewModel(
                    appleId.Id,
                    appleId.ProductId,
                    "Apple ID",
                    appleId.ProductNavigation.Transactions
                        .Where(t => t.Direction == TransactionDirection.Sell)
                        .OrderByDescending(t => t.Date)
                        .Select(t => t.CustomerNavigation.PersonNavigation == null ? null : t.CustomerNavigation.PersonNavigation.FirstName + " " + t.CustomerNavigation.PersonNavigation.LastName)
                        .FirstOrDefault() ?? "N/A",
                    appleId.Email,
                    null,
                    appleId.ProductNavigation.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                    appleId.ProductNavigation.SecondHandProfile != null)
                {
                    SuggestedPrice = appleId.ProductNavigation.Price,
                }))
                .OrderBy(row => row.ProductId));

        // Glass is stored as a Product with a Glass profile, so it has no separate subtype repository.
        if (showAll || normalizedType == "glass")
        {
            Expression<Func<Product, ProductListItemViewModel>> project = product => new ProductListItemViewModel(
                product.Id,
                product.Id,
                "Glass",
                product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name,
                "Barcode: " + product.Barcode,
                null,
                product.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                product.SecondHandProfile != null)
            {
                SuggestedPrice = product.Price,
            };

            rows.AddRange((await products.SelectAllAsync(product => product.GlassProfile != null, project))
                .OrderBy(row => row.ProductId));
        }

        if (showAll || normalizedType == "tablet")
            rows.AddRange((await products.SelectAllAsync(product => product.TabletProfile != null, product => new ProductListItemViewModel(product.Id, product.Id, "Tablet", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price })).OrderBy(row => row.ProductId));
        if (showAll || normalizedType == "smartwatch")
            rows.AddRange((await products.SelectAllAsync(product => product.SmartWatchProfile != null, product => new ProductListItemViewModel(product.Id, product.Id, "Smart Watch", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price })).OrderBy(row => row.ProductId));
        if (showAll || normalizedType == "laptop")
            rows.AddRange((await products.SelectAllAsync(product => product.LaptopProfile != null, product => new ProductListItemViewModel(product.Id, product.Id, "Laptop", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price })).OrderBy(row => row.ProductId));
        if (showAll || normalizedType == "cable")
            rows.AddRange((await products.SelectAllAsync(product => product.CableProfile != null, product => new ProductListItemViewModel(product.Id, product.Id, "Cable", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price })).OrderBy(row => row.ProductId));
        if (showAll || normalizedType == "charger")
            rows.AddRange((await products.SelectAllAsync(product => product.ChargerProfile != null, product => new ProductListItemViewModel(product.Id, product.Id, "Charger", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price })).OrderBy(row => row.ProductId));
        if (showAll || normalizedType == "powerbank")
            rows.AddRange((await products.SelectAllAsync(product => product.PowerBankProfile != null, product => new ProductListItemViewModel(product.Id, product.Id, "Power Bank", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price })).OrderBy(row => row.ProductId));
        if (showAll || normalizedType == "portablestorage")
            rows.AddRange((await products.SelectAllAsync(product => product.PortableStorageProfile != null, product => new ProductListItemViewModel(product.Id, product.Id, "Portable Storage", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price })).OrderBy(row => row.ProductId));
        if (showAll || normalizedType == "headphone")
            rows.AddRange((await products.SelectAllAsync(product => product.HeadphoneProfile != null, product => new ProductListItemViewModel(product.Id, product.Id, "Headphone", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price })).OrderBy(row => row.ProductId));
        if (showAll || normalizedType == "case")
            rows.AddRange((await products.SelectAllAsync(product => product.CaseProfile != null, product => new ProductListItemViewModel(product.Id, product.Id, "Case", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price })).OrderBy(row => row.ProductId));
        if (showAll || normalizedType == "cameralensprotector")
            rows.AddRange((await products.SelectAllAsync(product => product.CameraLensProtectorProfile != null, product => new ProductListItemViewModel(product.Id, product.Id, "Camera Lens Protector", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price })).OrderBy(row => row.ProductId));

        var filteredRows = availability switch
        {
            "available" => rows.Where(row => !row.IsSold),
            "sold" => rows.Where(row => row.IsSold),
            _ => rows,
        };

        return filteredRows.ToList().AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductListItemViewModel>> GetSecondHandRowsAsync()
    {
        var phoneRows = (await phones.SelectAllAsync(
            phone => phone.ProductNavigation.SecondHandProfile != null,
            phone => new ProductListItemViewModel(
                phone.Id,
                phone.ProductId,
                "Phone",
                phone.ProductNavigation.ModelNavigation.ManufacturerNavigation.Name + " " + phone.ProductNavigation.ModelNavigation.Name,
                "IMEI: " + phone.IMEI1,
                phone.ProductNavigation.ColorNavigation == null ? null : phone.ProductNavigation.ColorNavigation.Name,
                phone.ProductNavigation.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                phone.ProductNavigation.SecondHandProfile != null)
            {
                PartNumberLabel = phone.PartNumberNavigation == null ? "N/A" : phone.PartNumberNavigation.Code,
            }))
            .OrderBy(row => row.ProductId)
            .ToList();

        var appleRows = (await appleIds.SelectAllAsync(
            appleId => appleId.ProductNavigation.SecondHandProfile != null,
            appleId => new ProductListItemViewModel(
                appleId.Id,
                appleId.ProductId,
                "Apple ID",
                appleId.ProductNavigation.ModelNavigation.ManufacturerNavigation.Name + " " + appleId.ProductNavigation.ModelNavigation.Name,
                appleId.Email,
                null,
                appleId.ProductNavigation.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                appleId.ProductNavigation.SecondHandProfile != null)))
            .OrderBy(row => row.ProductId)
            .ToList();

        var tabletRows = (await products.SelectAllAsync(product => product.TabletProfile != null && product.SecondHandProfile != null, product => new ProductListItemViewModel(product.Id, product.Id, "Tablet", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), true))).OrderBy(row => row.ProductId).ToList();
        var watchRows = (await products.SelectAllAsync(product => product.SmartWatchProfile != null && product.SecondHandProfile != null, product => new ProductListItemViewModel(product.Id, product.Id, "Smart Watch", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), true))).OrderBy(row => row.ProductId).ToList();
        var laptopRows = (await products.SelectAllAsync(product => product.LaptopProfile != null && product.SecondHandProfile != null, product => new ProductListItemViewModel(product.Id, product.Id, "Laptop", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), true))).OrderBy(row => row.ProductId).ToList();
        return phoneRows.Concat(appleRows).Concat(tabletRows).Concat(watchRows).Concat(laptopRows).ToList().AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<ServiceResult> SoftDeleteProductAsync(int productId)
    {
        if (productId <= 0)
            return new ServiceResult(false, "The product could not be found.");

        var product = await products.FindAsync(productId);
        if (product is null)
            return new ServiceResult(false, "The product could not be found.");

        product.IsDeleted = true;
        var deleted = await products.SaveChangesAsync();
        if (deleted <= 0)
        {
            Logger.LogWarning("Failed to soft delete Product Id={Id}", productId);
            return new ServiceResult(false, "The product could not be removed.");
        }

        return new ServiceResult(true, null, null, product.Id);
    }

    /// <inheritdoc />
    public async Task<ServiceResult> SoftDeleteProductsAsync(IReadOnlyCollection<int> productIds)
    {
        if (productIds is null || productIds.Count == 0)
            return new ServiceResult(false, "Select at least one product to remove.");
        if (productIds.Any(id => id <= 0))
            return new ServiceResult(false, "Select valid products to remove.");

        var distinctIds = productIds.Distinct().ToList();
        var liveCount = await products.CountAsync(product => distinctIds.Contains(product.Id));
        if (liveCount != distinctIds.Count)
            return new ServiceResult(false, "One or more selected products could not be found.");

        var deleted = await products.DeleteRangeAsync(product => distinctIds.Contains(product.Id));
        if (deleted <= 0)
        {
            Logger.LogWarning("Failed to soft delete Products Ids={Ids}", string.Join(",", distinctIds));
            return new ServiceResult(false, "The selected products could not be removed.");
        }

        Logger.LogInformation("Soft deleted {Count} products: {Ids}", deleted, string.Join(",", distinctIds));
        return new ServiceResult(true, null);
    }

    /// <inheritdoc />
    public async Task<ProductDetailsViewModel?> GetDetailsAsync(int id, string type)
    {
        type = NormalizeDetailsType(type);
        if (type is not ("phone" or "appleid" or "glass" or "tablet" or "smartwatch" or "laptop" or "cable" or "charger" or "powerbank" or "portablestorage" or "headphone" or "case" or "cameralensprotector"))
            return null;

        ProductDetailsViewModel? details;

        if (string.Equals(type, "glass", StringComparison.OrdinalIgnoreCase))
        {
            details = await products.SelectAsync(
                id,
                product => new ProductDetailsViewModel(
                    "Glass",
                    product.Id,
                    product.ModelNavigation.ManufacturerNavigation.Name,
                    product.ModelNavigation.Name,
                    "Barcode: " + product.Barcode,
                    null,
                    product.Transactions
                        .Where(t => t.Direction == TransactionDirection.Sell)
                        .OrderByDescending(t => t.Date)
                        .Select(t => t.CustomerNavigation.PersonNavigation)
                        .Select(person => person.FirstName + " " + person.LastName)
                        .FirstOrDefault() ?? "Not sold",
                    product.GuaranteeProfile == null
                        ? "None"
                        : product.GuaranteeProfile.Corporation + " until " + product.GuaranteeProfile.ExpirationDate,
                        product.SecondHandProfile != null)
                    {
                        CompatibleModels = product.GlassProfile!.ModelFits
                            .Where(fit => !fit.IsDeleted)
                            .Select(fit => fit.ModelNavigation.Name)
                            .ToList(),
                        Price = product.Price,
                        Notes = product.GlassProfile!.Notes,
                    });
        }
        else if (string.Equals(type, "appleid", StringComparison.OrdinalIgnoreCase))
        {
            details = await products.SelectAsync(
                product => product.Id == id && product.AppleIdProfile != null,
                product => new ProductDetailsViewModel(
                    "Apple ID",
                    product.Id,
                    product.ModelNavigation.ManufacturerNavigation.Name,
                    product.ModelNavigation.Name,
                    "Email: " + product.AppleIdProfile!.Email,
                    null,
                    product.Transactions
                        .Where(t => t.Direction == TransactionDirection.Sell)
                        .OrderByDescending(t => t.Date)
                        .Select(t => t.CustomerNavigation.PersonNavigation)
                        .Select(person => person.FirstName + " " + person.LastName)
                        .FirstOrDefault() ?? "Not sold",
                    product.GuaranteeProfile == null
                        ? "None"
                        : product.GuaranteeProfile.Corporation + " until " + product.GuaranteeProfile.ExpirationDate,
                    product.SecondHandProfile != null)
                {
                    AppleIdPassword = product.AppleIdProfile!.Password,
                    SecurityAnswer1 = product.AppleIdProfile!.SecurityAnswer1,
                    SecurityAnswer2 = product.AppleIdProfile!.SecurityAnswer2,
                    SecurityAnswer3 = product.AppleIdProfile!.SecurityAnswer3,
                    Price = product.Price,
                    Notes = product.AppleIdProfile!.Notes,
                });
        }
        else if (string.Equals(type, "tablet", StringComparison.OrdinalIgnoreCase))
        {
            details = await products.SelectAsync(id, product => new ProductDetailsViewModel("Tablet", product.Id, product.ModelNavigation.ManufacturerNavigation.Name, product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Where(t => t.Direction == TransactionDirection.Sell).OrderByDescending(t => t.Date).Select(t => t.CustomerNavigation.PersonNavigation).Select(person => person.FirstName + " " + person.LastName).FirstOrDefault() ?? "Not sold", product.GuaranteeProfile == null ? "None" : product.GuaranteeProfile.Corporation + " until " + product.GuaranteeProfile.ExpirationDate.ToString("d"), product.SecondHandProfile != null) { Price = product.Price, Notes = product.TabletProfile!.Notes });
        }
        else if (string.Equals(type, "smartwatch", StringComparison.OrdinalIgnoreCase))
        {
            details = await products.SelectAsync(id, product => new ProductDetailsViewModel("Smart Watch", product.Id, product.ModelNavigation.ManufacturerNavigation.Name, product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Where(t => t.Direction == TransactionDirection.Sell).OrderByDescending(t => t.Date).Select(t => t.CustomerNavigation.PersonNavigation).Select(person => person.FirstName + " " + person.LastName).FirstOrDefault() ?? "Not sold", product.GuaranteeProfile == null ? "None" : product.GuaranteeProfile.Corporation + " until " + product.GuaranteeProfile.ExpirationDate.ToString("d"), product.SecondHandProfile != null) { Price = product.Price, Notes = product.SmartWatchProfile!.Notes });
        }
        else if (string.Equals(type, "laptop", StringComparison.OrdinalIgnoreCase))
        {
            details = await products.SelectAsync(id, product => new ProductDetailsViewModel("Laptop", product.Id, product.ModelNavigation.ManufacturerNavigation.Name, product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Where(t => t.Direction == TransactionDirection.Sell).OrderByDescending(t => t.Date).Select(t => t.CustomerNavigation.PersonNavigation).Select(person => person.FirstName + " " + person.LastName).FirstOrDefault() ?? "Not sold", product.GuaranteeProfile == null ? "None" : product.GuaranteeProfile.Corporation + " until " + product.GuaranteeProfile.ExpirationDate.ToString("d"), product.SecondHandProfile != null) { Price = product.Price, Cpu = product.LaptopProfile!.CpuNavigation.Name, Gpu = product.LaptopProfile.GpuNavigation == null ? null : product.LaptopProfile.GpuNavigation.Name, DisplaySize = product.LaptopProfile.DisplaySize, Notes = product.LaptopProfile.Notes });
        }
        else if (string.Equals(type, "cable", StringComparison.OrdinalIgnoreCase))
        {
            details = await products.SelectAsync(id, product => new ProductDetailsViewModel("Cable", product.Id, product.ModelNavigation.ManufacturerNavigation.Name, product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Where(t => t.Direction == TransactionDirection.Sell).OrderByDescending(t => t.Date).Select(t => t.CustomerNavigation.PersonNavigation).Select(person => person.FirstName + " " + person.LastName).FirstOrDefault() ?? "Not sold", product.GuaranteeProfile == null ? "None" : product.GuaranteeProfile.Corporation + " until " + product.GuaranteeProfile.ExpirationDate.ToString("d"), product.SecondHandProfile != null) { Price = product.Price, Connector1Name = product.CableProfile!.Connector1Navigation.Name, Connector2Name = product.CableProfile.Connector2Navigation.Name, CableLength = product.CableProfile.Length, Notes = product.CableProfile.Notes });
        }
        else if (string.Equals(type, "charger", StringComparison.OrdinalIgnoreCase))
        {
            details = await products.SelectAsync(id, product => new ProductDetailsViewModel("Charger", product.Id, product.ModelNavigation.ManufacturerNavigation.Name, product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Where(t => t.Direction == TransactionDirection.Sell).OrderByDescending(t => t.Date).Select(t => t.CustomerNavigation.PersonNavigation).Select(person => person.FirstName + " " + person.LastName).FirstOrDefault() ?? "Not sold", product.GuaranteeProfile == null ? "None" : product.GuaranteeProfile.Corporation + " until " + product.GuaranteeProfile.ExpirationDate.ToString("d"), product.SecondHandProfile != null) { Price = product.Price, Wattage = product.ChargerProfile!.Wattage, Pd = product.ChargerProfile.Pd, PortCount = product.ChargerProfile.PortCount, Notes = product.ChargerProfile.Notes });
        }
        else if (string.Equals(type, "powerbank", StringComparison.OrdinalIgnoreCase))
        {
            details = await products.SelectAsync(id, product => new ProductDetailsViewModel("Power Bank", product.Id, product.ModelNavigation.ManufacturerNavigation.Name, product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Where(t => t.Direction == TransactionDirection.Sell).OrderByDescending(t => t.Date).Select(t => t.CustomerNavigation.PersonNavigation).Select(person => person.FirstName + " " + person.LastName).FirstOrDefault() ?? "Not sold", product.GuaranteeProfile == null ? "None" : product.GuaranteeProfile.Corporation + " until " + product.GuaranteeProfile.ExpirationDate.ToString("d"), product.SecondHandProfile != null) { Price = product.Price, CapacityMah = product.PowerBankProfile!.CapacityMah, MaxWattage = product.PowerBankProfile.MaxWattage, PortCount = product.PowerBankProfile.PortCount, PortTypes = product.PowerBankProfile.Ports.OrderBy(port => port.PortNumber).Select(port => port.ConnectorNavigation.Name).ToList(), Pd = product.PowerBankProfile.Pd, Notes = product.PowerBankProfile.Notes });
        }
        else if (string.Equals(type, "portablestorage", StringComparison.OrdinalIgnoreCase))
        {
            details = await products.SelectAsync(id, product => new ProductDetailsViewModel("Portable Storage", product.Id, product.ModelNavigation.ManufacturerNavigation.Name, product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Where(t => t.Direction == TransactionDirection.Sell).OrderByDescending(t => t.Date).Select(t => t.CustomerNavigation.PersonNavigation).Select(person => person.FirstName + " " + person.LastName).FirstOrDefault() ?? "Not sold", product.GuaranteeProfile == null ? "None" : product.GuaranteeProfile.Corporation + " until " + product.GuaranteeProfile.ExpirationDate.ToString("d"), product.SecondHandProfile != null) { Price = product.Price, StorageKind = product.PortableStorageProfile!.Kind, StorageCapacityLabel = product.PortableStorageProfile.StorageCapacityNavigation.Gb + " GB", Speed = product.PortableStorageProfile.Speed, Notes = product.PortableStorageProfile.Notes });
        }
        else if (string.Equals(type, "headphone", StringComparison.OrdinalIgnoreCase))
        {
            details = await products.SelectAsync(
                product => product.Id == id && product.HeadphoneProfile != null,
                product => new ProductDetailsViewModel(
                    "Headphone",
                    product.Id,
                    product.ModelNavigation.ManufacturerNavigation.Name,
                    product.ModelNavigation.Name,
                    "Barcode: " + product.Barcode,
                    product.ColorNavigation == null ? null : product.ColorNavigation.Name,
                    product.Transactions.Where(t => t.Direction == TransactionDirection.Sell).OrderByDescending(t => t.Date).Select(t => t.CustomerNavigation.PersonNavigation).Select(person => person.FirstName + " " + person.LastName).FirstOrDefault() ?? "Not sold",
                    product.GuaranteeProfile == null ? "None" : product.GuaranteeProfile.Corporation + " until " + product.GuaranteeProfile.ExpirationDate.ToString("d"),
                    product.SecondHandProfile != null)
                {
                    HeadphoneKind = product.HeadphoneProfile!.Kind,
                    HeadphoneConnection = product.HeadphoneProfile.Connection,
                    NoiseCancelling = product.HeadphoneProfile.NoiseCancelling,
                    HeadphoneConnectorName = product.HeadphoneProfile.ConnectorNavigation == null ? null : product.HeadphoneProfile.ConnectorNavigation.Name,
                    HasMicrophone = product.HeadphoneProfile.HasMicrophone,
                    Price = product.Price,
                    Notes = product.HeadphoneProfile.Notes,
                });
        }
        else if (string.Equals(type, "case", StringComparison.OrdinalIgnoreCase))
        {
            details = await products.SelectAsync(id, product => new ProductDetailsViewModel("Case", product.Id, product.ModelNavigation.ManufacturerNavigation.Name, product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Where(t => t.Direction == TransactionDirection.Sell).OrderByDescending(t => t.Date).Select(t => t.CustomerNavigation.PersonNavigation).Select(person => person.FirstName + " " + person.LastName).FirstOrDefault() ?? "Not sold", product.GuaranteeProfile == null ? "None" : product.GuaranteeProfile.Corporation + " until " + product.GuaranteeProfile.ExpirationDate.ToString("d"), product.SecondHandProfile != null) { Price = product.Price, CompatibleModels = product.CaseProfile!.ModelFits.Select(fit => fit.ModelNavigation.Name).ToList(), Notes = product.CaseProfile.Notes });
        }
        else if (string.Equals(type, "cameralensprotector", StringComparison.OrdinalIgnoreCase))
        {
            details = await products.SelectAsync(
                product => product.Id == id && product.CameraLensProtectorProfile != null,
                product => new ProductDetailsViewModel(
                    "Camera Lens Protector",
                    product.Id,
                    product.ModelNavigation.ManufacturerNavigation.Name,
                    product.ModelNavigation.Name,
                    "Barcode: " + product.Barcode,
                    null,
                    product.Transactions.Where(t => t.Direction == TransactionDirection.Sell).OrderByDescending(t => t.Date).Select(t => t.CustomerNavigation.PersonNavigation).Select(person => person.FirstName + " " + person.LastName).FirstOrDefault() ?? "Not sold",
                    product.GuaranteeProfile == null ? "None" : product.GuaranteeProfile.Corporation + " until " + product.GuaranteeProfile.ExpirationDate.ToString("d"),
                    product.SecondHandProfile != null)
                {
                    CompatibleModels = product.CameraLensProtectorProfile!.ModelFits
                        .Where(fit => !fit.IsDeleted)
                        .Select(fit => fit.ModelNavigation.Name)
                        .ToList(),
                    Price = product.Price,
                    Notes = product.CameraLensProtectorProfile.Notes,
                });
        }
        else if (string.Equals(type, "phone", StringComparison.Ordinal))
        {
            details = await phones.SelectAsync(
                phone => phone.ProductId == id,
                phone => new ProductDetailsViewModel(
                    "Phone",
                    phone.ProductId,
                    phone.ProductNavigation.ModelNavigation.ManufacturerNavigation.Name,
                    phone.ProductNavigation.ModelNavigation.Name,
                    string.IsNullOrWhiteSpace(phone.IMEI2)
                        ? "IMEI: " + phone.IMEI1
                        : "IMEI: " + phone.IMEI1 + " / " + phone.IMEI2,
                    phone.ProductNavigation.ColorNavigation == null ? null : phone.ProductNavigation.ColorNavigation.Name,
                    phone.ProductNavigation.Transactions
                        .Where(t => t.Direction == TransactionDirection.Sell)
                        .OrderByDescending(t => t.Date)
                        .Select(t => t.CustomerNavigation.PersonNavigation)
                        .Select(person => person.FirstName + " " + person.LastName)
                        .FirstOrDefault() ?? "Not sold",
                    phone.ProductNavigation.GuaranteeProfile == null
                        ? "None"
                        : phone.ProductNavigation.GuaranteeProfile.Corporation + " until " + phone.ProductNavigation.GuaranteeProfile.ExpirationDate.ToString("d"),
                    phone.ProductNavigation.SecondHandProfile != null)
                {
                    // A phone stores the active SIM capability itself so each unit can differ even when
                    // the same part number is shared across multiple physical devices.
                    Price = phone.ProductNavigation.Price,
                    PartNumberLabel = phone.PartNumberNavigation == null ? "N/A" : phone.PartNumberNavigation.Code,
                    DualSimLabel = phone.SupportsDualSim == null
                        ? (phone.PartNumberNavigation == null ? "N/A" : (phone.PartNumberNavigation.SupportsDualSim ? "Yes" : "No"))
                        : (phone.SupportsDualSim.Value ? "Yes" : "No"),
                    EsimLabel = phone.SupportsEsim == null
                        ? (phone.PartNumberNavigation == null ? "N/A" : (phone.PartNumberNavigation.SupportsEsim ? "Yes" : "No"))
                        : (phone.SupportsEsim.Value ? "Yes" : "No"),
                });
        }
        else
        {
            return null;
        }

        if (details is null) return null;

        var rows = await GetProductTransactionsAsync(details.ProductId);
        var paidPrice = (await transactions.SelectAllAsync(
                transaction => transaction.ProductId == details.ProductId
                    && !transaction.IsDeleted
                    && transaction.Direction == TransactionDirection.Buy,
                transaction => new { transaction.Date, transaction.Id, transaction.FinishedPrice }))
            .OrderByDescending(transaction => transaction.Date)
            .ThenByDescending(transaction => transaction.Id)
            .Select(transaction => transaction.FinishedPrice)
            .FirstOrDefault();
        return details with { Transactions = rows, PaidPrice = paidPrice };
    }

    private static string NormalizeDetailsType(string? type)
        => string.Concat((type ?? string.Empty).Trim().Where(character => !char.IsWhiteSpace(character) && character != '-')).ToLowerInvariant();

    private async Task<IReadOnlyList<ProductTransactionViewModel>> GetProductTransactionsAsync(int productId)
        => (await transactions.SelectAllAsync(
                transaction => transaction.ProductId == productId,
                ProductTransactionProjection.Selector))
            .OrderByDescending(item => item.Date)
            .ToList();

    /// <inheritdoc />
    public async Task<IReadOnlyList<DropdownOptionViewModel>> GetManufacturersAsync()
        => (await manufacturers.FindAllAsync()).Select(m => new DropdownOptionViewModel(m.Id, m.Name)).ToList().AsReadOnly();

    /// <inheritdoc />
    public async Task<IReadOnlyList<DropdownOptionViewModel>> GetModelsAsync(int manufacturerId, string categoryName = PhoneCategoryName)
        => (await models.FindAllAsync(m => m.ManufacturerId == manufacturerId && m.CategoryNavigation.Name == categoryName))
            .Select(m => new DropdownOptionViewModel(m.Id, m.Name))
            .ToList()
            .AsReadOnly();

    /// <inheritdoc />
    public async Task<IReadOnlyList<DropdownOptionViewModel>> GetColorsAsync()
        => (await colors.FindAllAsync()).Select(c => new DropdownOptionViewModel(c.Id, c.Name)).ToList().AsReadOnly();

    /// <inheritdoc />
    public async Task<IReadOnlyList<DropdownOptionViewModel>> GetStorageCapacitiesAsync()
        => (await storageCapacities.FindAllAsync())
            .OrderBy(c => c.Gb)
            .Select(c => new DropdownOptionViewModel(c.Id, $"{c.Gb} GB"))
            .ToList()
            .AsReadOnly();

    /// <inheritdoc />
    public async Task<IReadOnlyList<DropdownOptionViewModel>> GetCpusAsync()
        => (await cpus.FindAllAsync())
            .OrderBy(cpu => cpu.Name)
            .Select(cpu => new DropdownOptionViewModel(cpu.Id, cpu.Name))
            .ToList()
            .AsReadOnly();

    /// <inheritdoc />
    public async Task<IReadOnlyList<DropdownOptionViewModel>> GetGpusAsync()
        => (await gpus.FindAllAsync())
            .OrderBy(gpu => gpu.Name)
            .Select(gpu => new DropdownOptionViewModel(gpu.Id, gpu.Name))
            .ToList()
            .AsReadOnly();

    /// <inheritdoc />
    public async Task<IReadOnlyList<DropdownOptionViewModel>> GetConnectorsAsync()
        => (await connectors.FindAllAsync())
            .OrderBy(connector => connector.Id)
            .Select(connector => new DropdownOptionViewModel(connector.Id, connector.Name))
            .ToList()
            .AsReadOnly();

    /// <inheritdoc />
    public async Task<IReadOnlyList<DropdownOptionViewModel>> GetPartNumbersAsync(int? modelId = null)
        => (modelId is null
                ? await partNumbers.FindAllAsync()
                : await partNumbers.FindAllAsync(pn => pn.ModelId == modelId))
            .Select(pn => new DropdownOptionViewModel(pn.Id, pn.Code))
            .ToList()
            .AsReadOnly();

    /// <inheritdoc />
    public async Task<IReadOnlyList<DropdownOptionViewModel>> GetInventoryPartNumbersAsync()
    {
        // Only part numbers actually attached to a live phone row are offered, so a catalog part
        // number with no inventory behind it never appears in the Products list filter.
        var usedIds = (await phones.SelectAllAsync(phone => phone.PartNumberId))
            .Where(id => id is > 0)
            .Select(id => id!.Value)
            .ToHashSet();

        if (usedIds.Count == 0)
            return [];

        return (await partNumbers.FindAllAsync(pn => usedIds.Contains(pn.Id)))
            .Select(pn => new DropdownOptionViewModel(pn.Id, pn.Code))
            .OrderBy(option => option.Name, StringComparer.OrdinalIgnoreCase)
            .ToList()
            .AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetGuaranteeCorporationsAsync()
        => (await guarantees.FindAllAsync())
            .Select(g => g.Corporation)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToList()
            .AsReadOnly();

    /// <inheritdoc />
    public async Task<DropdownCreateResult> CreateManufacturerAsync(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return new DropdownCreateResult(false, null, "Name is required.", 400);

        var trimmed = name.Trim();
        var existing = await manufacturers.FindAsync(m => m.Name == trimmed);
        if (existing is not null)
            return new DropdownCreateResult(true, new DropdownOptionViewModel(existing.Id, existing.Name), null, 200);

        var manufacturer = new Manufacturer { Name = trimmed };
        var added = await manufacturers.AddAsync(manufacturer) > 0;
        if (!added)
            return new DropdownCreateResult(false, null, "The manufacturer could not be saved.", 400);

        Logger.LogInformation("Added Manufacturer Id={Id}", manufacturer.Id);
        return new DropdownCreateResult(true, new DropdownOptionViewModel(manufacturer.Id, manufacturer.Name), null, 200);
    }

    /// <inheritdoc />
    // Release databases are built from migrations only, so catalog categories are not pre-seeded
    // there; create the category on first use instead of failing the save.
    private async Task<Category?> GetOrCreateCategoryAsync(string name)
    {
        var category = await categories.FindAsync(c => c.Name == name);
        if (category is not null)
            return category;

        category = new Category { Name = name };
        return await categories.AddAsync(category) > 0 ? category : null;
    }

    public async Task<DropdownCreateResult> CreateModelAsync(int manufacturerId, string name, string categoryName = "Phone")
    {
        if (string.IsNullOrWhiteSpace(name))
            return new DropdownCreateResult(false, null, "Name is required.", 400);

        var manufacturer = await manufacturers.FindAsync(manufacturerId);
        if (manufacturer is null)
            return new DropdownCreateResult(false, null, "Manufacturer not found.", 404);

        var category = await GetOrCreateCategoryAsync(categoryName);
        if (category is null)
            return new DropdownCreateResult(false, null, $"The '{categoryName}' category could not be saved.", 500);

        var trimmed = name.Trim();
        var existing = (await models.FindAllAsync())
            .FirstOrDefault(m =>
                m.ManufacturerId == manufacturerId
                && m.CategoryId == category.Id
                && string.Equals(m.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            return new DropdownCreateResult(true, new DropdownOptionViewModel(existing.Id, existing.Name), null, 200);

        var model = new Model { ManufacturerId = manufacturerId, CategoryId = category.Id, Name = trimmed };
        var added = await models.AddAsync(model) > 0;
        if (!added)
            return new DropdownCreateResult(false, null, "The model could not be saved.", 400);

        Logger.LogInformation("Added Model Id={Id}", model.Id);
        return new DropdownCreateResult(true, new DropdownOptionViewModel(model.Id, model.Name), null, 200);
    }

    /// <inheritdoc />
    public async Task<DropdownCreateResult> CreateColorAsync(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return new DropdownCreateResult(false, null, "Name is required.", 400);

        var trimmed = name.Trim();
        var existing = await colors.FindAsync(c => c.Name == trimmed);
        if (existing is not null)
            return new DropdownCreateResult(true, new DropdownOptionViewModel(existing.Id, existing.Name), null, 200);

        var color = new MobileShop.Models.Entities.Color { Name = trimmed };
        var added = await colors.AddAsync(color) > 0;
        if (!added)
            return new DropdownCreateResult(false, null, "The color could not be saved.", 400);

        Logger.LogInformation("Added Color Id={Id}", color.Id);
        return new DropdownCreateResult(true, new DropdownOptionViewModel(color.Id, color.Name), null, 200);
    }

    /// <inheritdoc />
    public async Task<DropdownCreateResult> CreateStorageCapacityAsync(int gb)
    {
        if (gb <= 0)
            return new DropdownCreateResult(false, null, "Storage capacity must be greater than zero.", 400);

        var existing = await storageCapacities.FindAsync(c => c.Gb == gb);
        if (existing is not null)
            return new DropdownCreateResult(true, new DropdownOptionViewModel(existing.Id, $"{existing.Gb} GB"), null, 200);

        var capacity = new StorageCapacity { Gb = gb };
        var added = await storageCapacities.AddAsync(capacity) > 0;
        if (!added)
            return new DropdownCreateResult(false, null, "The storage capacity could not be saved.", 400);

        Logger.LogInformation("Added StorageCapacity Id={Id} for {Gb} GB", capacity.Id, capacity.Gb);
        return new DropdownCreateResult(true, new DropdownOptionViewModel(capacity.Id, $"{capacity.Gb} GB"), null, 200);
    }

    /// <inheritdoc />
    public Task<DropdownCreateResult> CreateCpuAsync(string name)
        => CreateNamedLookupAsync(name, cpus, "CPU", () => new Cpu(), (cpu, value) => cpu.Name = value, cpu => cpu.Name);

    /// <inheritdoc />
    public Task<DropdownCreateResult> CreateGpuAsync(string name)
        => CreateNamedLookupAsync(name, gpus, "GPU", () => new Gpu(), (gpu, value) => gpu.Name = value, gpu => gpu.Name);

    private async Task<DropdownCreateResult> CreateNamedLookupAsync<TEntity>(
        string name,
        IBaseRepo<TEntity> repository,
        string label,
        Func<TEntity> create,
        Action<TEntity, string> setName,
        Func<TEntity, string> getName)
        where TEntity : BaseEntity
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            return new DropdownCreateResult(false, null, $"{label} name is required.", 400);
        if (trimmed.Length > 100)
            return new DropdownCreateResult(false, null, $"{label} name cannot exceed 100 characters.", 400);

        var existing = (await repository.FindAllAsync())
            .FirstOrDefault(entity => string.Equals(getName(entity), trimmed, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            return new DropdownCreateResult(true, new DropdownOptionViewModel(existing.Id, getName(existing)), null, 200);

        var entity = create();
        setName(entity, trimmed);

        if (await repository.AddAsync(entity) <= 0)
            return new DropdownCreateResult(false, null, $"The {label} could not be saved.", 400);

        Logger.LogInformation("Added {LookupType} Id={Id}", label, entity.Id);
        return new DropdownCreateResult(true,
            new DropdownOptionViewModel(entity.Id, trimmed), null, 200);
    }

    /// <inheritdoc />
    public async Task<DropdownCreateResult> CreatePartNumberAsync(int modelId, string code, bool supportsDualSim = false, bool supportsEsim = false)
    {
        if (string.IsNullOrWhiteSpace(code))
            return new DropdownCreateResult(false, null, "Code is required.", 400);

        var model = await models.FindAsync(modelId);
        if (model is null)
            return new DropdownCreateResult(false, null, "Model not found.", 404);

        var trimmed = code.Trim();
        if (!Regex.IsMatch(trimmed, @"^(?=.*[A-Za-z])(?=.*[\d/._-])[A-Za-z0-9/._-]{3,64}$"))
            return new DropdownCreateResult(false, null, "Use a realistic part number such as CH/ZAA, LL/A, MQ0K3LL/A, or SM-S921B.", 400);

        var existing = await partNumbers.FindAsync(pn => pn.ModelId == modelId && pn.Code == trimmed);
        if (existing is not null)
            return new DropdownCreateResult(true, new DropdownOptionViewModel(existing.Id, existing.Code), null, 200);

        var partNumber = new PartNumber
        {
            ModelId = modelId,
            Code = trimmed,
            SupportsDualSim = supportsDualSim,
            SupportsEsim = supportsEsim,
        };
        var added = await partNumbers.AddAsync(partNumber) > 0;
        if (!added)
            return new DropdownCreateResult(false, null, "The part number could not be saved.", 400);

        Logger.LogInformation("Added PartNumber Id={Id} for ModelId={ModelId}", partNumber.Id, modelId);
        return new DropdownCreateResult(true, new DropdownOptionViewModel(partNumber.Id, partNumber.Code), null, 200);
    }

    /// <inheritdoc />
    public async Task<ServiceResult> CreatePhoneAsync(CreatePhoneInputModel input)
    {
        if (!TryResolvePurchasePrices(input.Price, input.ProfitPercent, input.ProfitAmount, out var finishedPrice, out var priceFailure, nameof(CreatePhoneInputModel.Price)))
            return priceFailure!;

        var imei1 = input.IMEI1.Trim();
        if (await phones.AnyAsync(p => p.IMEI1 == imei1))
            return new ServiceResult(false, "A phone with this IMEI already exists.", nameof(CreatePhoneInputModel.IMEI1), null);

        var manufacturer = await manufacturers.FindAsync(input.ManufacturerId);
        if (manufacturer is null)
            return new ServiceResult(false, "Selected manufacturer not found.", nameof(CreatePhoneInputModel.ManufacturerId), null);

        var model = await models.FindAsync(m =>
            m.Id == input.ModelId &&
            m.ManufacturerId == manufacturer.Id &&
            m.CategoryNavigation.Name == PhoneCategoryName);
        if (model is null)
            return new ServiceResult(false, "Selected model not found for this manufacturer.", nameof(CreatePhoneInputModel.ModelId), null);

        MobileShop.Models.Entities.Color? color = null;
        if (input.ColorId.HasValue)
        {
            color = await colors.FindAsync(input.ColorId.Value);
            if (color is null)
                return new ServiceResult(false, "Selected color not found.", nameof(CreatePhoneInputModel.ColorId), null);
        }

        // The part number is optional, but when supplied it must belong to the selected model —
        // otherwise a phone could be created carrying another model's part number.
        PartNumber? partNumber = null;
        if (input.PartNumberId.HasValue)
        {
            partNumber = await partNumbers.FindAsync(input.PartNumberId.Value);
            if (partNumber is null)
                return new ServiceResult(false, "Selected part number not found.", nameof(CreatePhoneInputModel.PartNumberId), null);

            if (partNumber.ModelId != model.Id)
                return new ServiceResult(false, "The selected part number does not belong to the selected model.", nameof(CreatePhoneInputModel.PartNumberId), null);
        }

        var purchaseParties = await ResolvePurchasePartiesAsync(input.SellerId);
        if (purchaseParties.Failure is not null)
            return purchaseParties.Failure;

        var product = new Product
        {
            ModelId = model.Id,
            ColorId = color?.Id,
            Barcode = Guid.NewGuid().ToString("N")[..12],
            Price = finishedPrice,
            SecondHandProfile = input.IsSecondHand ? new SecondHand
            {
                TestPeriodDays = input.TestPeriodDays ?? 30,
                UsedDurationDays = 0,
                Notes = NormalizeNote(input.SecondHandNotes),
            } : null,
            GuaranteeProfile = input.HasGuarantee ? new Guarantee
            {
                StartDate = DateTime.Today,
                ExpirationDate = input.GuaranteeExpiry ?? DateTime.Today.AddYears(1),
                Corporation = string.IsNullOrWhiteSpace(input.GuaranteeCorporation) ? "Shop Warranty" : input.GuaranteeCorporation.Trim(),
                Notes = NormalizeNote(input.GuaranteeNotes),
            } : null,
        };

        var phone = new Phone
        {
            IMEI1 = imei1,
            IMEI2 = string.IsNullOrWhiteSpace(input.IMEI2) ? null : input.IMEI2.Trim(),
            SupportsDualSim = input.SupportsDualSim,
            SupportsEsim = input.SupportsEsim,
            OwnershipTransferred = false,
            PartNumberNavigation = partNumber,
            ProductNavigation = product,
        };

        await transactions.AddAsync(new Transaction
        {
            ProductNavigation = product,
            SellerId = purchaseParties.SellerId,
            CustomerId = purchaseParties.CustomerId,
            FinishedPrice = input.Price,
            Date = DateTime.Now,
            Direction = TransactionDirection.Buy,
        }, persist: false);

        var result = await phones.AddAsync(phone) > 0;
        if (!result)
        {
            Logger.LogWarning("Failed to add Phone");
            return new ServiceResult(false, "The phone could not be saved. Check the details and try again.", null, null);
        }

        Logger.LogInformation("Added Phone Id={Id}", phone.Id);
        return new ServiceResult(true, null, null, phone.Id);
    }

    /// <inheritdoc />
    public async Task<ServiceResult> CreateGlassesAsync(CreateGlassInputModel input)
    {
        if (input.Count < 1)
            return new ServiceResult(false, "Count must be at least 1.", nameof(CreateGlassInputModel.Count), null);

        if (!TryResolvePurchasePrices(input.Price, input.ProfitPercent, input.ProfitAmount, out var finishedPrice, out var priceFailure, nameof(CreateGlassInputModel.Price)))
            return priceFailure!;

        var glassManufacturer = await manufacturers.FindAsync(input.GlassManufacturerId);
        if (glassManufacturer is null)
            return new ServiceResult(false, "Selected glass manufacturer not found.", nameof(CreateGlassInputModel.GlassManufacturerId), null);

        var compatibleModels = await ResolveCompatibleGlassModelsAsync(input.CompatibleModelIds);
        if (compatibleModels.Failure is not null)
            return compatibleModels.Failure;

        var glassCategory = await GetOrCreateCategoryAsync("Glass");
        if (glassCategory is null)
            return new ServiceResult(false, "The 'Glass' category could not be saved.", nameof(CreateGlassInputModel.GlassManufacturerId), null);

        var purchaseParties = await ResolvePurchasePartiesAsync(input.SellerId);
        if (purchaseParties.Failure is not null)
            return purchaseParties.Failure;

        var glassModelName = GlassModelNaming.Build(compatibleModels.Models.Select(model => model.Name).ToList());
        var glassModel = await models.FindAsync(m =>
            m.ManufacturerId == glassManufacturer.Id &&
            m.CategoryId == glassCategory.Id &&
            m.Name == glassModelName);

        if (glassModel is null)
        {
            glassModel = new Model
            {
                ManufacturerId = glassManufacturer.Id,
                CategoryId = glassCategory.Id,
                Name = glassModelName,
            };
            await models.AddAsync(glassModel, persist: false);
        }

        var batch = new List<Product>(input.Count);

        for (var i = 0; i < input.Count; i++)
        {
            var product = new Product
            {
                ModelId = glassModel.Id,
                ModelNavigation = glassModel,
                Barcode = Guid.NewGuid().ToString("N")[..12],
                Price = finishedPrice,
            };

            var glass = new Glass
            {
                ProductNavigation = product,
            };

            foreach (var compatibleModel in compatibleModels.Models)
            {
                glass.ModelFits.Add(new GlassModelFit
                {
                    GlassNavigation = glass,
                    ModelId = compatibleModel.Id,
                    ModelNavigation = compatibleModel,
                });
            }

            product.GlassProfile = glass;
            batch.Add(product);
        }

        var purchaseTransactions = batch.Select(product => new Transaction
        {
            ProductNavigation = product,
            SellerId = purchaseParties.SellerId,
            CustomerId = purchaseParties.CustomerId,
            FinishedPrice = input.Price,
            Date = DateTime.Now,
            Direction = TransactionDirection.Buy,
        }).ToList();

        // Track the purchase legs without persisting separately; the product batch save commits the
        // Product + Glass + GlassModelFit + Buy graph together.
        await transactions.AddRangeAsync(purchaseTransactions, persist: false);

        var saved = await products.AddRangeAsync(batch) > 0;
        if (!saved)
        {
            Logger.LogWarning("Failed to add glass batch of {Count} products", input.Count);
            return new ServiceResult(false, "The glass products could not be saved. Check the details and try again.", null, null);
        }

        Logger.LogInformation("Added glass batch of {Count} products for GlassModelId={GlassModelId} and {CompatibleModelCount} compatible phones", input.Count, glassModel.Id, compatibleModels.Models.Count);
        return new ServiceResult(true, null, null, batch[0].Id);
    }

    /// <summary>
    /// Resolves the phones a glass fits. Every id must be a live Phone, Tablet or SmartWatch model; the
    /// models may belong to any manufacturer. Duplicate ids collapse into one fit.
    /// </summary>
    private async Task<(List<Model> Models, ServiceResult? Failure)> ResolveCompatibleGlassModelsAsync(IReadOnlyCollection<int> requestedIds)
    {
        var ids = requestedIds.Distinct().ToList();
        if (ids.Count == 0)
            return (new List<Model>(), new ServiceResult(false, "Add at least one compatible phone.", nameof(CreateGlassInputModel.CompatibleModelIds), null));

        var resolved = new List<Model>(ids.Count);
        foreach (var id in ids)
        {
            var model = await models.FindAsync(m => m.Id == id);
            if (model is null)
                return (new List<Model>(), new ServiceResult(false, "One or more selected compatible phones were not found.", nameof(CreateGlassInputModel.CompatibleModelIds), null));

            var category = await categories.FindAsync(model.CategoryId);
            if (category is null || category.Name is not ("Phone" or "Tablet" or "SmartWatch"))
                return (new List<Model>(), new ServiceResult(false, "Selected model cannot be used for a glass product.", nameof(CreateGlassInputModel.CompatibleModelIds), null));

            resolved.Add(model);
        }

        return (resolved, null);
    }

    /// <inheritdoc />
    public async Task<ServiceResult> CreateAppleIdAsync(CreateAppleIdInputModel input)
    {
        if (!TryResolvePurchasePrices(input.Price, input.ProfitPercent, input.ProfitAmount, out var finishedPrice, out var priceFailure, nameof(CreateAppleIdInputModel.Price)))
            return priceFailure!;

        var email = input.Email.Trim();
        if (await appleIds.AnyAsync(x => x.Email.ToLower() == email.ToLower()))
            return new ServiceResult(false, "This Apple ID email already exists.", nameof(CreateAppleIdInputModel.Email), null);

        var password = input.Password.Trim();
        if (string.IsNullOrWhiteSpace(password))
            return new ServiceResult(false, "Password is required.", nameof(CreateAppleIdInputModel.Password), null);

        var purchaseParties = await ResolvePurchasePartiesAsync(input.SellerId);
        if (purchaseParties.Failure is not null)
            return purchaseParties.Failure;

        var manufacturer = await manufacturers.FindAsync(m => m.Name == "Apple")
            ?? new Manufacturer { Name = "Apple" };

        if (manufacturer.Id == 0)
            await manufacturers.AddAsync(manufacturer);

        var category = await GetOrCreateCategoryAsync("AppleId");
        if (category is null)
            return new ServiceResult(false, "The 'AppleId' category could not be saved.", null, null);

        var model = await models.FindAsync(m =>
                m.ManufacturerId == manufacturer.Id &&
                m.CategoryId == category.Id &&
                m.Name == "iPhone")
            ?? await AddModelAsync(manufacturer.Id, category.Id, "iPhone");

        var product = new Product
        {
            ModelId = model.Id,
            Barcode = Guid.NewGuid().ToString("N")[..12],
            Price = finishedPrice,
        };

        var appleId = new AppleId
        {
            Email = email,
            Password = password,
            Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim(),
            SecurityAnswer1 = NormalizeNote(input.SecurityAnswer1),
            SecurityAnswer2 = NormalizeNote(input.SecurityAnswer2),
            SecurityAnswer3 = NormalizeNote(input.SecurityAnswer3),
            ProductNavigation = product,
        };

        await transactions.AddAsync(new Transaction
        {
            ProductNavigation = product,
            SellerId = purchaseParties.SellerId,
            CustomerId = purchaseParties.CustomerId,
            FinishedPrice = input.Price,
            Date = DateTime.Now,
            Direction = TransactionDirection.Buy,
        }, persist: false);

        var result = await appleIds.AddAsync(appleId) > 0;
        if (!result)
        {
            Logger.LogWarning("Failed to add AppleId");
            return new ServiceResult(false, "The Apple ID could not be saved.", null, null);
        }

        Logger.LogInformation("Added AppleId Id={Id}", appleId.Id);
        return new ServiceResult(true, null, null, appleId.Id);
    }


    public async Task<ServiceResult> CreateTabletAsync(CreateTabletInputModel input) => await CreateDeviceAsync(input.SellerId, input.ManufacturerId, input.ModelId, "Tablet", input.Price, input.ProfitPercent, input.ProfitAmount, input.IsSecondHand, input.TestPeriodDays, input.SecondHandNotes, input.HasGuarantee, input.GuaranteeCorporation, input.GuaranteeExpiry, input.GuaranteeNotes, new Tablet { Notes = NormalizeNote(input.Notes) });
    public async Task<ServiceResult> CreateSmartWatchAsync(CreateSmartWatchInputModel input) => await CreateDeviceAsync(input.SellerId, input.ManufacturerId, input.ModelId, "SmartWatch", input.Price, input.ProfitPercent, input.ProfitAmount, input.IsSecondHand, input.TestPeriodDays, input.SecondHandNotes, input.HasGuarantee, input.GuaranteeCorporation, input.GuaranteeExpiry, input.GuaranteeNotes, new SmartWatch { Notes = NormalizeNote(input.Notes) });
    public async Task<ServiceResult> CreateLaptopAsync(CreateLaptopInputModel input)
    {
        if (input.DisplaySize <= 0)
            return new ServiceResult(false, "Display size must be greater than 0.", null, null);

        return await CreateDeviceAsync(input.SellerId, input.ManufacturerId, input.ModelId, "Laptop", input.Price, input.ProfitPercent, input.ProfitAmount, input.IsSecondHand, input.TestPeriodDays, input.SecondHandNotes, input.HasGuarantee, input.GuaranteeCorporation, input.GuaranteeExpiry, input.GuaranteeNotes, new Laptop { CpuId = input.CpuId, GpuId = input.GpuId, DisplaySize = input.DisplaySize, Notes = NormalizeNote(input.Notes) });
    }

    private static bool IsLiveConnector(IReadOnlyList<DropdownOptionViewModel> live, int id) => live.Any(option => option.Id == id);

    public async Task<ServiceResult> CreateCablesAsync(CreateCableInputModel input)
    {
        var live = await GetConnectorsAsync();
        if (!IsLiveConnector(live, input.Connector1Id))
            return new ServiceResult(false, "Select a valid connector for Connector 1.", nameof(CreateCableInputModel.Connector1Id), null);
        if (!IsLiveConnector(live, input.Connector2Id))
            return new ServiceResult(false, "Select a valid connector for Connector 2.", nameof(CreateCableInputModel.Connector2Id), null);

        return await CreateAccessoryBatchAsync(input.SellerId, input.Count, input.Price, input.ProfitPercent, input.ProfitAmount, input.ManufacturerId, input.ModelId, "Cable",
            product => product.CableProfile = new Cable { Connector1Id = input.Connector1Id, Connector2Id = input.Connector2Id, Length = input.Length });
    }

    public Task<ServiceResult> CreateChargersAsync(CreateChargerInputModel input) =>
        CreateAccessoryBatchAsync(input.SellerId, input.Count, input.Price, input.ProfitPercent, input.ProfitAmount, input.ManufacturerId, input.ModelId, "Charger",
            product => product.ChargerProfile = new Charger { Wattage = input.Wattage, Pd = input.Pd, PortCount = input.PortCount });

    public async Task<ServiceResult> CreatePowerBanksAsync(CreatePowerBankInputModel input)
    {
        if (input.PortCount < 1)
            return new ServiceResult(false, "Port count must be at least 1.", nameof(CreatePowerBankInputModel.PortCount), null);
        if (input.PortTypes is null || input.PortTypes.Count != input.PortCount)
            return new ServiceResult(false, "Select a connector type for every port.", nameof(CreatePowerBankInputModel.PortTypes), null);

        var live = await GetConnectorsAsync();
        List<int> mappedPorts = [];
        foreach (var id in input.PortTypes)
        {
            if (!IsLiveConnector(live, id))
                return new ServiceResult(false, "Select a valid connector type for every port.", nameof(CreatePowerBankInputModel.PortTypes), null);
            mappedPorts.Add(id);
        }

        return await CreateAccessoryBatchAsync(input.SellerId, input.Count, input.Price, input.ProfitPercent, input.ProfitAmount, input.ManufacturerId, input.ModelId, "PowerBank",
            product => product.PowerBankProfile = new PowerBank
            {
                CapacityMah = input.CapacityMah,
                MaxWattage = input.MaxWattage,
                PortCount = input.PortCount,
                Pd = input.Pd,
                Ports = mappedPorts.Select((connectorId, index) => new PowerBankPort
                {
                    PortNumber = index + 1,
                    ConnectorId = connectorId
                }).ToList()
            });
    }

    public async Task<ServiceResult> CreatePortableStoragesAsync(CreatePortableStorageInputModel input)
    {
        if (!Enum.IsDefined(input.StorageKind))
            return new ServiceResult(false, "Select a valid storage kind.", nameof(CreatePortableStorageInputModel.StorageKind), null);
        if (await storageCapacities.FindAsync(capacity => capacity.Id == input.StorageCapacityId) is null)
            return new ServiceResult(false, "Select a valid storage capacity.", nameof(CreatePortableStorageInputModel.StorageCapacityId), null);

        return await CreateAccessoryBatchAsync(input.SellerId, input.Count, input.Price, input.ProfitPercent, input.ProfitAmount, input.ManufacturerId, input.ModelId, "PortableStorage",
            product => product.PortableStorageProfile = new PortableStorage { Kind = input.StorageKind, StorageCapacityId = input.StorageCapacityId, Speed = input.Speed });
    }

    public async Task<ServiceResult> CreateHeadphonesAsync(CreateHeadphoneInputModel input)
    {
        if (!Enum.IsDefined(input.Kind))
            return new ServiceResult(false, "Select a valid headphone kind.", nameof(CreateHeadphoneInputModel.Kind), null);
        if (!Enum.IsDefined(input.Connection))
            return new ServiceResult(false, "Select a valid headphone connection.", nameof(CreateHeadphoneInputModel.Connection), null);
        if (input.ConnectorId.HasValue)
        {
            var live = await GetConnectorsAsync();
            if (!IsLiveConnector(live, input.ConnectorId.Value))
                return new ServiceResult(false, "Select a valid connector.", nameof(CreateHeadphoneInputModel.ConnectorId), null);
        }
        if (input.ColorId is > 0 && await colors.FindAsync(input.ColorId.Value) is null)
            return new ServiceResult(false, "Selected color not found.", nameof(CreateHeadphoneInputModel.ColorId), null);
        if (input.HasGuarantee && input.GuaranteeExpiry.HasValue &&
            (input.GuaranteeExpiry.Value.Year < 2000 || input.GuaranteeExpiry.Value.Year > 2100))
            return new ServiceResult(false, "Guarantee expiry must be between 2000 and 2100.", nameof(CreateHeadphoneInputModel.GuaranteeExpiry), null);

        return await CreateAccessoryBatchAsync(
            input.SellerId,
            input.Count,
            input.Price,
            input.ProfitPercent,
            input.ProfitAmount,
            input.ManufacturerId,
            input.ModelId,
            "Headphone",
            product =>
            {
                product.HeadphoneProfile = new Headphone
                {
                    Kind = input.Kind,
                    Connection = input.Connection,
                    NoiseCancelling = input.NoiseCancelling,
                    ConnectorId = input.ConnectorId,
                    HasMicrophone = input.HasMicrophone,
                };
                product.ColorId = input.ColorId is > 0 ? input.ColorId : null;
                if (input.HasGuarantee)
                {
                    product.GuaranteeProfile = new Guarantee
                    {
                        StartDate = DateTime.Today,
                        ExpirationDate = input.GuaranteeExpiry ?? DateTime.Today.AddYears(1),
                        Corporation = string.IsNullOrWhiteSpace(input.GuaranteeCorporation)
                            ? "Shop Warranty"
                            : input.GuaranteeCorporation.Trim(),
                        Notes = NormalizeNote(input.GuaranteeNotes),
                    };
                }
            });
    }

    public async Task<ServiceResult> CreateCasesAsync(CreateCaseInputModel input)
    {
        if (input.Count < 1)
            return new ServiceResult(false, "Count must be at least 1.", nameof(CreateCaseInputModel.Count), null);
        if (!TryResolvePurchasePrices(input.Price, input.ProfitPercent, input.ProfitAmount, out var finishedPrice, out var priceFailure, nameof(CreateCaseInputModel.Price)))
            return priceFailure!;
        if (await manufacturers.FindAsync(input.ManufacturerId) is null)
            return new ServiceResult(false, "Selected manufacturer not found.", nameof(CreateCaseInputModel.ManufacturerId), null);
        var (compatibleModels, failure) = await ResolveCompatibleCaseModelsAsync(input.CompatibleModelIds);
        if (failure is not null)
            return failure;

        var purchaseParties = await ResolvePurchasePartiesAsync(input.SellerId);
        if (purchaseParties.Failure is not null)
            return purchaseParties.Failure;

        var caseCategory = await GetOrCreateCategoryAsync("Case");
        if (caseCategory is null)
            return new ServiceResult(false, "The 'Case' category could not be saved.", null, null);
        var caseModelName = GlassModelNaming.Build(compatibleModels.Select(model => model.Name).ToList(), " Case");
        var caseModel = await models.FindAsync(m => m.ManufacturerId == input.ManufacturerId && m.CategoryId == caseCategory.Id && m.Name == caseModelName);
        if (caseModel is null)
        {
            caseModel = new Model { ManufacturerId = input.ManufacturerId, CategoryId = caseCategory.Id, Name = caseModelName };
            await models.AddAsync(caseModel, persist: false);
        }

        var batch = new List<Product>(input.Count);
        var purchaseTransactions = new List<Transaction>(input.Count);
        for (var i = 0; i < input.Count; i++)
        {
            var product = new Product { ModelId = caseModel.Id, ModelNavigation = caseModel, Barcode = Guid.NewGuid().ToString("N")[..12], Price = finishedPrice };
            var profile = new Case { ProductNavigation = product, Notes = NormalizeNote(input.Notes) };
            foreach (var compatibleModel in compatibleModels)
                profile.ModelFits.Add(new CaseModelFit { CaseNavigation = profile, ModelId = compatibleModel.Id, ModelNavigation = compatibleModel });
            product.CaseProfile = profile;
            batch.Add(product);
            purchaseTransactions.Add(new Transaction { ProductNavigation = product, SellerId = purchaseParties.SellerId, CustomerId = purchaseParties.CustomerId, FinishedPrice = input.Price, Date = DateTime.Now, Direction = TransactionDirection.Buy });
        }
        await transactions.AddRangeAsync(purchaseTransactions, persist: false);
        if (await products.AddRangeAsync(batch) <= 0)
            return new ServiceResult(false, "The case products could not be saved. Check the details and try again.", null, null);
        return new ServiceResult(true, null, null, batch[0].Id);
    }

    public async Task<ServiceResult> CreateCameraLensProtectorsAsync(CreateCameraLensProtectorInputModel input)
    {
        if (input.Count < 1)
            return new ServiceResult(false, "Count must be at least 1.", nameof(CreateCameraLensProtectorInputModel.Count), null);
        if (!TryResolvePurchasePrices(input.Price, input.ProfitPercent, input.ProfitAmount, out var finishedPrice, out var priceFailure, nameof(CreateCameraLensProtectorInputModel.Price)))
            return priceFailure!;
        if (await manufacturers.FindAsync(input.ManufacturerId) is null)
            return new ServiceResult(false, "Selected manufacturer not found.", nameof(CreateCameraLensProtectorInputModel.ManufacturerId), null);
        var (compatibleModels, failure) = await ResolveCompatibleCaseModelsAsync(input.CompatibleModelIds);
        if (failure is not null)
            return failure;

        var purchaseParties = await ResolvePurchasePartiesAsync(input.SellerId);
        if (purchaseParties.Failure is not null)
            return purchaseParties.Failure;

        var protectorCategory = await GetOrCreateCategoryAsync("CameraLensProtector");
        if (protectorCategory is null)
            return new ServiceResult(false, "The 'CameraLensProtector' category could not be saved.", null, null);
        var protectorModelName = GlassModelNaming.Build(compatibleModels.Select(model => model.Name).ToList(), " Camera Lens Protector");
        var protectorModel = await models.FindAsync(m => m.ManufacturerId == input.ManufacturerId && m.CategoryId == protectorCategory.Id && m.Name == protectorModelName);
        if (protectorModel is null)
        {
            protectorModel = new Model { ManufacturerId = input.ManufacturerId, CategoryId = protectorCategory.Id, Name = protectorModelName };
            await models.AddAsync(protectorModel, persist: false);
        }

        var batch = new List<Product>(input.Count);
        var purchaseTransactions = new List<Transaction>(input.Count);
        for (var i = 0; i < input.Count; i++)
        {
            var product = new Product { ModelId = protectorModel.Id, ModelNavigation = protectorModel, Barcode = Guid.NewGuid().ToString("N")[..12], Price = finishedPrice };
            var profile = new CameraLensProtector { ProductNavigation = product, Notes = NormalizeNote(input.Notes) };
            foreach (var compatibleModel in compatibleModels)
                profile.ModelFits.Add(new CameraLensProtectorModelFit { CameraLensProtectorNavigation = profile, ModelId = compatibleModel.Id, ModelNavigation = compatibleModel });
            product.CameraLensProtectorProfile = profile;
            batch.Add(product);
            purchaseTransactions.Add(new Transaction { ProductNavigation = product, SellerId = purchaseParties.SellerId, CustomerId = purchaseParties.CustomerId, FinishedPrice = input.Price, Date = DateTime.Now, Direction = TransactionDirection.Buy });
        }
        await transactions.AddRangeAsync(purchaseTransactions, persist: false);
        if (await products.AddRangeAsync(batch) <= 0)
            return new ServiceResult(false, "The camera lens protector products could not be saved. Check the details and try again.", null, null);
        return new ServiceResult(true, null, null, batch[0].Id);
    }

    private async Task<(List<Model> Models, ServiceResult? Failure)> ResolveCompatibleCaseModelsAsync(IReadOnlyCollection<int> requestedIds)
    {
        var ids = requestedIds.Distinct().ToList();
        if (ids.Count == 0)
            return ([], new(false, "Add at least one compatible phone.", nameof(CreateCaseInputModel.CompatibleModelIds), null));

        var resolved = new List<Model>(ids.Count);
        foreach (var id in ids)
        {
            var model = await models.FindAsync(m => m.Id == id && m.CategoryNavigation.Name == "Phone");
            if (model is null)
                return ([], new(false, "One or more selected compatible phones were not found.", nameof(CreateCaseInputModel.CompatibleModelIds), null));
            resolved.Add(model);
        }
        return (resolved, null);
    }

    public async Task<ServiceResult> UpdateProductAsync(EditProductInputModel input)
    {
        var product = await products.FindTrackedWithIncludesAsync(input.ProductId, EditIncludes);
        if (product is null)
            return new ServiceResult(false, "Product not found.", nameof(input.ProductId), null);

        var actualType = GetProductType(product);
        if (actualType is null || !string.Equals(NormalizeProductType(input.Type), NormalizeProductType(actualType), StringComparison.Ordinal))
            return new ServiceResult(false, "The submitted product type does not match the stored product.", nameof(input.Type), null);

        var validationResults = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        if (!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
                input, new System.ComponentModel.DataAnnotations.ValidationContext(input), validationResults, validateAllProperties: true))
        {
            var failure = validationResults[0];
            return new ServiceResult(false, failure.ErrorMessage ?? "The submitted product data is invalid.",
                failure.MemberNames.FirstOrDefault(), null);
        }

        var identifier = input.Identifier.Trim();
        if (identifier.Length > 64)
            return new ServiceResult(false, "Identifier cannot exceed 64 characters.", nameof(input.Identifier), null);
        if (input.ModelId.HasValue && input.ModelId.Value != product.ModelId)
            return new ServiceResult(false, "The product model cannot be changed from this form.", nameof(input.ModelId), null);

        var deviceFieldsEditable = IsDeviceType(actualType);
        var colorAndGuaranteeEditable = SupportsColorAndGuarantee(actualType);
        if (colorAndGuaranteeEditable && input.ColorId is > 0 && await colors.FindAsync(input.ColorId.Value) is null)
            return new ServiceResult(false, "Selected color not found.", nameof(input.ColorId), null);

        if (input.GuaranteeExpiry.HasValue &&
            (input.GuaranteeExpiry.Value.Year < 2000 || input.GuaranteeExpiry.Value.Year > 2100))
            return new ServiceResult(false, "Guarantee expiry must be between 2000 and 2100.", nameof(input.GuaranteeExpiry), null);

        var latestBuy = product.Transactions
            .Where(transaction => !transaction.IsDeleted && transaction.Direction == TransactionDirection.Buy)
            .OrderByDescending(transaction => transaction.Date)
            .ThenByDescending(transaction => transaction.Id)
            .FirstOrDefault();

        if (latestBuy is null && input.PaidPrice.HasValue)
            return new ServiceResult(false, "This product has no purchase transaction to attach a paid price to.", nameof(input.PaidPrice), null);

        PartNumber? selectedPartNumber = null;
        if (actualType == "Phone" && input.PartNumberId.HasValue)
        {
            selectedPartNumber = await partNumbers.FindAsync(input.PartNumberId.Value);
            if (selectedPartNumber is null || selectedPartNumber.ModelId != product.ModelId)
                return new ServiceResult(false, "Selected part number does not belong to this product model.", nameof(input.PartNumberId), null);
        }

        Cpu? selectedCpu = null;
        Gpu? selectedGpu = null;
        if (actualType == "Laptop" && !string.IsNullOrWhiteSpace(input.Cpu))
        {
            selectedCpu = await cpus.FindAsync(cpu => cpu.Name == input.Cpu.Trim());
            if (selectedCpu is null)
                return new ServiceResult(false, "Selected CPU was not found.", nameof(input.Cpu), null);
        }
        if (actualType == "Laptop" && !string.IsNullOrWhiteSpace(input.Gpu))
        {
            selectedGpu = await gpus.FindAsync(gpu => gpu.Name == input.Gpu.Trim());
            if (selectedGpu is null)
                return new ServiceResult(false, "Selected GPU was not found.", nameof(input.Gpu), null);
        }
        if (actualType == "Laptop" && input.DisplaySize is <= 0)
            return new ServiceResult(false, "Display size must be greater than 0.", nameof(input.DisplaySize), null);

        if (actualType == "Cable")
        {
            var live = await GetConnectorsAsync();
            if (!input.Connector1Id.HasValue || !IsLiveConnector(live, input.Connector1Id.Value))
                return new ServiceResult(false, "Select a valid connector for Connector 1.", nameof(input.Connector1Id), null);
            if (!input.Connector2Id.HasValue || !IsLiveConnector(live, input.Connector2Id.Value))
                return new ServiceResult(false, "Select a valid connector for Connector 2.", nameof(input.Connector2Id), null);
            if (input.CableLength is < 0)
                return new ServiceResult(false, "Cable length cannot be negative.", nameof(input.CableLength), null);
        }

        if (actualType == "Charger" &&
            (input.Wattage is < 0 || input.PortCount is <= 0))
            return new ServiceResult(false, "Charger wattage must be non-negative and port count must be at least 1.", null, null);

        List<int> parsedPortTypes = [];
        if (actualType == "Power Bank")
        {
            if (input.CapacityMah is < 0 || input.MaxWattage is < 0 || input.PortCount is null or <= 0)
                return new ServiceResult(false, "Power Bank values must be non-negative and port count must be at least 1.", null, null);
            if (input.PortTypes is null || input.PortTypes.Count == 0 || input.PortTypes.Count != input.PortCount)
                return new ServiceResult(false, "Add at least one connector and make sure the port count matches the connector rows.", nameof(input.PortTypes), null);
            var live = await GetConnectorsAsync();
            foreach (var portType in input.PortTypes)
            {
                if (!IsLiveConnector(live, portType))
                    return new ServiceResult(false, "Select a valid connector for every port.", nameof(input.PortTypes), null);
                parsedPortTypes.Add(portType);
            }
        }

        if (actualType == "Portable Storage")
        {
            if (input.StorageKind.HasValue && !Enum.IsDefined(input.StorageKind.Value))
                return new ServiceResult(false, "Select a valid storage kind.", nameof(input.StorageKind), null);
            if (input.StorageCapacityId.HasValue &&
                await storageCapacities.FindAsync(input.StorageCapacityId.Value) is null)
                return new ServiceResult(false, "Select a valid storage capacity.", nameof(input.StorageCapacityId), null);
            if (input.Speed is < 0)
                return new ServiceResult(false, "Storage speed cannot be negative.", nameof(input.Speed), null);
        }
        if (actualType == "Headphone")
        {
            if (input.HeadphoneKind.HasValue && !Enum.IsDefined(input.HeadphoneKind.Value))
                return new ServiceResult(false, "Select a valid headphone kind.", nameof(input.HeadphoneKind), null);
            if (input.HeadphoneConnection.HasValue && !Enum.IsDefined(input.HeadphoneConnection.Value))
                return new ServiceResult(false, "Select a valid headphone connection.", nameof(input.HeadphoneConnection), null);
            if (input.HeadphoneConnectorId.HasValue)
            {
                var live = await GetConnectorsAsync();
                if (!IsLiveConnector(live, input.HeadphoneConnectorId.Value))
                    return new ServiceResult(false, "Select a valid connector.", nameof(input.HeadphoneConnectorId), null);
            }
        }

        List<Model>? selectedCompatibleModels = null;
        if (actualType is "Case" or "Glass" or "Camera Lens Protector")
        {
            selectedCompatibleModels = [];
            if (actualType is "Glass" or "Camera Lens Protector" && (input.CompatibleModels is null || input.CompatibleModels.Count == 0))
                return new ServiceResult(false, "Add at least one compatible phone.", nameof(input.CompatibleModels), null);

            var selectedIds = new HashSet<int>();
            foreach (var modelId in input.CompatibleModels ?? [])
            {
                if (modelId <= 0 || !selectedIds.Add(modelId))
                    return new ServiceResult(false, "Compatible model IDs must be positive and distinct.", nameof(input.CompatibleModels), null);
                var model = await models.FindAsync(item => item.Id == modelId && item.CategoryNavigation.Name == PhoneCategoryName);
                if (model is null)
                    return new ServiceResult(false, "Every compatible model must be an existing phone model.", nameof(input.CompatibleModels), null);
                selectedCompatibleModels.Add(model);
            }
        }

        var before = CaptureEditableState(product, actualType);
        product.Price = input.FinishedPrice;
        if (latestBuy is not null)
            latestBuy.FinishedPrice = input.PaidPrice;
        product.Barcode = identifier;
        if (colorAndGuaranteeEditable && input.ColorId is > 0)
            product.ColorId = input.ColorId.Value;

        if (deviceFieldsEditable)
        {
            if (input.IsSecondHand)
            {
                product.SecondHandProfile ??= new SecondHand
                {
                    ProductId = product.Id,
                    TestPeriodDays = 30,
                    UsedDurationDays = 0
                };
                // Test period, used duration, and second-hand notes are not editable in this form.
                // Preserve their stored values when the profile already exists.
            }
            else
            {
                product.SecondHandProfile = null;
            }
        }

        if (colorAndGuaranteeEditable)
        {
            // These fields are rendered for device types and headphones. If no guarantee fields were submitted,
            // preserve an existing profile; the form has no explicit "remove guarantee" control.
            if (!string.IsNullOrWhiteSpace(input.GuaranteeCorporation) || input.GuaranteeExpiry.HasValue)
            {
                product.GuaranteeProfile ??= new Guarantee { ProductId = product.Id, StartDate = DateTime.Today };
                product.GuaranteeProfile.Corporation = string.IsNullOrWhiteSpace(input.GuaranteeCorporation)
                    ? "Shop Warranty"
                    : input.GuaranteeCorporation.Trim();
                product.GuaranteeProfile.ExpirationDate = input.GuaranteeExpiry ?? DateTime.Today.AddYears(1);
                product.GuaranteeProfile.Notes = NormalizeNote(input.GuaranteeNotes);
            }
        }

        switch (actualType)
        {
            case "Phone":
                product.PhoneProfile!.IMEI1 = string.IsNullOrWhiteSpace(input.IMEI1) ? product.PhoneProfile.IMEI1 : input.IMEI1.Trim();
                product.PhoneProfile.IMEI2 = string.IsNullOrWhiteSpace(input.IMEI2) ? product.PhoneProfile.IMEI2 : input.IMEI2?.Trim();
                product.PhoneProfile.PartNumberId = input.PartNumberId ?? product.PhoneProfile.PartNumberId;
                product.PhoneProfile.Notes = NormalizeNote(input.Notes);
                break;

            case "Tablet":
                product.TabletProfile!.Notes = NormalizeNote(input.Notes);
                break;

            case "Smart Watch":
                product.SmartWatchProfile!.Notes = NormalizeNote(input.Notes);
                break;

            case "Laptop":
                if (selectedCpu is not null) product.LaptopProfile!.CpuId = selectedCpu.Id;
                if (selectedGpu is not null) product.LaptopProfile!.GpuId = selectedGpu.Id;
                product.LaptopProfile!.DisplaySize = input.DisplaySize ?? product.LaptopProfile.DisplaySize;
                product.LaptopProfile.Notes = NormalizeNote(input.Notes);
                break;

            case "Apple ID":
                if (!string.IsNullOrWhiteSpace(input.AppleIdPassword))
                    product.AppleIdProfile!.Password = input.AppleIdPassword.Trim();
                product.AppleIdProfile!.SecurityAnswer1 = NormalizeNote(input.SecurityAnswer1);
                product.AppleIdProfile.SecurityAnswer2 = NormalizeNote(input.SecurityAnswer2);
                product.AppleIdProfile.SecurityAnswer3 = NormalizeNote(input.SecurityAnswer3);
                product.AppleIdProfile.Notes = NormalizeNote(input.Notes);
                break;

            case "Cable":
                product.CableProfile!.Connector1Id = input.Connector1Id!.Value;
                product.CableProfile.Connector2Id = input.Connector2Id!.Value;
                product.CableProfile.Length = input.CableLength ?? product.CableProfile.Length;
                product.CableProfile.Notes = NormalizeNote(input.Notes);
                break;

            case "Charger":
                product.ChargerProfile!.Wattage = input.Wattage ?? product.ChargerProfile.Wattage;
                product.ChargerProfile.Pd = input.Pd ?? product.ChargerProfile.Pd;
                product.ChargerProfile.PortCount = input.PortCount ?? product.ChargerProfile.PortCount;
                product.ChargerProfile.Notes = NormalizeNote(input.Notes);
                break;

            case "Power Bank":
                product.PowerBankProfile!.CapacityMah = input.CapacityMah ?? product.PowerBankProfile.CapacityMah;
                product.PowerBankProfile.MaxWattage = input.MaxWattage ?? product.PowerBankProfile.MaxWattage;
                product.PowerBankProfile.PortCount = parsedPortTypes.Count;
                product.PowerBankProfile.Pd = input.Pd ?? product.PowerBankProfile.Pd;
                product.PowerBankProfile.Ports.Clear();
                for (var index = 0; index < parsedPortTypes.Count; index++)
                    product.PowerBankProfile.Ports.Add(new PowerBankPort
                    {
                        PowerBankNavigation = product.PowerBankProfile,
                        PortNumber = index + 1,
                        ConnectorId = parsedPortTypes[index]
                    });
                product.PowerBankProfile.Notes = NormalizeNote(input.Notes);
                break;

            case "Portable Storage":
                product.PortableStorageProfile!.Kind = input.StorageKind ?? product.PortableStorageProfile.Kind;
                product.PortableStorageProfile.StorageCapacityId = input.StorageCapacityId ?? product.PortableStorageProfile.StorageCapacityId;
                product.PortableStorageProfile.Speed = input.Speed ?? product.PortableStorageProfile.Speed;
                product.PortableStorageProfile.Notes = NormalizeNote(input.Notes);
                break;
            case "Headphone":
                product.HeadphoneProfile!.Kind = input.HeadphoneKind ?? product.HeadphoneProfile.Kind;
                product.HeadphoneProfile.Connection = input.HeadphoneConnection ?? product.HeadphoneProfile.Connection;
                product.HeadphoneProfile.NoiseCancelling = input.HeadphoneNoiseCancelling ?? product.HeadphoneProfile.NoiseCancelling;
                product.HeadphoneProfile.ConnectorId = input.HeadphoneConnectorId;
                product.HeadphoneProfile.HasMicrophone = input.HeadphoneHasMicrophone;
                product.HeadphoneProfile.Notes = NormalizeNote(input.Notes);
                break;

            case "Case":
                product.CaseProfile!.Notes = NormalizeNote(input.Notes);
                if (selectedCompatibleModels is not null)
                {
                    SynchronizeCaseModelFits(product.CaseProfile, selectedCompatibleModels);
                }
                break;

            case "Glass":
                product.GlassProfile!.Notes = NormalizeNote(input.Notes);
                if (selectedCompatibleModels is not null)
                {
                    SynchronizeGlassModelFits(product.GlassProfile, selectedCompatibleModels);
                }

                var compatibleGlassModels = selectedCompatibleModels ??
                    product.GlassProfile.ModelFits
                        .Where(fit => !fit.IsDeleted)
                        .Select(fit => fit.ModelNavigation)
                        .ToList();
                if (compatibleGlassModels.Count == 0)
                    return new ServiceResult(false, "Add at least one compatible phone.", nameof(input.CompatibleModels), null);

                var glassModelName = GlassModelNaming.Build(compatibleGlassModels.Select(model => model.Name).ToList());
                if (!string.Equals(product.ModelNavigation.Name, glassModelName, StringComparison.Ordinal))
                {
                    var glassCategory = await GetOrCreateCategoryAsync("Glass");
                    if (glassCategory is null)
                        return new ServiceResult(false, "The 'Glass' category could not be saved.", nameof(input.CompatibleModels), null);

                    var glassModel = await models.FindAsync(model =>
                        model.ManufacturerId == product.ModelNavigation.ManufacturerId &&
                        model.CategoryId == glassCategory.Id &&
                        model.Name == glassModelName);

                    if (glassModel is null)
                    {
                        glassModel = new Model
                        {
                            ManufacturerId = product.ModelNavigation.ManufacturerId,
                            CategoryId = glassCategory.Id,
                            Name = glassModelName,
                        };
                        await models.AddAsync(glassModel, persist: false);
                    }

                    product.ModelId = glassModel.Id;
                    product.ModelNavigation = glassModel;
                }
                break;

            case "Camera Lens Protector":
                product.CameraLensProtectorProfile!.Notes = NormalizeNote(input.Notes);
                if (selectedCompatibleModels is not null)
                {
                    SynchronizeCameraLensProtectorModelFits(product.CameraLensProtectorProfile, selectedCompatibleModels);
                }

                var compatibleProtectorModels = selectedCompatibleModels ??
                    product.CameraLensProtectorProfile.ModelFits
                        .Where(fit => !fit.IsDeleted)
                        .Select(fit => fit.ModelNavigation)
                        .ToList();
                if (compatibleProtectorModels.Count == 0)
                    return new ServiceResult(false, "Add at least one compatible phone.", nameof(input.CompatibleModels), null);

                var protectorModelName = GlassModelNaming.Build(compatibleProtectorModels.Select(model => model.Name).ToList(), " Camera Lens Protector");
                if (!string.Equals(product.ModelNavigation.Name, protectorModelName, StringComparison.Ordinal))
                {
                    var protectorCategory = await GetOrCreateCategoryAsync("CameraLensProtector");
                    if (protectorCategory is null)
                        return new ServiceResult(false, "The 'CameraLensProtector' category could not be saved.", nameof(input.CompatibleModels), null);

                    var protectorModel = await models.FindAsync(model =>
                        model.ManufacturerId == product.ModelNavigation.ManufacturerId &&
                        model.CategoryId == protectorCategory.Id &&
                        model.Name == protectorModelName);

                    if (protectorModel is null)
                    {
                        protectorModel = new Model
                        {
                            ManufacturerId = product.ModelNavigation.ManufacturerId,
                            CategoryId = protectorCategory.Id,
                            Name = protectorModelName,
                        };
                        await models.AddAsync(protectorModel, persist: false);
                    }

                    product.ModelId = protectorModel.Id;
                    product.ModelNavigation = protectorModel;
                }
                break;
        }

        var after = CaptureEditableState(product, actualType);
        if (string.Equals(before, after, StringComparison.Ordinal))
            return new ServiceResult(true, "No changes were made.", null, input.ProductId) { Changed = false };

        await products.SaveChangesAsync();
        return new ServiceResult(true, "Product updated successfully.", null, input.ProductId) { Changed = true };
    }

    /// <inheritdoc />
    public async Task<BulkEditProductContextViewModel> GetProductsForBulkEditAsync(IReadOnlyCollection<int> productIds)
    {
        if (productIds is null || productIds.Count == 0)
            return BulkEditProductContextViewModel.Failure("Select at least one product to edit in bulk.");

        if (productIds.Any(id => id <= 0))
            return BulkEditProductContextViewModel.Failure("Select valid products to edit in bulk.");

        var distinctIds = productIds.Distinct().ToList();
        var loaded = new List<Product>(distinctIds.Count);
        foreach (var id in distinctIds)
        {
            var product = await products.FindWithIncludesAsync(id, EditIncludes);
            if (product is null)
                return BulkEditProductContextViewModel.Failure("One or more selected products could not be found.");
            loaded.Add(product);
        }

        var types = loaded.Select(GetProductType).ToList();
        if (types.Any(type => type is null))
            return BulkEditProductContextViewModel.Failure("One or more selected products have an unsupported type.");

        var distinctTypes = types.Select(type => type!).Distinct(StringComparer.Ordinal).ToList();
        if (distinctTypes.Count != 1)
            return BulkEditProductContextViewModel.Failure("Select products of the same type to edit them in bulk.");

        var canonicalType = distinctTypes[0];
        var distinctModelIds = loaded.Select(product => product.ModelId).Distinct().ToList();
        int? sharedModelId = distinctModelIds.Count == 1 ? distinctModelIds[0] : null;
        string? sharedManufacturerName = sharedModelId.HasValue
            ? loaded[0].ModelNavigation.ManufacturerNavigation.Name
            : null;
        string? sharedModelName = sharedModelId.HasValue
            ? loaded[0].ModelNavigation.Name
            : null;

        var latestBuys = loaded.Select(GetLatestBuyTransaction).ToList();
        var allHaveBuy = latestBuys.All(buy => buy is not null);
        var anyHasBuy = latestBuys.Any(buy => buy is not null);

        var summaries = loaded.Select((product, index) =>
        {
            var buy = latestBuys[index];
            return new BulkEditProductSummary(
                product.Id,
                canonicalType,
                BuildBulkSummaryTitle(product, canonicalType),
                BuildBulkSummaryIdentifier(product, canonicalType),
                buy?.FinishedPrice,
                product.Price,
                buy is not null);
        }).ToList().AsReadOnly();

        var paidPriceState = allHaveBuy
            ? ComputeNullableValueFieldState(latestBuys, buy => buy!.FinishedPrice)
            : new BulkFieldState<long?>(null, anyHasBuy);

        var finishedPriceState = ComputeNullableValueFieldState(loaded, product => product.Price);
        var notesState = ComputeReferenceFieldState(loaded, product => GetProfileNotes(product, canonicalType), StringComparer.Ordinal);

        var isDeviceType = IsDeviceType(canonicalType);
        var supportsColorAndGuarantee = SupportsColorAndGuarantee(canonicalType);

        return new BulkEditProductContextViewModel
        {
            Succeeded = true,
            Type = canonicalType,
            SharedModelId = sharedModelId,
            SharedManufacturerName = sharedManufacturerName,
            SharedModelName = sharedModelName,
            AllHaveBuyTransaction = allHaveBuy,
            AnyHasBuyTransaction = anyHasBuy,
            IsDeviceType = isDeviceType,
            SupportsColorAndGuarantee = supportsColorAndGuarantee,
            ProductIds = distinctIds.AsReadOnly(),
            SelectedProducts = summaries,
            PaidPrice = paidPriceState,
            FinishedPrice = finishedPriceState,
            Notes = notesState,
            ColorId = supportsColorAndGuarantee
                ? ComputeNullableValueFieldState(loaded, product => product.ColorId)
                : BulkFieldState<int?>.Empty,
            IsSecondHand = isDeviceType
                ? ComputeNullableValueFieldState(loaded, product => (bool?)(product.SecondHandProfile is not null))
                : BulkFieldState<bool?>.Empty,
            HasGuarantee = supportsColorAndGuarantee
                ? ComputeNullableValueFieldState(loaded, product => (bool?)(product.GuaranteeProfile is not null))
                : BulkFieldState<bool?>.Empty,
            GuaranteeCorporation = supportsColorAndGuarantee
                ? ComputeReferenceFieldState(loaded, product => product.GuaranteeProfile?.Corporation, StringComparer.Ordinal)
                : BulkFieldState<string?>.Empty,
            GuaranteeExpiry = supportsColorAndGuarantee
                ? ComputeNullableValueFieldState(loaded, product => product.GuaranteeProfile?.ExpirationDate)
                : BulkFieldState<DateTime?>.Empty,
            GuaranteeNotes = supportsColorAndGuarantee
                ? ComputeReferenceFieldState(loaded, product => product.GuaranteeProfile?.Notes, StringComparer.Ordinal)
                : BulkFieldState<string?>.Empty,
            PartNumberId = canonicalType == "Phone" && sharedModelId.HasValue
                ? ComputeNullableValueFieldState(loaded, product => product.PhoneProfile?.PartNumberId)
                : BulkFieldState<int?>.Empty,
            SupportsDualSim = canonicalType == "Phone"
                ? ComputeNullableValueFieldState(loaded, product => product.PhoneProfile?.SupportsDualSim)
                : BulkFieldState<bool?>.Empty,
            SupportsEsim = canonicalType == "Phone"
                ? ComputeNullableValueFieldState(loaded, product => product.PhoneProfile?.SupportsEsim)
                : BulkFieldState<bool?>.Empty,
            Cpu = canonicalType == "Laptop"
                ? ComputeReferenceFieldState(loaded, product => product.LaptopProfile?.CpuNavigation?.Name, StringComparer.Ordinal)
                : BulkFieldState<string?>.Empty,
            Gpu = canonicalType == "Laptop"
                ? ComputeReferenceFieldState(loaded, product => product.LaptopProfile?.GpuNavigation?.Name, StringComparer.Ordinal)
                : BulkFieldState<string?>.Empty,
            DisplaySize = canonicalType == "Laptop"
                ? ComputeNullableValueFieldState(loaded, product => (decimal?)product.LaptopProfile?.DisplaySize)
                : BulkFieldState<decimal?>.Empty,
            Connector1Id = canonicalType == "Cable"
                ? ComputeNullableValueFieldState(loaded, product => (int?)product.CableProfile?.Connector1Id)
                : BulkFieldState<int?>.Empty,
            Connector2Id = canonicalType == "Cable"
                ? ComputeNullableValueFieldState(loaded, product => (int?)product.CableProfile?.Connector2Id)
                : BulkFieldState<int?>.Empty,
            CableLength = canonicalType == "Cable"
                ? ComputeNullableValueFieldState(loaded, product => (decimal?)product.CableProfile?.Length)
                : BulkFieldState<decimal?>.Empty,
            Wattage = canonicalType == "Charger"
                ? ComputeNullableValueFieldState(loaded, product => (int?)product.ChargerProfile?.Wattage)
                : BulkFieldState<int?>.Empty,
            Pd = canonicalType switch
            {
                "Charger" => ComputeNullableValueFieldState(loaded, product => (bool?)product.ChargerProfile?.Pd),
                "Power Bank" => ComputeNullableValueFieldState(loaded, product => (bool?)product.PowerBankProfile?.Pd),
                _ => BulkFieldState<bool?>.Empty,
            },
            PortCount = canonicalType switch
            {
                "Charger" => ComputeNullableValueFieldState(loaded, product => (int?)product.ChargerProfile?.PortCount),
                "Power Bank" => ComputeNullableValueFieldState(loaded, product => (int?)product.PowerBankProfile?.PortCount),
                _ => BulkFieldState<int?>.Empty,
            },
            CapacityMah = canonicalType == "Power Bank"
                ? ComputeNullableValueFieldState(loaded, product => (int?)product.PowerBankProfile?.CapacityMah)
                : BulkFieldState<int?>.Empty,
            MaxWattage = canonicalType == "Power Bank"
                ? ComputeNullableValueFieldState(loaded, product => (int?)product.PowerBankProfile?.MaxWattage)
                : BulkFieldState<int?>.Empty,
            PortTypes = canonicalType == "Power Bank"
                ? ComputeSequenceFieldState(loaded, product => product.PowerBankProfile?.Ports
                    .OrderBy(port => port.PortNumber)
                    .Select(port => port.ConnectorId)
                    .ToList() ?? [])
                : new BulkFieldState<IReadOnlyList<int>>([], false),
            StorageKind = canonicalType == "Portable Storage"
                ? ComputeNullableValueFieldState(loaded, product => (StorageKind?)product.PortableStorageProfile?.Kind)
                : BulkFieldState<StorageKind?>.Empty,
            StorageCapacityId = canonicalType == "Portable Storage"
                ? ComputeNullableValueFieldState(loaded, product => (int?)product.PortableStorageProfile?.StorageCapacityId)
                : BulkFieldState<int?>.Empty,
            Speed = canonicalType == "Portable Storage"
                ? ComputeNullableValueFieldState(loaded, product => product.PortableStorageProfile?.Speed)
                : BulkFieldState<int?>.Empty,
            HeadphoneKind = canonicalType == "Headphone"
                ? ComputeNullableValueFieldState(loaded, product => (HeadphoneKind?)product.HeadphoneProfile?.Kind)
                : BulkFieldState<HeadphoneKind?>.Empty,
            HeadphoneConnection = canonicalType == "Headphone"
                ? ComputeNullableValueFieldState(loaded, product => (HeadphoneConnection?)product.HeadphoneProfile?.Connection)
                : BulkFieldState<HeadphoneConnection?>.Empty,
            HeadphoneNoiseCancelling = canonicalType == "Headphone"
                ? ComputeNullableValueFieldState(loaded, product => (bool?)product.HeadphoneProfile?.NoiseCancelling)
                : BulkFieldState<bool?>.Empty,
            HeadphoneConnectorId = canonicalType == "Headphone"
                ? ComputeNullableValueFieldState(loaded, product => product.HeadphoneProfile?.ConnectorId)
                : BulkFieldState<int?>.Empty,
            HeadphoneHasMicrophone = canonicalType == "Headphone"
                ? ComputeNullableValueFieldState(loaded, product => product.HeadphoneProfile?.HasMicrophone)
                : BulkFieldState<bool?>.Empty,
            CompatibleModels = canonicalType is "Case" or "Glass" or "Camera Lens Protector"
                ? ComputeSequenceFieldState(loaded, product => GetCompatibleModelIds(product, canonicalType))
                : new BulkFieldState<IReadOnlyList<int>>([], false),
        };
    }

    /// <inheritdoc />
    public async Task<ServiceResult> BulkUpdateProductsAsync(BulkEditProductsInputModel input)
    {
        if (input.ProductIds is null || input.ProductIds.Count == 0)
            return new ServiceResult(false, "Select at least one product to edit in bulk.", nameof(input.ProductIds), null);

        if (input.ProductIds.Any(id => id <= 0))
            return new ServiceResult(false, "Select valid products to edit in bulk.", nameof(input.ProductIds), null);

        var validationResults = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        if (!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
                input, new System.ComponentModel.DataAnnotations.ValidationContext(input), validationResults, validateAllProperties: true))
        {
            var failure = validationResults[0];
            return new ServiceResult(false, failure.ErrorMessage ?? "The submitted bulk edit data is invalid.",
                failure.MemberNames.FirstOrDefault(), null);
        }

        var distinctIds = input.ProductIds.Distinct().ToList();
        var loadedProducts = new List<Product>(distinctIds.Count);
        foreach (var id in distinctIds)
        {
            var product = await products.FindTrackedWithIncludesAsync(id, EditIncludes);
            if (product is null)
                return new ServiceResult(false, "One or more selected products could not be found.", nameof(input.ProductIds), null);
            loadedProducts.Add(product);
        }

        var types = loadedProducts.Select(GetProductType).ToList();
        if (types.Any(type => type is null))
            return new ServiceResult(false, "One or more selected products have an unsupported type.", nameof(input.Type), null);

        var distinctTypes = types.Select(type => type!).Distinct(StringComparer.Ordinal).ToList();
        if (distinctTypes.Count != 1)
            return new ServiceResult(false, "Select products of the same type to edit them in bulk.", nameof(input.ProductIds), null);

        var actualType = distinctTypes[0];
        if (!string.Equals(NormalizeProductType(input.Type), NormalizeProductType(actualType), StringComparison.Ordinal))
            return new ServiceResult(false, "The submitted product type does not match the selected products.", nameof(input.Type), null);

        var latestBuys = loadedProducts.ToDictionary(product => product.Id, GetLatestBuyTransaction);
        if (input.UpdatePaidPrice && input.PaidPrice.HasValue && loadedProducts.Any(product => latestBuys[product.Id] is null))
            return new ServiceResult(false, "Every selected product must have a purchase transaction to attach a paid price.", nameof(input.PaidPrice), null);

        var supportsColorAndGuarantee = SupportsColorAndGuarantee(actualType);
        var isDeviceType = IsDeviceType(actualType);

        if (supportsColorAndGuarantee && input.UpdateColorId && input.ColorId is > 0 && await colors.FindAsync(input.ColorId.Value) is null)
            return new ServiceResult(false, "Selected color not found.", nameof(input.ColorId), null);

        if (isDeviceType && input.UpdateIsSecondHand && !input.IsSecondHand.HasValue)
            return new ServiceResult(false, "Select Yes or No for second-hand status.", nameof(input.IsSecondHand), null);

        if (input.UpdateGuarantee && input.ClearGuarantee)
            return new ServiceResult(false, "Cannot both update and clear guarantee in the same request.", nameof(input.ClearGuarantee), null);

        if (supportsColorAndGuarantee && input.UpdateGuarantee && input.GuaranteeExpiry.HasValue &&
            (input.GuaranteeExpiry.Value.Year < 2000 || input.GuaranteeExpiry.Value.Year > 2100))
            return new ServiceResult(false, "Guarantee expiry must be between 2000 and 2100.", nameof(input.GuaranteeExpiry), null);

        var sharedModelId = loadedProducts.Select(product => product.ModelId).Distinct().Count() == 1
            ? loadedProducts[0].ModelId
            : (int?)null;

        if (actualType == "Phone")
        {
            if (input.UpdatePartNumberId)
            {
                if (!sharedModelId.HasValue)
                    return new ServiceResult(false, "Part number can only be edited when all selected phones share the same model.", nameof(input.PartNumberId), null);

                if (input.PartNumberId is > 0)
                {
                    var partNumber = await partNumbers.FindAsync(input.PartNumberId.Value);
                    if (partNumber is null || partNumber.ModelId != sharedModelId.Value)
                        return new ServiceResult(false, "Selected part number does not belong to the shared phone model.", nameof(input.PartNumberId), null);
                }
            }

            if (input.UpdateSupportsDualSim && !input.SupportsDualSim.HasValue)
                return new ServiceResult(false, "Select Yes or No for Dual SIM support.", nameof(input.SupportsDualSim), null);
            if (input.UpdateSupportsEsim && !input.SupportsEsim.HasValue)
                return new ServiceResult(false, "Select Yes or No for eSIM support.", nameof(input.SupportsEsim), null);
        }

        Cpu? selectedCpu = null;
        Gpu? selectedGpu = null;
        if (actualType == "Laptop")
        {
            if (input.UpdateCpu)
            {
                if (string.IsNullOrWhiteSpace(input.Cpu))
                    return new ServiceResult(false, "Select a valid CPU.", nameof(input.Cpu), null);
                selectedCpu = await cpus.FindAsync(cpu => cpu.Name == input.Cpu.Trim());
                if (selectedCpu is null)
                    return new ServiceResult(false, "Selected CPU was not found.", nameof(input.Cpu), null);
            }

            if (input.UpdateGpu && !string.IsNullOrWhiteSpace(input.Gpu))
            {
                selectedGpu = await gpus.FindAsync(gpu => gpu.Name == input.Gpu.Trim());
                if (selectedGpu is null)
                    return new ServiceResult(false, "Selected GPU was not found.", nameof(input.Gpu), null);
            }

            if (input.UpdateDisplaySize && (!input.DisplaySize.HasValue || input.DisplaySize <= 0))
                return new ServiceResult(false, "Display size must be greater than 0.", nameof(input.DisplaySize), null);
        }

        IReadOnlyList<DropdownOptionViewModel>? liveConnectors = null;
        if (actualType == "Cable")
        {
            if (input.UpdateConnector1Id || input.UpdateConnector2Id)
                liveConnectors = await GetConnectorsAsync();

            if (input.UpdateConnector1Id && (!input.Connector1Id.HasValue || !IsLiveConnector(liveConnectors!, input.Connector1Id.Value)))
                return new ServiceResult(false, "Select a valid connector for Connector 1.", nameof(input.Connector1Id), null);
            if (input.UpdateConnector2Id && (!input.Connector2Id.HasValue || !IsLiveConnector(liveConnectors!, input.Connector2Id.Value)))
                return new ServiceResult(false, "Select a valid connector for Connector 2.", nameof(input.Connector2Id), null);
            if (input.UpdateCableLength && (!input.CableLength.HasValue || input.CableLength < 0))
                return new ServiceResult(false, "Cable length cannot be negative.", nameof(input.CableLength), null);
        }

        if (actualType == "Charger")
        {
            if (input.UpdateWattage && (!input.Wattage.HasValue || input.Wattage < 0))
                return new ServiceResult(false, "Charger wattage must be non-negative.", nameof(input.Wattage), null);
            if (input.UpdatePd && !input.Pd.HasValue)
                return new ServiceResult(false, "Select Yes or No for PD.", nameof(input.Pd), null);
            if (input.UpdatePortCount && (!input.PortCount.HasValue || input.PortCount <= 0))
                return new ServiceResult(false, "Port count must be at least 1.", nameof(input.PortCount), null);
        }

        List<int> parsedPortTypes = [];
        if (actualType == "Power Bank")
        {
            if (input.UpdateCapacityMah && (!input.CapacityMah.HasValue || input.CapacityMah < 0))
                return new ServiceResult(false, "Power Bank capacity must be non-negative.", nameof(input.CapacityMah), null);
            if (input.UpdateMaxWattage && (!input.MaxWattage.HasValue || input.MaxWattage < 0))
                return new ServiceResult(false, "Power Bank max wattage must be non-negative.", nameof(input.MaxWattage), null);
            if (input.UpdatePd && !input.Pd.HasValue)
                return new ServiceResult(false, "Select Yes or No for PD.", nameof(input.Pd), null);
            if (input.UpdatePortTypes)
            {
                if (input.PortTypes is null || input.PortTypes.Count == 0)
                    return new ServiceResult(false, "Add at least one port connector.", nameof(input.PortTypes), null);

                liveConnectors ??= await GetConnectorsAsync();
                foreach (var portType in input.PortTypes)
                {
                    if (!IsLiveConnector(liveConnectors, portType))
                        return new ServiceResult(false, "Select a valid connector for every port.", nameof(input.PortTypes), null);
                    parsedPortTypes.Add(portType);
                }
            }
        }

        if (actualType == "Portable Storage")
        {
            if (input.UpdateStorageKind && (!input.StorageKind.HasValue || !Enum.IsDefined(input.StorageKind.Value)))
                return new ServiceResult(false, "Select a valid storage kind.", nameof(input.StorageKind), null);
            if (input.UpdateStorageCapacityId &&
                (!input.StorageCapacityId.HasValue || await storageCapacities.FindAsync(input.StorageCapacityId.Value) is null))
                return new ServiceResult(false, "Select a valid storage capacity.", nameof(input.StorageCapacityId), null);
            if (input.UpdateSpeed && input.Speed is < 0)
                return new ServiceResult(false, "Storage speed cannot be negative.", nameof(input.Speed), null);
        }

        if (actualType == "Headphone")
        {
            if (input.UpdateHeadphoneKind && (!input.HeadphoneKind.HasValue || !Enum.IsDefined(input.HeadphoneKind.Value)))
                return new ServiceResult(false, "Select a valid headphone kind.", nameof(input.HeadphoneKind), null);
            if (input.UpdateHeadphoneConnection && (!input.HeadphoneConnection.HasValue || !Enum.IsDefined(input.HeadphoneConnection.Value)))
                return new ServiceResult(false, "Select a valid headphone connection.", nameof(input.HeadphoneConnection), null);
            if (input.UpdateHeadphoneNoiseCancelling && !input.HeadphoneNoiseCancelling.HasValue)
                return new ServiceResult(false, "Select Yes or No for noise cancelling.", nameof(input.HeadphoneNoiseCancelling), null);
            if (input.UpdateHeadphoneConnectorId && input.HeadphoneConnectorId.HasValue)
            {
                liveConnectors ??= await GetConnectorsAsync();
                if (!IsLiveConnector(liveConnectors, input.HeadphoneConnectorId.Value))
                    return new ServiceResult(false, "Select a valid connector.", nameof(input.HeadphoneConnectorId), null);
            }
        }

        List<Model>? selectedCompatibleModels = null;
        Category? derivedFitCategory = null;
        if (actualType is "Case" or "Glass" or "Camera Lens Protector" && input.UpdateCompatibleModels)
        {
            if (actualType is "Glass" or "Camera Lens Protector" && (input.CompatibleModels is null || input.CompatibleModels.Count == 0))
                return new ServiceResult(false, "Add at least one compatible phone.", nameof(input.CompatibleModels), null);

            selectedCompatibleModels = [];
            var selectedIds = new HashSet<int>();
            foreach (var modelId in input.CompatibleModels ?? [])
            {
                if (modelId <= 0 || !selectedIds.Add(modelId))
                    return new ServiceResult(false, "Compatible model IDs must be positive and distinct.", nameof(input.CompatibleModels), null);
                var model = await models.FindAsync(item => item.Id == modelId && item.CategoryNavigation.Name == PhoneCategoryName);
                if (model is null)
                    return new ServiceResult(false, "Every compatible model must be an existing phone model.", nameof(input.CompatibleModels), null);
                selectedCompatibleModels.Add(model);
            }

            if (actualType == "Glass")
            {
                derivedFitCategory = await GetOrCreateCategoryAsync("Glass");
                if (derivedFitCategory is null)
                    return new ServiceResult(false, "The 'Glass' category could not be saved.", nameof(input.CompatibleModels), null);
            }
            else if (actualType == "Camera Lens Protector")
            {
                derivedFitCategory = await GetOrCreateCategoryAsync("CameraLensProtector");
                if (derivedFitCategory is null)
                    return new ServiceResult(false, "The 'CameraLensProtector' category could not be saved.", nameof(input.CompatibleModels), null);
            }
        }

        var beforeStates = loadedProducts.Select(product => CaptureEditableState(product, actualType)).ToList();
        var resolvedDerivedModelsByManufacturer = new Dictionary<int, Model>();

        foreach (var product in loadedProducts)
        {
            if (input.UpdateFinishedPrice)
                product.Price = input.FinishedPrice;

            if (input.UpdatePaidPrice)
            {
                var latestBuy = latestBuys[product.Id];
                if (latestBuy is not null)
                    latestBuy.FinishedPrice = input.PaidPrice;
            }

            if (supportsColorAndGuarantee && input.UpdateColorId)
                product.ColorId = input.ColorId is > 0 ? input.ColorId.Value : null;

            if (isDeviceType && input.UpdateIsSecondHand)
            {
                if (input.IsSecondHand!.Value)
                {
                    if (product.SecondHandProfile is not null)
                    {
                        product.SecondHandProfile.IsDeleted = false;
                    }
                    else
                    {
                        product.SecondHandProfile = new SecondHand
                        {
                            ProductId = product.Id,
                            TestPeriodDays = 30,
                            UsedDurationDays = 0,
                        };
                    }
                }
                else if (product.SecondHandProfile is not null)
                {
                    product.SecondHandProfile.IsDeleted = true;
                }
            }

            if (supportsColorAndGuarantee)
            {
                if (input.ClearGuarantee)
                {
                    if (product.GuaranteeProfile is not null)
                        product.GuaranteeProfile.IsDeleted = true;
                }
                else if (input.UpdateGuarantee)
                {
                    if (product.GuaranteeProfile is not null)
                        product.GuaranteeProfile.IsDeleted = false;
                    product.GuaranteeProfile ??= new Guarantee { ProductId = product.Id, StartDate = DateTime.Today };
                    product.GuaranteeProfile.Corporation = string.IsNullOrWhiteSpace(input.GuaranteeCorporation)
                        ? "Shop Warranty"
                        : input.GuaranteeCorporation.Trim();
                    product.GuaranteeProfile.ExpirationDate = input.GuaranteeExpiry ?? DateTime.Today.AddYears(1);
                    product.GuaranteeProfile.Notes = NormalizeNote(input.GuaranteeNotes);
                }
            }

            if (input.UpdateNotes)
                SetProfileNotes(product, actualType, NormalizeNote(input.Notes));

            switch (actualType)
            {
                case "Phone":
                    if (input.UpdatePartNumberId)
                        product.PhoneProfile!.PartNumberId = input.PartNumberId is > 0 ? input.PartNumberId.Value : null;
                    if (input.UpdateSupportsDualSim)
                        product.PhoneProfile!.SupportsDualSim = input.SupportsDualSim!.Value;
                    if (input.UpdateSupportsEsim)
                        product.PhoneProfile!.SupportsEsim = input.SupportsEsim!.Value;
                    break;

                case "Laptop":
                    if (input.UpdateCpu && selectedCpu is not null)
                        product.LaptopProfile!.CpuId = selectedCpu.Id;
                    if (input.UpdateGpu)
                        product.LaptopProfile!.GpuId = selectedGpu?.Id;
                    if (input.UpdateDisplaySize)
                        product.LaptopProfile!.DisplaySize = input.DisplaySize!.Value;
                    break;

                case "Cable":
                    if (input.UpdateConnector1Id)
                        product.CableProfile!.Connector1Id = input.Connector1Id!.Value;
                    if (input.UpdateConnector2Id)
                        product.CableProfile!.Connector2Id = input.Connector2Id!.Value;
                    if (input.UpdateCableLength)
                        product.CableProfile!.Length = input.CableLength!.Value;
                    break;

                case "Charger":
                    if (input.UpdateWattage)
                        product.ChargerProfile!.Wattage = input.Wattage!.Value;
                    if (input.UpdatePd)
                        product.ChargerProfile!.Pd = input.Pd!.Value;
                    if (input.UpdatePortCount)
                        product.ChargerProfile!.PortCount = input.PortCount!.Value;
                    break;

                case "Power Bank":
                    if (input.UpdateCapacityMah)
                        product.PowerBankProfile!.CapacityMah = input.CapacityMah!.Value;
                    if (input.UpdateMaxWattage)
                        product.PowerBankProfile!.MaxWattage = input.MaxWattage!.Value;
                    if (input.UpdatePd)
                        product.PowerBankProfile!.Pd = input.Pd!.Value;
                    if (input.UpdatePortTypes)
                    {
                        product.PowerBankProfile!.PortCount = parsedPortTypes.Count;
                        product.PowerBankProfile.Ports.Clear();
                        for (var index = 0; index < parsedPortTypes.Count; index++)
                        {
                            product.PowerBankProfile.Ports.Add(new PowerBankPort
                            {
                                PowerBankNavigation = product.PowerBankProfile,
                                PortNumber = index + 1,
                                ConnectorId = parsedPortTypes[index],
                            });
                        }
                    }
                    break;

                case "Portable Storage":
                    if (input.UpdateStorageKind)
                        product.PortableStorageProfile!.Kind = input.StorageKind!.Value;
                    if (input.UpdateStorageCapacityId)
                        product.PortableStorageProfile!.StorageCapacityId = input.StorageCapacityId!.Value;
                    if (input.UpdateSpeed)
                        product.PortableStorageProfile!.Speed = input.Speed;
                    break;

                case "Headphone":
                    if (input.UpdateHeadphoneKind)
                        product.HeadphoneProfile!.Kind = input.HeadphoneKind!.Value;
                    if (input.UpdateHeadphoneConnection)
                        product.HeadphoneProfile!.Connection = input.HeadphoneConnection!.Value;
                    if (input.UpdateHeadphoneNoiseCancelling)
                        product.HeadphoneProfile!.NoiseCancelling = input.HeadphoneNoiseCancelling!.Value;
                    if (input.UpdateHeadphoneConnectorId)
                        product.HeadphoneProfile!.ConnectorId = input.HeadphoneConnectorId is > 0 ? input.HeadphoneConnectorId.Value : null;
                    if (input.UpdateHeadphoneHasMicrophone)
                        product.HeadphoneProfile!.HasMicrophone = input.HeadphoneHasMicrophone;
                    break;

                case "Case":
                    if (selectedCompatibleModels is not null)
                        SynchronizeCaseModelFits(product.CaseProfile!, selectedCompatibleModels);
                    break;

                case "Glass":
                    if (selectedCompatibleModels is not null)
                    {
                        SynchronizeGlassModelFits(product.GlassProfile!, selectedCompatibleModels);
                        var glassModelName = GlassModelNaming.Build(selectedCompatibleModels.Select(model => model.Name).ToList());
                        if (!string.Equals(product.ModelNavigation.Name, glassModelName, StringComparison.Ordinal))
                        {
                            var targetModel = await ResolveOrCreateDerivedModelAsync(
                                product.ModelNavigation.ManufacturerId,
                                derivedFitCategory!.Id,
                                glassModelName,
                                resolvedDerivedModelsByManufacturer);
                            product.ModelId = targetModel.Id;
                            product.ModelNavigation = targetModel;
                        }
                    }
                    break;

                case "Camera Lens Protector":
                    if (selectedCompatibleModels is not null)
                    {
                        SynchronizeCameraLensProtectorModelFits(product.CameraLensProtectorProfile!, selectedCompatibleModels);
                        var protectorModelName = GlassModelNaming.Build(selectedCompatibleModels.Select(model => model.Name).ToList(), " Camera Lens Protector");
                        if (!string.Equals(product.ModelNavigation.Name, protectorModelName, StringComparison.Ordinal))
                        {
                            var targetModel = await ResolveOrCreateDerivedModelAsync(
                                product.ModelNavigation.ManufacturerId,
                                derivedFitCategory!.Id,
                                protectorModelName,
                                resolvedDerivedModelsByManufacturer);
                            product.ModelId = targetModel.Id;
                            product.ModelNavigation = targetModel;
                        }
                    }
                    break;
            }
        }

        var hasAnyChange = loadedProducts
            .Select((product, index) => !string.Equals(beforeStates[index], CaptureEditableState(product, actualType), StringComparison.Ordinal))
            .Any(changed => changed);

        if (!hasAnyChange)
            return new ServiceResult(true, "No changes were made.", null, loadedProducts[0].Id) { Changed = false };

        await products.SaveChangesAsync();
        Logger.LogInformation("Bulk updated {Count} {Type} products: {Ids}", loadedProducts.Count, actualType, string.Join(",", distinctIds));
        return new ServiceResult(true, $"Updated {loadedProducts.Count} products successfully.", null, loadedProducts[0].Id) { Changed = true };
    }

    private async Task<Model> ResolveOrCreateDerivedModelAsync(
        int manufacturerId,
        int categoryId,
        string modelName,
        IDictionary<int, Model> cache)
    {
        if (cache.TryGetValue(manufacturerId, out var cached))
            return cached;

        var existing = await models.FindAsync(model =>
            model.ManufacturerId == manufacturerId &&
            model.CategoryId == categoryId &&
            model.Name == modelName);

        if (existing is not null)
        {
            cache[manufacturerId] = existing;
            return existing;
        }

        var created = new Model
        {
            ManufacturerId = manufacturerId,
            CategoryId = categoryId,
            Name = modelName,
        };
        await models.AddAsync(created, persist: false);
        cache[manufacturerId] = created;
        return created;
    }

    private static Transaction? GetLatestBuyTransaction(Product product) =>
        product.Transactions
            .Where(transaction => !transaction.IsDeleted && transaction.Direction == TransactionDirection.Buy)
            .OrderByDescending(transaction => transaction.Date)
            .ThenByDescending(transaction => transaction.Id)
            .FirstOrDefault();

    private static BulkFieldState<T?> ComputeNullableValueFieldState<TSource, T>(
        IReadOnlyList<TSource> items,
        Func<TSource, T?> selector) where T : struct
    {
        var first = selector(items[0]);
        for (var i = 1; i < items.Count; i++)
        {
            if (!EqualityComparer<T?>.Default.Equals(first, selector(items[i])))
                return new BulkFieldState<T?>(null, true);
        }

        return new BulkFieldState<T?>(first, false);
    }

    private static BulkFieldState<T?> ComputeReferenceFieldState<TSource, T>(
        IReadOnlyList<TSource> items,
        Func<TSource, T?> selector,
        IEqualityComparer<T?> comparer) where T : class
    {
        var first = selector(items[0]);
        for (var i = 1; i < items.Count; i++)
        {
            if (!comparer.Equals(first, selector(items[i])))
                return new BulkFieldState<T?>(null, true);
        }

        return new BulkFieldState<T?>(first, false);
    }

    private static BulkFieldState<IReadOnlyList<int>> ComputeSequenceFieldState(
        IReadOnlyList<Product> items,
        Func<Product, IReadOnlyList<int>> selector)
    {
        var first = selector(items[0]);
        for (var i = 1; i < items.Count; i++)
        {
            if (!first.SequenceEqual(selector(items[i])))
                return new BulkFieldState<IReadOnlyList<int>>([], true);
        }

        return new BulkFieldState<IReadOnlyList<int>>(first, false);
    }

    private static IReadOnlyList<int> GetCompatibleModelIds(Product product, string type) => type switch
    {
        "Case" => product.CaseProfile?.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelId).OrderBy(id => id).ToList() ?? [],
        "Glass" => product.GlassProfile?.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelId).OrderBy(id => id).ToList() ?? [],
        "Camera Lens Protector" => product.CameraLensProtectorProfile?.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelId).OrderBy(id => id).ToList() ?? [],
        _ => [],
    };

    private static string BuildBulkSummaryTitle(Product product, string type) => type == "Apple ID"
        ? "Apple ID"
        : $"{product.ModelNavigation.ManufacturerNavigation.Name} {product.ModelNavigation.Name}";

    private static string BuildBulkSummaryIdentifier(Product product, string type) => type switch
    {
        "Phone" => "IMEI: " + (product.PhoneProfile?.IMEI1 ?? product.Barcode),
        "Apple ID" => product.AppleIdProfile?.Email ?? product.Barcode,
        _ => "Barcode: " + product.Barcode,
    };

    private static string? GetProfileNotes(Product product, string type) => type switch
    {
        "Phone" => product.PhoneProfile?.Notes,
        "Tablet" => product.TabletProfile?.Notes,
        "Smart Watch" => product.SmartWatchProfile?.Notes,
        "Laptop" => product.LaptopProfile?.Notes,
        "Apple ID" => product.AppleIdProfile?.Notes,
        "Cable" => product.CableProfile?.Notes,
        "Charger" => product.ChargerProfile?.Notes,
        "Power Bank" => product.PowerBankProfile?.Notes,
        "Portable Storage" => product.PortableStorageProfile?.Notes,
        "Headphone" => product.HeadphoneProfile?.Notes,
        "Case" => product.CaseProfile?.Notes,
        "Glass" => product.GlassProfile?.Notes,
        "Camera Lens Protector" => product.CameraLensProtectorProfile?.Notes,
        _ => null,
    };

    private static void SetProfileNotes(Product product, string type, string? notes)
    {
        switch (type)
        {
            case "Phone": product.PhoneProfile!.Notes = notes; break;
            case "Tablet": product.TabletProfile!.Notes = notes; break;
            case "Smart Watch": product.SmartWatchProfile!.Notes = notes; break;
            case "Laptop": product.LaptopProfile!.Notes = notes; break;
            case "Apple ID": product.AppleIdProfile!.Notes = notes; break;
            case "Cable": product.CableProfile!.Notes = notes; break;
            case "Charger": product.ChargerProfile!.Notes = notes; break;
            case "Power Bank": product.PowerBankProfile!.Notes = notes; break;
            case "Portable Storage": product.PortableStorageProfile!.Notes = notes; break;
            case "Headphone": product.HeadphoneProfile!.Notes = notes; break;
            case "Case": product.CaseProfile!.Notes = notes; break;
            case "Glass": product.GlassProfile!.Notes = notes; break;
            case "Camera Lens Protector": product.CameraLensProtectorProfile!.Notes = notes; break;
        }
    }


    private static void SynchronizeCaseModelFits(Case profile, IReadOnlyCollection<Model> selectedModels)
    {
        var selectedIds = selectedModels.Select(model => model.Id).ToHashSet();
        foreach (var fit in profile.ModelFits.Where(fit => !fit.IsDeleted && !selectedIds.Contains(fit.ModelId)))
            fit.IsDeleted = true;

        var existingIds = profile.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelId).ToHashSet();
        foreach (var model in selectedModels.Where(model => !existingIds.Contains(model.Id)))
            profile.ModelFits.Add(new CaseModelFit { CaseNavigation = profile, ModelId = model.Id, ModelNavigation = model });
    }

    private static void SynchronizeGlassModelFits(Glass profile, IReadOnlyCollection<Model> selectedModels)
    {
        var selectedIds = selectedModels.Select(model => model.Id).ToHashSet();
        foreach (var fit in profile.ModelFits.Where(fit => !fit.IsDeleted && !selectedIds.Contains(fit.ModelId)))
            fit.IsDeleted = true;

        var existingIds = profile.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelId).ToHashSet();
        foreach (var model in selectedModels.Where(model => !existingIds.Contains(model.Id)))
            profile.ModelFits.Add(new GlassModelFit { GlassNavigation = profile, ModelId = model.Id, ModelNavigation = model });
    }

    private static void SynchronizeCameraLensProtectorModelFits(CameraLensProtector profile, IReadOnlyCollection<Model> selectedModels)
    {
        var selectedIds = selectedModels.Select(model => model.Id).ToHashSet();
        foreach (var fit in profile.ModelFits.Where(fit => !fit.IsDeleted && !selectedIds.Contains(fit.ModelId)))
            fit.IsDeleted = true;

        var existingIds = profile.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelId).ToHashSet();
        foreach (var model in selectedModels.Where(model => !existingIds.Contains(model.Id)))
            profile.ModelFits.Add(new CameraLensProtectorModelFit { CameraLensProtectorNavigation = profile, ModelId = model.Id, ModelNavigation = model });
    }

    private static string? GetProductType(Product product)
    {
        if (product.PhoneProfile is not null) return "Phone";
        if (product.AppleIdProfile is not null) return "Apple ID";
        if (product.TabletProfile is not null) return "Tablet";
        if (product.SmartWatchProfile is not null) return "Smart Watch";
        if (product.LaptopProfile is not null) return "Laptop";
        if (product.CableProfile is not null) return "Cable";
        if (product.ChargerProfile is not null) return "Charger";
        if (product.PowerBankProfile is not null) return "Power Bank";
        if (product.PortableStorageProfile is not null) return "Portable Storage";
        if (product.HeadphoneProfile is not null) return "Headphone";
        if (product.CaseProfile is not null) return "Case";
        if (product.GlassProfile is not null) return "Glass";
        if (product.CameraLensProtectorProfile is not null) return "Camera Lens Protector";
        return null;
    }

    private static string NormalizeProductType(string? type)
        => string.Concat((type ?? string.Empty).Where(character => !char.IsWhiteSpace(character) && character != '-')).ToLowerInvariant();

    private static bool IsDeviceType(string type)
        => type is "Phone" or "Tablet" or "Smart Watch" or "Laptop";

    private static bool SupportsColorAndGuarantee(string type)
        => IsDeviceType(type) || type == "Headphone";

    private static string CaptureEditableState(Product product, string type)
    {
        object? typeSpecific = type switch
        {
            "Phone" => new
            {
                product.PhoneProfile!.IMEI1,
                product.PhoneProfile.IMEI2,
                product.PhoneProfile.PartNumberId,
                product.PhoneProfile.SupportsDualSim,
                product.PhoneProfile.SupportsEsim,
                product.PhoneProfile.Notes
            },
            "Tablet" => new { product.TabletProfile!.Notes },
            "Smart Watch" => new { product.SmartWatchProfile!.Notes },
            "Laptop" => new { product.LaptopProfile!.CpuId, product.LaptopProfile.GpuId, product.LaptopProfile.DisplaySize, product.LaptopProfile.Notes },
            "Apple ID" => new
            {
                product.AppleIdProfile!.Password,
                product.AppleIdProfile.SecurityAnswer1,
                product.AppleIdProfile.SecurityAnswer2,
                product.AppleIdProfile.SecurityAnswer3,
                product.AppleIdProfile.Notes,
            },
            "Cable" => new { product.CableProfile!.Connector1Id, product.CableProfile.Connector2Id, product.CableProfile.Length, product.CableProfile.Notes },
            "Charger" => new { product.ChargerProfile!.Wattage, product.ChargerProfile.Pd, product.ChargerProfile.PortCount, product.ChargerProfile.Notes },
            "Power Bank" => new
            {
                product.PowerBankProfile!.CapacityMah,
                product.PowerBankProfile.MaxWattage,
                product.PowerBankProfile.PortCount,
                product.PowerBankProfile.Pd,
                product.PowerBankProfile.Notes,
                Ports = product.PowerBankProfile.Ports.OrderBy(port => port.PortNumber)
                    .Select(port => new { port.PortNumber, port.ConnectorId }).ToArray()
            },
            "Portable Storage" => new { product.PortableStorageProfile!.Kind, product.PortableStorageProfile.StorageCapacityId, product.PortableStorageProfile.Speed, product.PortableStorageProfile.Notes },
            "Headphone" => new
            {
                product.HeadphoneProfile!.Kind,
                product.HeadphoneProfile.Connection,
                product.HeadphoneProfile.NoiseCancelling,
                product.HeadphoneProfile.ConnectorId,
                product.HeadphoneProfile.HasMicrophone,
                product.HeadphoneProfile.Notes,
            },
            "Case" => new { product.CaseProfile!.Notes, ModelIds = product.CaseProfile.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelId).OrderBy(id => id).ToArray() },
            "Glass" => new { product.GlassProfile!.Notes, ModelIds = product.GlassProfile.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelId).OrderBy(id => id).ToArray() },
            "Camera Lens Protector" => new { product.CameraLensProtectorProfile!.Notes, ModelIds = product.CameraLensProtectorProfile.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelId).OrderBy(id => id).ToArray() },
            _ => null
        };

        var secondHand = IsDeviceType(type) && product.SecondHandProfile is { IsDeleted: false };
        var guarantee = SupportsColorAndGuarantee(type) && product.GuaranteeProfile is { IsDeleted: false }
            ? new { product.GuaranteeProfile.StartDate, product.GuaranteeProfile.ExpirationDate, product.GuaranteeProfile.Corporation, product.GuaranteeProfile.Notes }
            : null;

        var paidPrice = product.Transactions
            .Where(transaction => !transaction.IsDeleted && transaction.Direction == TransactionDirection.Buy)
            .OrderByDescending(transaction => transaction.Date)
            .ThenByDescending(transaction => transaction.Id)
            .Select(transaction => transaction.FinishedPrice)
            .FirstOrDefault();

        return System.Text.Json.JsonSerializer.Serialize(new
        {
            product.ModelId,
            product.Price,
            PaidPrice = paidPrice,
            product.Barcode,
            product.ColorId,
            SecondHand = secondHand,
            Guarantee = guarantee,
            TypeSpecific = typeSpecific
        });
    }

    public Task<Product?> GetProductForEditAsync(int id) => products.FindWithIncludesAsync(id, EditIncludes);

    private async Task<ServiceResult> CreateAccessoryBatchAsync(int sellerId, int count, long? price, decimal? profitPercent, long? profitAmount, int manufacturerId, int modelId, string categoryName, Action<Product> configure)
    {
        if (count < 1)
            return new ServiceResult(false, "Count must be at least 1.", null, null);
        if (!TryResolvePurchasePrices(price, profitPercent, profitAmount, out var finishedPrice, out var priceFailure, "Price"))
            return priceFailure!;
        if (await manufacturers.FindAsync(manufacturerId) is null)
            return new ServiceResult(false, "Selected manufacturer not found.", nameof(manufacturerId), null);
        var model = await models.FindAsync(m => m.Id == modelId && m.ManufacturerId == manufacturerId && m.CategoryNavigation.Name == categoryName);
        if (model is null)
            return new ServiceResult(false, "Selected model not found for this manufacturer.", nameof(modelId), null);

        var purchaseParties = await ResolvePurchasePartiesAsync(sellerId);
        if (purchaseParties.Failure is not null)
            return purchaseParties.Failure;

        var batch = new List<Product>(count);
        var purchaseTransactions = new List<Transaction>(count);
        for (var i = 0; i < count; i++)
        {
            var product = new Product { ModelId = model.Id, ModelNavigation = model, Barcode = Guid.NewGuid().ToString("N")[..12], Price = finishedPrice };
            configure(product);
            batch.Add(product);
            purchaseTransactions.Add(new Transaction { ProductNavigation = product, SellerId = purchaseParties.SellerId, CustomerId = purchaseParties.CustomerId, FinishedPrice = price, Date = DateTime.Now, Direction = TransactionDirection.Buy });
        }
        await transactions.AddRangeAsync(purchaseTransactions, persist: false);
        if (await products.AddRangeAsync(batch) <= 0)
            return new ServiceResult(false, "The accessory products could not be saved. Check the details and try again.", null, null);
        return new ServiceResult(true, null, null, batch[0].Id);
    }
    private async Task<ServiceResult> CreateDeviceAsync(int sellerId, int manufacturerId, int modelId, string categoryName, long? price, decimal? profitPercent, long? profitAmount, bool isSecondHand, int? testPeriodDays, string? secondHandNotes, bool hasGuarantee, string? guaranteeCorporation, DateTime? guaranteeExpiry, string? guaranteeNotes, object profile)
    {
        if (!TryResolvePurchasePrices(price, profitPercent, profitAmount, out var finishedPrice, out var priceFailure, "Price")) return priceFailure!;
        if (await manufacturers.FindAsync(manufacturerId) is null) return new ServiceResult(false, "Selected manufacturer not found.", nameof(manufacturerId), null);
        var model = await models.FindAsync(m => m.Id == modelId && m.ManufacturerId == manufacturerId && m.CategoryNavigation.Name == categoryName);
        if (model is null) return new ServiceResult(false, "Selected model not found for this manufacturer.", nameof(modelId), null);
        var purchaseParties = await ResolvePurchasePartiesAsync(sellerId);
        if (purchaseParties.Failure is not null) return purchaseParties.Failure;
        var product = new Product { ModelId = model.Id, Barcode = Guid.NewGuid().ToString("N")[..12], Price = finishedPrice, SecondHandProfile = isSecondHand ? new SecondHand { TestPeriodDays = testPeriodDays ?? 30, UsedDurationDays = 0, Notes = NormalizeNote(secondHandNotes) } : null, GuaranteeProfile = hasGuarantee ? new Guarantee { StartDate = DateTime.Today, ExpirationDate = guaranteeExpiry ?? DateTime.Today.AddYears(1), Corporation = string.IsNullOrWhiteSpace(guaranteeCorporation) ? "Shop Warranty" : guaranteeCorporation.Trim(), Notes = NormalizeNote(guaranteeNotes) } : null };
        switch (profile) { case Tablet x: product.TabletProfile = x; break; case SmartWatch x: product.SmartWatchProfile = x; break; case Laptop x: product.LaptopProfile = x; break; default: throw new ArgumentException("Unsupported device profile.", nameof(profile)); }
        await transactions.AddAsync(new Transaction
        {
            ProductNavigation = product,
            SellerId = purchaseParties.SellerId,
            CustomerId = purchaseParties.CustomerId,
            FinishedPrice = price,
            Date = DateTime.Now,
            Direction = TransactionDirection.Buy,
        }, persist: false);
        var saved = await products.AddAsync(product) > 0;
        if (!saved) return new ServiceResult(false, "The product could not be saved. Check the details and try again.", null, null);
        var productId = product.Id;
        return new ServiceResult(true, null, null, productId);
    }

    private async Task<PurchasePartyResolution> ResolvePurchasePartiesAsync(int sellerId)
    {
        if (await sellers.FindAsync(sellerId) is null)
            return new PurchasePartyResolution(0, 0,
                new ServiceResult(false, "Selected seller not found.", "SellerId", null));

        var shop = await ShopPartyResolver.ResolveAsync(people, sellers, customers);
        if (shop.Error is not null)
            return new PurchasePartyResolution(0, 0, new ServiceResult(false, shop.Error, null, null));

        return new PurchasePartyResolution(sellerId, shop.CustomerId, null);
    }

    private sealed record PurchasePartyResolution(int SellerId, int CustomerId, ServiceResult? Failure);

    private async Task<Model> AddModelAsync(int manufacturerId, int categoryId, string name)
    {
        var model = new Model { ManufacturerId = manufacturerId, CategoryId = categoryId, Name = name };
        await models.AddAsync(model);
        return model;
    }

    private static bool TryResolvePurchasePrices(
        long? paidPrice,
        decimal? profitPercent,
        long? profitAmount,
        out long? finishedPrice,
        out ServiceResult? failure,
        string errorField)
    {
        finishedPrice = null;
        failure = null;

        if (!paidPrice.HasValue)
        {
            if (profitPercent.HasValue || profitAmount.HasValue)
            {
                failure = new ServiceResult(false, "Enter a paid price when setting profit.", errorField, null);
                return false;
            }

            return true;
        }

        if (paidPrice.Value < 0 || paidPrice.Value > MoneyLimits.MaxRials)
        {
            failure = new ServiceResult(
                false,
                paidPrice.Value > MoneyLimits.MaxRials
                    ? "The price is too large."
                    : "The price cannot be negative.",
                errorField,
                null);
            return false;
        }

        if (profitAmount > MoneyLimits.MaxRials)
        {
            failure = new ServiceResult(
                false,
                "The profit amount is too large.",
                nameof(CreatePhoneInputModel.ProfitAmount),
                null);
            return false;
        }

        if (!TryComputeFinishedPrice(paidPrice.Value, profitPercent, profitAmount, out var computed))
        {
            failure = new ServiceResult(false, "The price is too large.", errorField, null);
            return false;
        }

        finishedPrice = computed;
        return true;
    }

    /// <summary>
    /// Computes the finished price stored on <see cref="Product.Price"/> from the paid cost and the
    /// profit inputs, using the agreed amount-first rule: a supplied amount wins, otherwise a
    /// supplied percent is applied, otherwise the paid price is the finished price. Amount-first is
    /// a safety net for partial/stale posts — when the client keeps percent and amount in sync both
    /// branches agree. The result is never negative.
    /// </summary>
    private static bool TryComputeFinishedPrice(long paid, decimal? percent, long? amount, out long finished)
    {
        finished = 0;

        try
        {
            var value = amount.HasValue
                ? (decimal)paid + amount.Value
                : percent.HasValue
                    ? (decimal)paid + Math.Floor((decimal)paid * percent.Value / 100m)
                    : paid;

            if (value < 0)
                value = 0;

            if (value > MoneyLimits.MaxRials)
                return false;

            finished = (long)value;
            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    /// <summary>Trims a free-text note and maps whitespace-only input to null.</summary>
    private static string? NormalizeNote(string? note)
        => string.IsNullOrWhiteSpace(note) ? null : note.Trim();
}
