namespace MobileShop.Web.Pages.Products;

public class BulkEditModel(
    IProductsDataService dataService) : PageModel
{
    [BindProperty]
    public BulkEditProductsInputModel Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? Type { get; set; }

    [BindProperty(SupportsGet = true)]
    public int? PartNumberId { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Availability { get; set; }

    [BindProperty(SupportsGet = true)]
    public int? ManufacturerId { get; set; }

    [BindProperty(SupportsGet = true)]
    public int? ModelId { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? SortBy { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? SortDirection { get; set; }

    public BulkEditProductContextViewModel BulkContext { get; private set; } = new();
    public string? LoadError { get; private set; }
    public decimal? ProfitPercent { get; private set; }
    public long? ProfitAmount { get; private set; }

    public IReadOnlyList<DropdownOptionViewModel> Colors { get; private set; } = [];
    public IReadOnlyList<DropdownOptionViewModel> PartNumbers { get; private set; } = [];
    public IReadOnlyList<string> Corporations { get; private set; } = [];
    public IReadOnlyList<DropdownOptionViewModel> Connectors { get; private set; } = [];
    public IReadOnlyList<DropdownOptionViewModel> StorageCapacities { get; private set; } = [];
    public IReadOnlyList<DropdownOptionViewModel> Cpus { get; private set; } = [];
    public IReadOnlyList<DropdownOptionViewModel> Gpus { get; private set; } = [];
    public IReadOnlyList<DropdownOptionViewModel> CompatibleModelOptions { get; private set; } = [];
    public IReadOnlyList<DropdownOptionViewModel> Manufacturers { get; private set; } = [];
    public IReadOnlyList<DropdownOptionViewModel> SelectedGlassFits { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(int[]? ids = null)
    {
        var selectedIds = ids ?? [];
        BulkContext = await dataService.GetProductsForBulkEditAsync(selectedIds);
        if (!BulkContext.Succeeded)
        {
            LoadError = BulkContext.ErrorMessage ?? "Select products of the same type to edit them in bulk.";
            return Page();
        }

        Input = MapFromContext(BulkContext);
        ComputeProfitHelpers(Input.PaidPrice, Input.FinishedPrice);
        await PopulateDropdownsAsync(BulkContext, Input.CompatibleModels);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        BulkContext = await dataService.GetProductsForBulkEditAsync(Input.ProductIds ?? []);
        if (!BulkContext.Succeeded)
        {
            LoadError = BulkContext.ErrorMessage ?? "Select products of the same type to edit them in bulk.";
            return Page();
        }

        ComputeProfitHelpers(Input.PaidPrice, Input.FinishedPrice);

        if (!ModelState.IsValid)
        {
            await PopulateDropdownsAsync(BulkContext, Input.CompatibleModels);
            return Page();
        }

        var result = await dataService.BulkUpdateProductsAsync(Input);
        if (!result.Succeeded)
        {
            if (!string.IsNullOrWhiteSpace(result.ErrorField))
            {
                var fieldKey = result.ErrorField.StartsWith("Input.", StringComparison.Ordinal)
                    ? result.ErrorField
                    : $"Input.{result.ErrorField}";
                ModelState.AddModelError(fieldKey, result.Message ?? "Could not save bulk changes.");
            }
            else
            {
                ModelState.AddModelError(string.Empty, result.Message ?? "Could not save bulk changes.");
            }

            await PopulateDropdownsAsync(BulkContext, Input.CompatibleModels);
            return Page();
        }

        TempData["SuccessMessage"] = result.Changed == false
            ? "No changes were made."
            : result.Message ?? $"Updated {BulkContext.ProductIds.Count} products successfully.";

        return RedirectToPage("/Products/Index", BuildReturnRouteValues());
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

    public Dictionary<string, string?> BuildReturnRouteDictionary()
    {
        var normalizedType = string.IsNullOrWhiteSpace(Type) ? "all" : Type.Trim().ToLowerInvariant();
        var normalizedAvailability = Availability?.Trim().ToLowerInvariant();
        var routeAvailability = normalizedAvailability is "available" or "sold" ? normalizedAvailability : null;
        var normalizedSortBy = SortBy?.Trim().ToLowerInvariant() switch
        {
            "type" => "type",
            "identifier" => "identifier",
            "color" => "color",
            "status" => "status",
            "name" => "name",
            _ => "name",
        };
        var normalizedSortDirection = SortDirection?.Trim().Equals("desc", StringComparison.OrdinalIgnoreCase) == true
            ? "desc"
            : "asc";

        return new Dictionary<string, string?>
        {
            ["type"] = normalizedType,
            ["partNumberId"] = PartNumberId is > 0 ? PartNumberId.Value.ToString(CultureInfo.InvariantCulture) : null,
            ["availability"] = routeAvailability,
            ["manufacturerId"] = ManufacturerId is > 0 ? ManufacturerId.Value.ToString(CultureInfo.InvariantCulture) : null,
            ["modelId"] = ModelId is > 0 ? ModelId.Value.ToString(CultureInfo.InvariantCulture) : null,
            ["sortBy"] = normalizedSortBy,
            ["sortDirection"] = normalizedSortDirection,
        };
    }

    private object BuildReturnRouteValues()
    {
        var normalizedType = string.IsNullOrWhiteSpace(Type) ? "all" : Type.Trim().ToLowerInvariant();
        var normalizedAvailability = Availability?.Trim().ToLowerInvariant();
        var routeAvailability = normalizedAvailability is "available" or "sold" ? normalizedAvailability : null;
        var normalizedSortBy = SortBy?.Trim().ToLowerInvariant() switch
        {
            "type" => "type",
            "identifier" => "identifier",
            "color" => "color",
            "status" => "status",
            "name" => "name",
            _ => "name",
        };
        var normalizedSortDirection = SortDirection?.Trim().Equals("desc", StringComparison.OrdinalIgnoreCase) == true
            ? "desc"
            : "asc";

        return new
        {
            type = normalizedType,
            partNumberId = PartNumberId is > 0 ? PartNumberId : null,
            availability = routeAvailability,
            manufacturerId = ManufacturerId is > 0 ? ManufacturerId : null,
            modelId = ModelId is > 0 ? ModelId : null,
            sortBy = normalizedSortBy,
            sortDirection = normalizedSortDirection,
        };
    }

    private void ComputeProfitHelpers(long? paidPrice, long? finishedPrice)
    {
        if (paidPrice.HasValue && finishedPrice.HasValue && finishedPrice.Value >= paidPrice.Value)
        {
            ProfitAmount = finishedPrice.Value - paidPrice.Value;
            ProfitPercent = paidPrice.Value > 0
                ? Math.Round((decimal)ProfitAmount.Value / paidPrice.Value * 100m, 2)
                : null;
        }
        else
        {
            ProfitAmount = null;
            ProfitPercent = null;
        }
    }

    private static BulkEditProductsInputModel MapFromContext(BulkEditProductContextViewModel context)
    {
        return new BulkEditProductsInputModel
        {
            ProductIds = [.. context.ProductIds],
            Type = context.Type,
            PaidPrice = context.PaidPrice.IsMixed ? null : context.PaidPrice.Value,
            FinishedPrice = context.FinishedPrice.IsMixed ? null : context.FinishedPrice.Value,
            Notes = context.Notes.IsMixed ? null : context.Notes.Value,
            ColorId = context.ColorId.IsMixed ? null : context.ColorId.Value,
            IsSecondHand = context.IsSecondHand.IsMixed ? null : context.IsSecondHand.Value,
            GuaranteeCorporation = context.GuaranteeCorporation.IsMixed ? null : context.GuaranteeCorporation.Value,
            GuaranteeExpiry = context.GuaranteeExpiry.IsMixed ? null : context.GuaranteeExpiry.Value,
            GuaranteeNotes = context.GuaranteeNotes.IsMixed ? null : context.GuaranteeNotes.Value,
            PartNumberId = context.PartNumberId.IsMixed ? null : context.PartNumberId.Value,
            SupportsDualSim = context.SupportsDualSim.IsMixed ? null : context.SupportsDualSim.Value,
            SupportsEsim = context.SupportsEsim.IsMixed ? null : context.SupportsEsim.Value,
            Cpu = context.Cpu.IsMixed ? null : context.Cpu.Value,
            Gpu = context.Gpu.IsMixed ? null : context.Gpu.Value,
            DisplaySize = context.DisplaySize.IsMixed ? null : context.DisplaySize.Value,
            Connector1Id = context.Connector1Id.IsMixed ? null : context.Connector1Id.Value,
            Connector2Id = context.Connector2Id.IsMixed ? null : context.Connector2Id.Value,
            CableLength = context.CableLength.IsMixed ? null : context.CableLength.Value,
            Wattage = context.Wattage.IsMixed ? null : context.Wattage.Value,
            Pd = context.Pd.IsMixed ? null : context.Pd.Value,
            PortCount = context.PortCount.IsMixed ? null : context.PortCount.Value,
            CapacityMah = context.CapacityMah.IsMixed ? null : context.CapacityMah.Value,
            MaxWattage = context.MaxWattage.IsMixed ? null : context.MaxWattage.Value,
            PortTypes = context.PortTypes.IsMixed ? [] : [.. context.PortTypes.Value ?? []],
            StorageKind = context.StorageKind.IsMixed ? null : context.StorageKind.Value,
            StorageCapacityId = context.StorageCapacityId.IsMixed ? null : context.StorageCapacityId.Value,
            Speed = context.Speed.IsMixed ? null : context.Speed.Value,
            HeadphoneKind = context.HeadphoneKind.IsMixed ? null : context.HeadphoneKind.Value,
            HeadphoneConnection = context.HeadphoneConnection.IsMixed ? null : context.HeadphoneConnection.Value,
            HeadphoneNoiseCancelling = context.HeadphoneNoiseCancelling.IsMixed ? null : context.HeadphoneNoiseCancelling.Value,
            HeadphoneConnectorId = context.HeadphoneConnectorId.IsMixed ? null : context.HeadphoneConnectorId.Value,
            HeadphoneHasMicrophone = context.HeadphoneHasMicrophone.IsMixed ? null : context.HeadphoneHasMicrophone.Value,
            CompatibleModels = context.CompatibleModels.IsMixed ? [] : [.. context.CompatibleModels.Value ?? []],
        };
    }

    private async Task PopulateDropdownsAsync(BulkEditProductContextViewModel context, IReadOnlyCollection<int>? compatibleModels)
    {
        if (context.SupportsColorAndGuarantee)
        {
            Colors = await dataService.GetColorsAsync();
            Corporations = await dataService.GetGuaranteeCorporationsAsync();
        }

        if (context.Type == "Phone" && context.SharedModelId.HasValue)
        {
            PartNumbers = await dataService.GetPartNumbersAsync(context.SharedModelId.Value);
        }

        if (context.Type == "Laptop")
        {
            Cpus = await dataService.GetCpusAsync();
            Gpus = await dataService.GetGpusAsync();
        }

        if (context.Type is "Cable" or "Power Bank" or "Headphone")
        {
            Connectors = await dataService.GetConnectorsAsync();
        }

        if (context.Type == "Portable Storage")
        {
            StorageCapacities = await dataService.GetStorageCapacitiesAsync();
        }

        if (context.Type is "Case" or "Glass" or "Camera Lens Protector")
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

            if (context.Type is "Glass" or "Camera Lens Protector")
            {
                var selectedIds = compatibleModels ?? [];
                SelectedGlassFits = selectedIds
                    .Distinct()
                    .Where(glassFitLabels.ContainsKey)
                    .Select(id => new DropdownOptionViewModel(id, glassFitLabels[id]))
                    .ToList()
                    .AsReadOnly();
            }
        }
    }
}
