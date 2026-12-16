namespace MobileShop.Services.DataServices.Dal;

/// <summary>Provides the transaction, invoice, and PDF operations for the Transactions area.</summary>
public class TransactionsDataService(
    IBaseRepo<Transaction> transactions,
    IBaseRepo<Seller> sellers,
    IBaseRepo<Customer> customers,
    IBaseRepo<Person> people,
    IBaseRepo<Phone> phones,
    IBaseRepo<AppleId> appleIds,
    IBaseRepo<Product> products,
    AppDbContext context,
    IPdfGenerator pdfGenerator,
    ILogger<TransactionsDataService> logger)
    : ITransactionsDataService
{
    /// <summary>Gets the structured logger for this transactions service.</summary>
    protected ILogger<TransactionsDataService> Logger { get; } = logger;

    /// <inheritdoc />
    public async Task<IReadOnlyList<TransactionListItemViewModel>> GetListAsync(
        string? direction,
        int take,
        bool ascending,
        string? sortBy = null,
        int? customerId = null,
        DateTime? fromDate = null,
        DateTime? toDate = null)
    {
        var query = await SelectListRowsAsync(direction);
        if (customerId is > 0)
            query = query.Where(transaction => transaction.CustomerId == customerId);
        if (fromDate.HasValue)
            query = query.Where(transaction => transaction.Date.Date >= fromDate.Value.Date);
        if (toDate.HasValue)
            query = query.Where(transaction => transaction.Date.Date <= toDate.Value.Date);

        var normalizedSortBy = sortBy?.Trim().ToLowerInvariant();
        var ordered = normalizedSortBy switch
        {
            "product" => ascending
                ? query.OrderBy(transaction => transaction.ProductLabel, StringComparer.OrdinalIgnoreCase)
                : query.OrderByDescending(transaction => transaction.ProductLabel, StringComparer.OrdinalIgnoreCase),
            "price" => ascending
                ? query.OrderBy(transaction => transaction.FinishedPrice)
                : query.OrderByDescending(transaction => transaction.FinishedPrice),
            "seller" => ascending
                ? query.OrderBy(transaction => transaction.SellerLabel, StringComparer.OrdinalIgnoreCase)
                : query.OrderByDescending(transaction => transaction.SellerLabel, StringComparer.OrdinalIgnoreCase),
            "customer" => ascending
                ? query.OrderBy(transaction => transaction.CustomerLabel, StringComparer.OrdinalIgnoreCase)
                : query.OrderByDescending(transaction => transaction.CustomerLabel, StringComparer.OrdinalIgnoreCase),
            _ => ascending
                ? query.OrderBy(transaction => transaction.Date)
                : query.OrderByDescending(transaction => transaction.Date),
        };

        return ordered
            .Take(Math.Clamp(take, 1, 500))
            .ToList();
    }

    /// <summary>Projects the transaction list rows honouring the optional direction filter.</summary>
    private async Task<IEnumerable<TransactionListItemViewModel>> SelectListRowsAsync(string? direction)
    {
        Expression<Func<Transaction, TransactionListItemViewModel>> selector = transaction => new TransactionListItemViewModel(
            transaction.Id,
            transaction.Date,
            transaction.Direction,
            transaction.ProductNavigation.AppleIdProfile != null
                ? ShopLabels.AppleIdProduct
                : transaction.ProductNavigation.ModelNavigation.ManufacturerNavigation.Name + " " + transaction.ProductNavigation.ModelNavigation.Name,
            transaction.FinishedPrice,
            transaction.Direction == TransactionDirection.Sell
                ? ShopLabels.ZoneMobile
                : transaction.SellerNavigation.PersonNavigation == null
                    ? "Shop"
                    : transaction.SellerNavigation.PersonNavigation.FirstName + " " + transaction.SellerNavigation.PersonNavigation.LastName,
            transaction.Direction == TransactionDirection.Buy
                ? ShopLabels.ZoneMobile
                : transaction.CustomerNavigation.PersonNavigation == null
                    ? "Shop"
                    : transaction.CustomerNavigation.PersonNavigation.FirstName + " " + transaction.CustomerNavigation.PersonNavigation.LastName)
        {
            CustomerId = transaction.CustomerId,
            HasAppleIdFactor = transaction.Direction == TransactionDirection.Sell
                && transaction.ProductNavigation.AppleIdProfile != null,
        };

        if (string.Equals(direction, "buy", StringComparison.OrdinalIgnoreCase))
            return await transactions.SelectAllAsync(t => t.Direction == TransactionDirection.Buy, selector);

        if (string.Equals(direction, "sell", StringComparison.OrdinalIgnoreCase))
            return await transactions.SelectAllAsync(t => t.Direction == TransactionDirection.Sell, selector);

        return await transactions.SelectAllAsync(selector);
    }

    /// <inheritdoc />
    public Task<TransactionDetailsViewModel?> GetDetailsAsync(int id)
        => transactions.SelectAsync(
            id,
            transaction => new TransactionDetailsViewModel(
                transaction.Date,
                transaction.Direction,
                transaction.FinishedPrice,
                transaction.ProductNavigation.ModelNavigation.ManufacturerNavigation.Name + " " + transaction.ProductNavigation.ModelNavigation.Name,
                transaction.Direction == TransactionDirection.Sell
                    ? ShopLabels.ZoneMobile
                    : transaction.SellerNavigation.PersonNavigation == null
                        ? "Shop"
                        : transaction.SellerNavigation.PersonNavigation.FirstName + " " + transaction.SellerNavigation.PersonNavigation.LastName,
                transaction.Direction == TransactionDirection.Buy
                    ? ShopLabels.ZoneMobile
                    : transaction.CustomerNavigation.PersonNavigation == null
                        ? "Shop"
                        : transaction.CustomerNavigation.PersonNavigation.FirstName + " " + transaction.CustomerNavigation.PersonNavigation.LastName,
                transaction.Direction == TransactionDirection.Sell
                    && transaction.ProductNavigation.AppleIdProfile != null));

    /// <inheritdoc />
    public async Task<byte[]?> GetTransactionFactorPdfAsync(int transactionId)
    {
        var details = await GetDetailsAsync(transactionId);
        if (details is null)
            return null;

        var rows = await WithSpecsAsync([details.ToFactorRow(transactionId)]);
        var model = new TransactionFactorViewModel(rows, DateTime.Now);
        return pdfGenerator.GenerateTransactionFactor(model);
    }

    /// <inheritdoc />
    public async Task<byte[]?> GetAppleIdFactorPdfAsync(int transactionId)
    {
        var model = await transactions.SelectAsync(
            transaction => transaction.Id == transactionId
                && transaction.Direction == TransactionDirection.Sell
                && transaction.ProductNavigation.AppleIdProfile != null,
            transaction => new AppleIdFactorViewModel(
                transaction.CustomerNavigation.PersonNavigation == null
                    ? "Shop"
                    : transaction.CustomerNavigation.PersonNavigation.FirstName + " " + transaction.CustomerNavigation.PersonNavigation.LastName,
                transaction.CustomerNavigation.PersonNavigation == null
                    ? null
                    : transaction.CustomerNavigation.PersonNavigation.PhoneNumber,
                transaction.Date,
                transaction.ProductNavigation.AppleIdProfile!.Email,
                transaction.ProductNavigation.AppleIdProfile.Password,
                transaction.ProductNavigation.AppleIdProfile.SecurityAnswer1,
                transaction.ProductNavigation.AppleIdProfile.SecurityAnswer2,
                transaction.ProductNavigation.AppleIdProfile.SecurityAnswer3,
                transaction.ProductNavigation.AppleIdProfile.Notes));

        if (model is null)
        {
            Logger.LogWarning("GetAppleIdFactorPdfAsync found no Apple ID sale for transaction {TransactionId}", transactionId);
            return null;
        }

        return pdfGenerator.GenerateAppleIdFactor(model);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PartyOptionViewModel>> GetSellersAsync()
        => (await sellers
            .SelectAllAsync(seller => new PartyOptionViewModel(
                seller.Id,
                seller.PersonNavigation.FirstName + " " + seller.PersonNavigation.LastName,
                seller.EntityType.ToString())))
            .OrderBy(row => row.Label)
            .ToList();

    /// <inheritdoc />
    public async Task<IReadOnlyList<PartyOptionViewModel>> GetCustomersAsync()
        => (await customers
            .SelectAllAsync(customer => new PartyOptionViewModel(
                customer.Id,
                customer.PersonNavigation.FirstName + " " + customer.PersonNavigation.LastName,
                customer.PersonNavigation.PhoneNumber)))
            .OrderBy(row => row.Label)
            .ToList();

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductListItemViewModel>> GetSelectableProductsAsync(TransactionDirection direction)
    {
        var requirePriced = direction == TransactionDirection.Sell;

        var phoneRows = await phones.SelectAllAsync(
            phone => phone.ProductNavigation.Transactions.All(transaction => transaction.Direction != direction)
                && (!requirePriced || phone.ProductNavigation.Price != null),
            phone => new ProductListItemViewModel(
                phone.Id,
                phone.ProductId,
                "Phone",
                phone.ProductNavigation.ModelNavigation.ManufacturerNavigation.Name + " " + phone.ProductNavigation.ModelNavigation.Name,
                "IMEI: " + phone.IMEI1,
                (phone.ProductNavigation.ColorNavigation == null ? null : phone.ProductNavigation.ColorNavigation.Name),
                phone.ProductNavigation.Transactions.Any(t => t.Direction == TransactionDirection.Sell),
                phone.ProductNavigation.SecondHandProfile != null)
            {
                PartNumberLabel = phone.PartNumberNavigation == null ? "N/A" : phone.PartNumberNavigation.Code,
                SuggestedPrice = phone.ProductNavigation.Price,
                ManufacturerId = phone.ProductNavigation.ModelNavigation.ManufacturerId,
                ManufacturerName = phone.ProductNavigation.ModelNavigation.ManufacturerNavigation.Name,
                ModelId = phone.ProductNavigation.ModelId,
                ModelName = phone.ProductNavigation.ModelNavigation.Name,
            });

        var glassRows = await products.SelectAllAsync(
            product => product.GlassProfile != null
                && product.Transactions.All(transaction => transaction.Direction != direction)
                && (!requirePriced || product.Price != null),
            product => new ProductListItemViewModel(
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
            });

        var tabletRows = await products.SelectAllAsync(product => product.TabletProfile != null && product.Transactions.All(transaction => transaction.Direction != direction) && (!requirePriced || product.Price != null), product => new ProductListItemViewModel(product.Id, product.Id, "Tablet", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price, ManufacturerId = product.ModelNavigation.ManufacturerId, ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name, ModelId = product.ModelId, ModelName = product.ModelNavigation.Name });
        var smartWatchRows = await products.SelectAllAsync(product => product.SmartWatchProfile != null && product.Transactions.All(transaction => transaction.Direction != direction) && (!requirePriced || product.Price != null), product => new ProductListItemViewModel(product.Id, product.Id, "Smart Watch", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price, ManufacturerId = product.ModelNavigation.ManufacturerId, ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name, ModelId = product.ModelId, ModelName = product.ModelNavigation.Name });
        var laptopRows = await products.SelectAllAsync(product => product.LaptopProfile != null && product.Transactions.All(transaction => transaction.Direction != direction) && (!requirePriced || product.Price != null), product => new ProductListItemViewModel(product.Id, product.Id, "Laptop", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price, ManufacturerId = product.ModelNavigation.ManufacturerId, ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name, ModelId = product.ModelId, ModelName = product.ModelNavigation.Name });
        var cableRows = await products.SelectAllAsync(product => product.CableProfile != null && product.Transactions.All(transaction => transaction.Direction != direction) && (!requirePriced || product.Price != null), product => new ProductListItemViewModel(product.Id, product.Id, "Cable", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price, ManufacturerId = product.ModelNavigation.ManufacturerId, ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name, ModelId = product.ModelId, ModelName = product.ModelNavigation.Name });
        var chargerRows = await products.SelectAllAsync(product => product.ChargerProfile != null && product.Transactions.All(transaction => transaction.Direction != direction) && (!requirePriced || product.Price != null), product => new ProductListItemViewModel(product.Id, product.Id, "Charger", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price, ManufacturerId = product.ModelNavigation.ManufacturerId, ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name, ModelId = product.ModelId, ModelName = product.ModelNavigation.Name });
        var powerBankRows = await products.SelectAllAsync(product => product.PowerBankProfile != null && product.Transactions.All(transaction => transaction.Direction != direction) && (!requirePriced || product.Price != null), product => new ProductListItemViewModel(product.Id, product.Id, "Power Bank", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price, ManufacturerId = product.ModelNavigation.ManufacturerId, ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name, ModelId = product.ModelId, ModelName = product.ModelNavigation.Name });
        var portableStorageRows = await products.SelectAllAsync(product => product.PortableStorageProfile != null && product.Transactions.All(transaction => transaction.Direction != direction) && (!requirePriced || product.Price != null), product => new ProductListItemViewModel(product.Id, product.Id, "Portable Storage", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price, ManufacturerId = product.ModelNavigation.ManufacturerId, ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name, ModelId = product.ModelId, ModelName = product.ModelNavigation.Name });
        var headphoneRows = await products.SelectAllAsync(product => product.HeadphoneProfile != null && product.Transactions.All(transaction => transaction.Direction != direction) && (!requirePriced || product.Price != null), product => new ProductListItemViewModel(product.Id, product.Id, "Headphone", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, product.ColorNavigation == null ? null : product.ColorNavigation.Name, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price, ManufacturerId = product.ModelNavigation.ManufacturerId, ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name, ModelId = product.ModelId, ModelName = product.ModelNavigation.Name });
        var caseRows = await products.SelectAllAsync(product => product.CaseProfile != null && product.Transactions.All(transaction => transaction.Direction != direction) && (!requirePriced || product.Price != null), product => new ProductListItemViewModel(product.Id, product.Id, "Case", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price, ManufacturerId = product.ModelNavigation.ManufacturerId, ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name, ModelId = product.ModelId, ModelName = product.ModelNavigation.Name });
        var cameraLensProtectorRows = await products.SelectAllAsync(product => product.CameraLensProtectorProfile != null && product.Transactions.All(transaction => transaction.Direction != direction) && (!requirePriced || product.Price != null), product => new ProductListItemViewModel(product.Id, product.Id, "Camera Lens Protector", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null) { SuggestedPrice = product.Price, ManufacturerId = product.ModelNavigation.ManufacturerId, ManufacturerName = product.ModelNavigation.ManufacturerNavigation.Name, ModelId = product.ModelId, ModelName = product.ModelNavigation.Name });

        var appleIdRows = await appleIds.SelectAllAsync(
            appleId => appleId.ProductNavigation.Transactions.All(transaction => transaction.Direction != direction)
                && (!requirePriced || appleId.ProductNavigation.Price != null),
            appleId => new ProductListItemViewModel(
                appleId.Id,
                appleId.ProductId,
                "Apple ID",
                string.Empty,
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
            });

        return phoneRows
            .Concat(glassRows)
            .Concat(appleIdRows)
            .Concat(tabletRows)
            .Concat(smartWatchRows)
            .Concat(laptopRows)
            .Concat(cableRows)
            .Concat(chargerRows)
            .Concat(powerBankRows)
            .Concat(portableStorageRows)
            .Concat(headphoneRows)
            .Concat(caseRows)
            .Concat(cameraLensProtectorRows)
            .OrderBy(row => row.Name)
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductListItemViewModel>> SearchSelectableProductsAsync(
        TransactionDirection direction,
        string? q,
        int take = 25,
        string? type = null,
        int? manufacturerId = null,
        int? modelId = null)
    {
        var normalizedQuery = q?.Trim();
        var limit = Math.Clamp(take, 1, 500);
        var selectable = await GetSelectableProductsAsync(direction);
        var filtered = selectable.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(type))
            filtered = filtered.Where(row => string.Equals(row.Type, type.Trim(), StringComparison.OrdinalIgnoreCase));
        if (manufacturerId is > 0)
            filtered = filtered.Where(row => row.ManufacturerId == manufacturerId);
        if (modelId is > 0)
            filtered = filtered.Where(row => row.ModelId == modelId);

        if (string.IsNullOrEmpty(normalizedQuery))
            return filtered.Take(limit).ToList();

        return filtered
            .Where(row =>
                Contains(row.Name, normalizedQuery) ||
                Contains(row.Type, normalizedQuery) ||
                Contains(row.Identifier, normalizedQuery) ||
                Contains(row.Color, normalizedQuery) ||
                Contains(row.PartNumberLabel, normalizedQuery))
            .Take(limit)
            .ToList();
    }

    private static bool Contains(string? value, string query) =>
        !string.IsNullOrEmpty(value) &&
        value.Contains(query, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public async Task<ServiceResult> RecordSellAsync(SellInputModel input)
    {
        if (!input.Price.HasValue)
        {
            Logger.LogWarning("RecordSell rejected: missing price");
            return new ServiceResult(false, "Finished price is required.", nameof(SellInputModel.Price), null);
        }

        if (input.Price.Value < 0 || input.Price.Value > MoneyLimits.MaxRials)
        {
            Logger.LogWarning("RecordSell rejected: invalid price {Price}", input.Price);
            return new ServiceResult(false, input.Price.Value > MoneyLimits.MaxRials ? "The price is too large." : "The sale could not be recorded. Check the product and price.", nameof(SellInputModel.Price), null);
        }

        // A sale dated after today is always a data-entry mistake, and the Reports page can never
        // surface it (every preset ends at today), so the sale would silently disappear.
        if (input.Date is { } saleDate && saleDate.Date > DateTime.Today)
        {
            Logger.LogWarning("RecordSell rejected: sale date {Date} is in the future", saleDate);
            return new ServiceResult(false, "The sale date cannot be in the future.", nameof(SellInputModel.Date), null);
        }

        var product = await products.FindAsync(input.ProductId);
        if (product is null)
        {
            Logger.LogWarning("RecordSell rejected: product Id={ProductId} was not found", input.ProductId);
            return new ServiceResult(false, "Selected product was not found.", nameof(SellInputModel.ProductId), null);
        }

        if (!product.Price.HasValue)
        {
            Logger.LogWarning("RecordSell rejected: product Id={ProductId} has no finished price", input.ProductId);
            return new ServiceResult(false, "This product has no price yet. Edit the product to set a finished price before selling.", nameof(SellInputModel.ProductId), null);
        }

        var alreadySold = (await transactions.FindAllAsync(transaction => transaction.ProductId == input.ProductId))
            .Any(transaction => transaction.Direction == TransactionDirection.Sell);

        if (alreadySold)
        {
            Logger.LogWarning(
                "RecordSell rejected: product Id={ProductId} already sold",
                input.ProductId);
            return new ServiceResult(false, "The sale could not be recorded. Check the product and price.", null, null);
        }

        var shop = await ShopPartyResolver.ResolveAsync(people, sellers, customers);
        if (shop.Error is not null)
        {
            Logger.LogWarning("RecordSell rejected: {Error}", shop.Error);
            return new ServiceResult(false, shop.Error, null, null);
        }

        var transaction = new Transaction
        {
            ProductId = input.ProductId,
            SellerId = shop.SellerId,
            CustomerId = input.CustomerId,
            FinishedPrice = input.Price.Value,
            Date = input.Date ?? DateTime.Now,
            Direction = TransactionDirection.Sell
        };

        if (await transactions.AddAsync(transaction) <= 0)
        {
            Logger.LogWarning("Failed to record Sell: ProductId={ProductId}", input.ProductId);
            return new ServiceResult(false, "The sale could not be recorded. Check the product and price.", null, null);
        }

        Logger.LogInformation(
            "Recorded Sell: ProductId={ProductId}, CustomerId={CustomerId}, Price={Price}",
            input.ProductId, input.CustomerId, input.Price);
        return new ServiceResult(true, null, null, transaction.Id);
    }

    /// <inheritdoc />
    public Task<InvoiceViewModel?> GetInvoiceAsync(int transactionId)
        => Task.FromResult(BuildInvoice(transactionId));

    /// <inheritdoc />
    public Task<byte[]> GenerateInvoicePdfAsync(int transactionId)
        => Task.FromResult(pdfGenerator.Generate(BuildInvoice(transactionId)
            ?? throw new KeyNotFoundException($"Transaction {transactionId} was not found.")));

    /// <summary>Assembles the invoice model for a transaction, or <c>null</c> when it does not exist.</summary>
    private InvoiceViewModel? BuildInvoice(int transactionId)
    {
        var transaction = LoadInvoiceGraph(transactionId);
        if (transaction is null)
            return null;

        var product = transaction.ProductNavigation;
        var buyer = transaction.CustomerNavigation.PersonNavigation;
        var seller = transaction.SellerNavigation.PersonNavigation;
        var extras = GetProductExtras(product).ToList();
        var guarantee = product.GuaranteeProfile?.GetInvoiceExtras() ?? [];
        var productInformation = $"{product.ModelNavigation.ManufacturerNavigation.Name} {product.ModelNavigation.Name}";

        return transaction.Direction == TransactionDirection.Sell
            ? new InvoiceViewModel(
                buyer.FirstName + " " + buyer.LastName,
                transaction.CustomerNavigation.NationalId,
                buyer.PhoneNumber,
                null,
                null,
                transaction.Date,
                transaction.FinishedPrice,
                1,
                productInformation,
                extras,
                guarantee,
                product.PhoneProfile?.OwnershipTransferred,
                product.PhoneProfile?.Notes)
            : new InvoiceViewModel(
                null,
                null,
                null,
                seller.FirstName + " " + seller.LastName,
                seller.PhoneNumber,
                transaction.Date,
                transaction.FinishedPrice,
                1,
                productInformation,
                extras,
                guarantee,
                null,
                null);
    }

    /// <inheritdoc />
    public async Task<FactorPdfResult> GenerateListFactorPdfAsync(
        string? direction,
        int take,
        bool ascending,
        IReadOnlyList<int> selectedIds,
        string? sortBy = null,
        int? customerId = null,
        DateTime? fromDate = null,
        DateTime? toDate = null)
    {
        // The factor always works from one list snapshot - the same read the list page shows.
        var snapshot = await GetListAsync(direction, take, ascending, sortBy, customerId, fromDate, toDate);

        IReadOnlyList<TransactionFactorRowViewModel> rows;

        if (selectedIds is null || selectedIds.Count == 0)
        {
            if (snapshot.Count == 0)
            {
                Logger.LogWarning("GenerateListFactorPdfAsync rejected: no transactions match the current filters");
                return new FactorPdfResult(false, null, "No transactions match the current filters.");
            }

            rows = snapshot.Select(transaction => transaction.ToFactorRow()).ToList();
        }
        else
        {
            if (selectedIds.Any(id => id <= 0))
            {
                Logger.LogWarning("GenerateListFactorPdfAsync rejected: non-positive selected identifier");
                return new FactorPdfResult(false, null, "Selected transaction identifiers must be positive numbers.");
            }

            var requested = selectedIds.Distinct().ToList();
            var lookup = snapshot.ToDictionary(transaction => transaction.Id);

            var resolved = new List<TransactionFactorRowViewModel>(requested.Count);
            var missing = new List<int>();
            foreach (var id in requested)
            {
                if (lookup.TryGetValue(id, out var transaction))
                {
                    resolved.Add(transaction.ToFactorRow());
                    continue;
                }

                // Identifiers absent from the snapshot are reported rather than fetched individually,
                // preserving the single-snapshot guarantee and never producing a partial factor.
                missing.Add(id);
            }

            if (missing.Count > 0)
            {
                Logger.LogWarning(
                    "GenerateListFactorPdfAsync rejected: missing transaction ids {Missing}",
                    string.Join(",", missing));
                return new FactorPdfResult(
                    false,
                    null,
                    $"These selected transactions no longer exist: {string.Join(", ", missing)}.");
            }

            rows = resolved;
        }

        var model = new TransactionFactorViewModel(await WithSpecsAsync(rows), DateTime.Now);
        return new FactorPdfResult(true, pdfGenerator.GenerateTransactionFactor(model), null);
    }

    /// <summary>
    /// Loads the invoice navigation graph for a transaction. Uses <see cref="AppDbContext"/> directly
    /// because the invoice shape needs eager <c>Include</c> chains that <see cref="IBaseRepo{T}"/> does not expose.
    /// </summary>
    private Transaction? LoadInvoiceGraph(int transactionId)
        => IncludeProductGraph(context.Transactions
                .Include(t => t.SellerNavigation).ThenInclude(s => s.PersonNavigation)
                .Include(t => t.CustomerNavigation).ThenInclude(c => c.PersonNavigation))
            .FirstOrDefault(t => t.Id == transactionId);

    /// <summary>Eagerly loads everything a product's invoice text and spec identity need.</summary>
    private static IQueryable<Transaction> IncludeProductGraph(IQueryable<Transaction> query) => query
        .Include(t => t.ProductNavigation).ThenInclude(p => p.ModelNavigation).ThenInclude(m => m.ManufacturerNavigation)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.ModelNavigation).ThenInclude(m => m.CategoryNavigation)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.ColorNavigation)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.DeviceSpecProfile).ThenInclude(d => d!.StorageCapacityNavigation)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.PhoneProfile)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.AppleIdProfile)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.SecondHandProfile)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.GuaranteeProfile)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.LaptopProfile).ThenInclude(laptop => laptop!.CpuNavigation)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.LaptopProfile).ThenInclude(laptop => laptop!.GpuNavigation)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.CableProfile)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.CableProfile).ThenInclude(cable => cable!.Connector1Navigation)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.CableProfile).ThenInclude(cable => cable!.Connector2Navigation)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.ChargerProfile)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.PowerBankProfile)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.PortableStorageProfile)
        .Include(t => t.ProductNavigation)
            .ThenInclude(p => p.PortableStorageProfile)
            .ThenInclude(s => s!.StorageCapacityNavigation)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.HeadphoneProfile)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.HeadphoneProfile).ThenInclude(headphone => headphone!.ConnectorNavigation)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.CaseProfile).ThenInclude(c => c!.ModelFits)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.GlassProfile).ThenInclude(g => g!.ModelFits)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.CameraLensProtectorProfile).ThenInclude(p => p!.ModelFits)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.TabletProfile)
        .Include(t => t.ProductNavigation).ThenInclude(p => p.SmartWatchProfile)
        .AsSplitQuery();

    /// <summary>
    /// Fills each factor row with its product's spec key and label, using one query for all rows.
    /// A row whose transaction is not found keeps empty spec values.
    /// </summary>
    private async Task<IReadOnlyList<TransactionFactorRowViewModel>> WithSpecsAsync(
        IReadOnlyList<TransactionFactorRowViewModel> rows)
    {
        var ids = rows.Select(row => row.TransactionId).Distinct().ToList();
        var transactionsWithSpecs = await IncludeProductGraph(context.Transactions.Where(t => ids.Contains(t.Id)))
            .ToListAsync();

        var specs = transactionsWithSpecs.ToDictionary(
            t => t.Id,
            t => (Key: t.ProductNavigation.ToSpecKey(), Label: t.ProductNavigation.ToSpecLabel()));

        return rows
            .Select(row => specs.TryGetValue(row.TransactionId, out var spec)
                ? row with { SpecKey = spec.Key, SpecLabel = spec.Label }
                : row)
            .ToList();
    }

    private static IEnumerable<(string Label, string Value)> GetProductExtras(Product product)
    {
        if (product.PhoneProfile is not null)
            return product.PhoneProfile.GetInvoiceExtras();
        if (product.AppleIdProfile is not null)
            return product.AppleIdProfile.GetInvoiceExtras();
        if (product.SecondHandProfile is not null)
            return product.SecondHandProfile.GetInvoiceExtras();
        if (product.LaptopProfile is not null)
            return product.LaptopProfile.GetInvoiceExtras();
        if (product.CableProfile is not null)
            return product.CableProfile.GetInvoiceExtras();
        if (product.ChargerProfile is not null)
            return product.ChargerProfile.GetInvoiceExtras();
        if (product.PowerBankProfile is not null)
            return product.PowerBankProfile.GetInvoiceExtras();
        if (product.PortableStorageProfile is not null)
            return product.PortableStorageProfile.GetInvoiceExtras();
        if (product.HeadphoneProfile is not null)
            return product.HeadphoneProfile.GetInvoiceExtras();
        if (product.CaseProfile is not null)
            return product.CaseProfile.GetInvoiceExtras();
        if (product.GlassProfile is not null)
            return product.GlassProfile.GetInvoiceExtras();
        if (product.CameraLensProtectorProfile is not null)
            return product.CameraLensProtectorProfile.GetInvoiceExtras();
        if (product.TabletProfile is not null)
            return product.TabletProfile.GetInvoiceExtras();
        if (product.SmartWatchProfile is not null)
            return product.SmartWatchProfile.GetInvoiceExtras();
        return [];
    }
}
