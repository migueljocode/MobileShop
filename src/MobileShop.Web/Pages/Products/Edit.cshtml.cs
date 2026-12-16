namespace MobileShop.Web.Pages.Products;

public class EditModel(
    IProductsDataService dataService) : PageModel
{
    [BindProperty] public EditProductInputModel Product { get; set; } = new();
    public IReadOnlyList<DropdownOptionViewModel> Colors { get; private set; } = [];
    public IReadOnlyList<DropdownOptionViewModel> PartNumbers { get; private set; } = [];
    public IReadOnlyList<string> Corporations { get; private set; } = [];
    public IReadOnlyList<DropdownOptionViewModel> Connectors { get; private set; } = [];
    public IReadOnlyList<DropdownOptionViewModel> CompatibleModelOptions { get; private set; } = [];
    public IReadOnlyList<DropdownOptionViewModel> Manufacturers { get; private set; } = [];
    public IReadOnlyList<DropdownOptionViewModel> SelectedGlassFits { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(int id, string? type = null)
    {
        var product = await dataService.GetProductForEditAsync(id);
        if (product is null) return NotFound();

        // Use actual type from product; type param is optional for routing only
        var actualType = GetProductType(product);
        
        // If type provided, validate it matches (with normalization)
        if (!string.IsNullOrEmpty(type))
        {
            var normalizedType = NormalizeType(type);
            var normalizedActualType = NormalizeType(actualType);
            if (!string.Equals(normalizedType, normalizedActualType, StringComparison.OrdinalIgnoreCase))
            {
                // Don't 404 - just use actual type, the ID is the real identifier
                // This handles URL type mismatches gracefully
            }
        }

        Product = MapToEditModel(product, actualType);
        await PopulateDropdownsAsync(actualType);
        return Page();
    }

    private static string NormalizeType(string type)
        => type.Replace(" ", "").Replace("-", "").ToLowerInvariant();

    public async Task<IActionResult> OnGetPartNumbersAsync(int modelId)
    {
        if (modelId <= 0)
            return new JsonResult(Array.Empty<object>());

        var options = await dataService.GetPartNumbersAsync(modelId);
        return new JsonResult(options.Select(o => new { o.Id, o.Name }));
    }

    public async Task<IActionResult> OnGetModelsAsync(int manufacturerId)
    {
        var options = manufacturerId > 0 ? await dataService.GetModelsAsync(manufacturerId, "Phone") : [];
        return new JsonResult(options.Select(option => new { option.Id, option.Name }));
    }

    public async Task<IActionResult> OnPostCreateManufacturerAsync(string name)
    {
        var result = await dataService.CreateManufacturerAsync(name);
        if (!result.Succeeded)
            return new JsonResult(new { error = result.Error! }) { StatusCode = result.StatusCode };
        return new JsonResult(new { result.Option!.Id, result.Option.Name });
    }

    public async Task<IActionResult> OnPostCreateModelAsync(int manufacturerId, string name)
    {
        var result = await dataService.CreateModelAsync(manufacturerId, name);
        if (!result.Succeeded)
            return new JsonResult(new { error = result.Error! }) { StatusCode = result.StatusCode };
        return new JsonResult(new { result.Option!.Id, result.Option.Name });
    }

    public async Task<IActionResult> OnPostAsync()
    {
        // Empty optional IMEI fields bind as "" and would fail a strict 15-digit regex.
        if (string.IsNullOrWhiteSpace(Product.IMEI1))
            Product.IMEI1 = null;
        if (string.IsNullOrWhiteSpace(Product.IMEI2))
            Product.IMEI2 = null;
        ModelState.Remove("Product.IMEI1");
        ModelState.Remove("Product.IMEI2");
        if (string.Equals(Product.Type, "Phone", StringComparison.OrdinalIgnoreCase))
        {
            if (Product.IMEI1 is null || Product.IMEI1.Length != 15)
                ModelState.AddModelError("Product.IMEI1", "IMEI must be exactly 15 digits.");
            if (Product.IMEI2 is not null && Product.IMEI2.Length != 15)
                ModelState.AddModelError("Product.IMEI2", "IMEI must be exactly 15 digits.");
        }

        if (Product.ProductId > 0)
        {
            var existingProduct = await dataService.GetProductForEditAsync(Product.ProductId);
            if (existingProduct is null) return NotFound();

            if (existingProduct.CableProfile is not null)
            {
                if (Product.Connector1Id is null)
                    ModelState.AddModelError("Product.Connector1Id", "Select a valid connector for Connector 1.");
                if (Product.Connector2Id is null)
                    ModelState.AddModelError("Product.Connector2Id", "Select a valid connector for Connector 2.");
            }
        }

        if (!ModelState.IsValid)
        {
            await PopulateDropdownsAsync(Product.Type);
            return Page();
        }

        var result = await dataService.UpdateProductAsync(Product);
        if (!result.Succeeded)
        {
            if (result.ErrorField is not null)
                ModelState.AddModelError(result.ErrorField, result.Message!);
            else
                ModelState.AddModelError(string.Empty, result.Message!);
            await PopulateDropdownsAsync(Product.Type);
            return Page();
        }

        TempData["SuccessMessage"] = result.Changed == false ? "No changes were made." : "Product updated successfully.";
        return RedirectToPage("/Products/Details", new { id = Product.ProductId, type = Product.Type });
    }

    private async Task PopulateDropdownsAsync(string type)
    {
        Connectors = await dataService.GetConnectorsAsync();

        if (type == "Phone" || type == "Tablet" || type == "Smart Watch" || type == "Laptop" || type == "Headphone")
        {
            Colors = await dataService.GetColorsAsync();
        }

        if (type == "Phone" && Product.ModelId > 0)
        {
            PartNumbers = await dataService.GetPartNumbersAsync(Product.ModelId);
        }

        if (type == "Phone" || type == "Tablet" || type == "Smart Watch" || type == "Laptop" || type == "Headphone")
        {
            Corporations = await dataService.GetGuaranteeCorporationsAsync();
        }

        if (type is "Case" or "Glass" or "Camera Lens Protector")
        {
            Manufacturers = await dataService.GetManufacturersAsync();
            var modelOptions = new List<DropdownOptionViewModel>();
            var glassFitLabels = new Dictionary<int, string>();
            foreach (var manufacturer in Manufacturers)
            {
                var models = await dataService.GetModelsAsync(manufacturer.Id);
                modelOptions.AddRange(models);
                foreach (var model in models)
                    glassFitLabels[model.Id] = $"{manufacturer.Name} {model.Name}";
            }
            CompatibleModelOptions = modelOptions.OrderBy(option => option.Name).ToList().AsReadOnly();
            if (type is "Glass" or "Camera Lens Protector")
            {
                SelectedGlassFits = Product.CompatibleModels
                    .Distinct()
                    .Where(glassFitLabels.ContainsKey)
                    .Select(id => new DropdownOptionViewModel(id, glassFitLabels[id]))
                    .ToList()
                    .AsReadOnly();
            }
        }
    }

    private static EditProductInputModel MapToEditModel(Product product, string type)
    {
        var latestBuy = product.Transactions
            .Where(transaction => !transaction.IsDeleted && transaction.Direction == TransactionDirection.Buy)
            .OrderByDescending(transaction => transaction.Date)
            .ThenByDescending(transaction => transaction.Id)
            .FirstOrDefault();
        var paidPrice = latestBuy?.FinishedPrice;
        var finishedPrice = product.Price;
        long? profitAmount = paidPrice.HasValue && finishedPrice.HasValue && finishedPrice.Value >= paidPrice.Value
            ? finishedPrice.Value - paidPrice.Value
            : null;
        decimal? profitPercent = profitAmount is > 0 && paidPrice is > 0
            ? Math.Round((decimal)profitAmount.Value / paidPrice.Value * 100m, 2)
            : null;

        return new EditProductInputModel
        {
            ProductId = product.Id,
            Type = type,
            Manufacturer = product.ModelNavigation.ManufacturerNavigation.Name,
            Model = product.ModelNavigation.Name,
            Identifier = product.Barcode,
            Color = product.ColorNavigation?.Name,
            ColorId = product.ColorId ?? 0,
            PaidPrice = paidPrice,
            FinishedPrice = finishedPrice,
            HasBuyTransaction = latestBuy is not null,
            ProfitPercent = profitPercent,
            ProfitAmount = profitAmount,
            IsSecondHand = product.SecondHandProfile != null,
            GuaranteeCorporation = product.GuaranteeProfile?.Corporation,
            GuaranteeExpiry = product.GuaranteeProfile?.ExpirationDate,
            GuaranteeNotes = product.GuaranteeProfile?.Notes,
            Notes = GetProfileNotes(product, type),
            // Phone-specific
            IMEI1 = product.PhoneProfile?.IMEI1,
            IMEI2 = product.PhoneProfile?.IMEI2,
            PartNumberId = product.PhoneProfile?.PartNumberId,
            ModelId = product.ModelId,
            SupportsDualSim = product.PhoneProfile?.SupportsDualSim ?? false,
            SupportsEsim = product.PhoneProfile?.SupportsEsim ?? false,
            // Laptop-specific
            Cpu = product.LaptopProfile?.CpuNavigation?.Name,
            Gpu = product.LaptopProfile?.GpuNavigation?.Name,
            DisplaySize = product.LaptopProfile?.DisplaySize,
            // Apple ID-specific
            AppleIdPassword = product.AppleIdProfile?.Password,
            SecurityAnswer1 = product.AppleIdProfile?.SecurityAnswer1,
            SecurityAnswer2 = product.AppleIdProfile?.SecurityAnswer2,
            SecurityAnswer3 = product.AppleIdProfile?.SecurityAnswer3,
            // Cable-specific
            Connector1Id = product.CableProfile?.Connector1Id,
            Connector2Id = product.CableProfile?.Connector2Id,
            CableLength = product.CableProfile?.Length,
            // Charger-specific
            Wattage = product.ChargerProfile?.Wattage,
            Pd = product.ChargerProfile?.Pd,
            PortCount = product.ChargerProfile?.PortCount ?? product.PowerBankProfile?.PortCount,
            // Power Bank-specific
            CapacityMah = product.PowerBankProfile?.CapacityMah,
            MaxWattage = product.PowerBankProfile?.MaxWattage,
            PortTypes = product.PowerBankProfile?.Ports?.OrderBy(p => p.PortNumber).Select(p => p.ConnectorId).ToList() ?? [],
            // Portable Storage-specific
            StorageKind = product.PortableStorageProfile?.Kind,
            StorageCapacityId = product.PortableStorageProfile?.StorageCapacityId,
            StorageCapacityLabel = product.PortableStorageProfile?.StorageCapacityNavigation?.Gb + " GB",
            Speed = product.PortableStorageProfile?.Speed,
            // Headphone-specific
            HeadphoneKind = product.HeadphoneProfile?.Kind,
            HeadphoneConnection = product.HeadphoneProfile?.Connection,
            HeadphoneNoiseCancelling = product.HeadphoneProfile?.NoiseCancelling,
            HeadphoneConnectorId = product.HeadphoneProfile?.ConnectorId,
            HeadphoneHasMicrophone = product.HeadphoneProfile?.HasMicrophone,
            // Case/Glass-specific
            CompatibleModels = product.CaseProfile?.ModelFits?.Where(f => !f.IsDeleted).Select(f => f.ModelId).ToList() ??
                               product.GlassProfile?.ModelFits?.Where(f => !f.IsDeleted).Select(f => f.ModelId).ToList() ??
                               product.CameraLensProtectorProfile?.ModelFits?.Where(f => !f.IsDeleted).Select(f => f.ModelId).ToList() ?? [],
            TestPeriodDays = product.SecondHandProfile?.TestPeriodDays,
            UsedDurationDays = product.SecondHandProfile?.UsedDurationDays,
            SecondHandNotes = product.SecondHandProfile?.Notes
        };
    }

    private static string GetProductType(Product product)
    {
        if (product.PhoneProfile != null) return "Phone";
        if (product.AppleIdProfile != null) return "Apple ID";
        if (product.TabletProfile != null) return "Tablet";
        if (product.SmartWatchProfile != null) return "Smart Watch";
        if (product.LaptopProfile != null) return "Laptop";
        if (product.CableProfile != null) return "Cable";
        if (product.ChargerProfile != null) return "Charger";
        if (product.PowerBankProfile != null) return "Power Bank";
        if (product.PortableStorageProfile != null) return "Portable Storage";
        if (product.HeadphoneProfile != null) return "Headphone";
        if (product.CaseProfile != null) return "Case";
        if (product.GlassProfile != null) return "Glass";
        if (product.CameraLensProtectorProfile != null) return "Camera Lens Protector";
        return "Unknown";
    }

    private static string? GetProfileNotes(Product product, string type)
    {
        return type switch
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
            _ => null
        };
    }
}
