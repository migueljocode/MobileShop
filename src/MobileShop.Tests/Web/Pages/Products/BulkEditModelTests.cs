namespace MobileShop.Tests.Web.Pages.Products;

[Collection("MobileShop-Dal-Serial")]
public class BulkEditModelTests : RepoTestBase
{
    private readonly ProductsDataService _service;

    public BulkEditModelTests()
    {
        TestDataHelpers.SeedShopSentinels(Context);
        _service = new ProductsDataService(
            new BaseRepo<Phone>(Context),
            new BaseRepo<AppleId>(Context),
            new BaseRepo<Seller>(Context),
            new BaseRepo<Customer>(Context),
            new BaseRepo<Person>(Context),
            new BaseRepo<Manufacturer>(Context),
            new BaseRepo<Model>(Context),
            new BaseRepo<Category>(Context),
            new BaseRepo<MobileShop.Models.Entities.Color>(Context),
            new BaseRepo<Guarantee>(Context),
            new BaseRepo<Transaction>(Context),
            new BaseRepo<PartNumber>(Context),
            new BaseRepo<Product>(Context),
            new BaseRepo<StorageCapacity>(Context),
            new BaseRepo<Cpu>(Context),
            new BaseRepo<Gpu>(Context),
            new BaseRepo<Connector>(Context),
            NullLogger<ProductsDataService>.Instance);
    }

    private BulkEditModel CreatePage() => new(_service)
    {
        TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>())
    };

    [Fact]
    public async Task OnGetAsync_MissingOrMixedIdsSetsLoadErrorWithoutThrowing()
    {
        var emptyPage = CreatePage();
        Assert.IsType<PageResult>(await emptyPage.OnGetAsync([]));
        Assert.False(emptyPage.BulkContext.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(emptyPage.LoadError));

        var phoneModel = await CreateModelAsync("Phone", "Apple", "iPhone 15");
        var tabletModel = await CreateModelAsync("Tablet", "Apple", "iPad Air");
        var phone = CreateProduct(phoneModel, "111111111111", 20_000);
        Context.Phones.Add(new Phone { ProductId = phone.Id, IMEI1 = "123456789012345" });
        var tablet = CreateProduct(tabletModel, "222222222222", 30_000);
        Context.Tablets.Add(new Tablet { ProductId = tablet.Id });
        await Context.SaveChangesAsync();
        Context.ChangeTracker.Clear();

        var mixedPage = CreatePage();
        Assert.IsType<PageResult>(await mixedPage.OnGetAsync([phone.Id, tablet.Id]));
        Assert.False(mixedPage.BulkContext.Succeeded);
        Assert.Equal("Select products of the same type to edit them in bulk.", mixedPage.LoadError);
    }

    [Fact]
    public async Task OnGetAsync_SameTypePhonesMapsCommonAndMixedFieldsAccurately()
    {
        var black = new MobileShop.Models.Entities.Color { Name = "Black" };
        var blue = new MobileShop.Models.Entities.Color { Name = "Blue" };
        Context.Colors.AddRange(black, blue);
        var modelA = await CreateModelAsync("Phone", "Apple", "iPhone 15");
        var modelB = await CreateModelAsync("Phone", "Samsung", "Galaxy S24");
        await Context.SaveChangesAsync();

        var phone1 = new Product
        {
            ModelId = modelA.Id,
            ColorId = black.Id,
            Barcode = "BC-PHONE-001",
            Price = 50_000,
            PhoneProfile = new Phone
            {
                IMEI1 = "111111111111111",
                SupportsDualSim = true,
                SupportsEsim = true,
                Notes = "Shared note",
            }
        };
        var phone2 = new Product
        {
            ModelId = modelB.Id,
            ColorId = blue.Id,
            Barcode = "BC-PHONE-002",
            Price = 60_000,
            PhoneProfile = new Phone
            {
                IMEI1 = "222222222222222",
                SupportsDualSim = true,
                SupportsEsim = false,
                Notes = "Shared note",
            }
        };
        Context.Products.AddRange(phone1, phone2);
        await Context.SaveChangesAsync();
        Context.Transactions.AddRange(
            new Transaction { ProductId = phone1.Id, SellerId = 1, CustomerId = 1, FinishedPrice = 40_000, Date = DateTime.Today, Direction = TransactionDirection.Buy },
            new Transaction { ProductId = phone2.Id, SellerId = 1, CustomerId = 1, FinishedPrice = 40_000, Date = DateTime.Today, Direction = TransactionDirection.Buy });
        await Context.SaveChangesAsync();
        Context.ChangeTracker.Clear();

        var page = CreatePage();
        Assert.IsType<PageResult>(await page.OnGetAsync([phone1.Id, phone2.Id]));

        Assert.True(page.BulkContext.Succeeded);
        Assert.Null(page.BulkContext.SharedModelId);
        Assert.False(page.BulkContext.PaidPrice.IsMixed);
        Assert.Equal(40_000, page.Input.PaidPrice);
        Assert.True(page.BulkContext.FinishedPrice.IsMixed);
        Assert.Null(page.Input.FinishedPrice);
        Assert.True(page.BulkContext.ColorId.IsMixed);
        Assert.Null(page.Input.ColorId);
        Assert.False(page.BulkContext.SupportsDualSim.IsMixed);
        Assert.True(page.Input.SupportsDualSim);
        Assert.True(page.BulkContext.SupportsEsim.IsMixed);
        Assert.Null(page.Input.SupportsEsim);
        Assert.False(page.BulkContext.Notes.IsMixed);
        Assert.Equal("Shared note", page.Input.Notes);
        Assert.Contains(page.Colors, c => c.Id == black.Id);
    }

    [Fact]
    public async Task OnPostAsync_UpdatesSelectedSharedFieldsAndIndependentPricesPreservingUniqueAndUncheckedFields()
    {
        var black = new MobileShop.Models.Entities.Color { Name = "Black" };
        var silver = new MobileShop.Models.Entities.Color { Name = "Silver" };
        Context.Colors.AddRange(black, silver);
        var model = await CreateModelAsync("Phone", "Apple", "iPhone 16");
        await Context.SaveChangesAsync();

        var phone1 = new Product
        {
            ModelId = model.Id,
            ColorId = black.Id,
            Barcode = "UNIQUE-001",
            Price = 50_000,
            PhoneProfile = new Phone
            {
                IMEI1 = "100000000000001",
                IMEI2 = "100000000000002",
                SupportsDualSim = true,
                SupportsEsim = true,
                Notes = "First",
            }
        };
        var phone2 = new Product
        {
            ModelId = model.Id,
            ColorId = black.Id,
            Barcode = "UNIQUE-002",
            Price = 55_000,
            PhoneProfile = new Phone
            {
                IMEI1 = "200000000000001",
                IMEI2 = "200000000000002",
                SupportsDualSim = false,
                SupportsEsim = false,
                Notes = "Second",
            }
        };
        Context.Products.AddRange(phone1, phone2);
        await Context.SaveChangesAsync();
        Context.Transactions.AddRange(
            new Transaction { ProductId = phone1.Id, SellerId = 1, CustomerId = 1, FinishedPrice = 40_000, Date = DateTime.Today, Direction = TransactionDirection.Buy },
            new Transaction { ProductId = phone2.Id, SellerId = 1, CustomerId = 1, FinishedPrice = 42_000, Date = DateTime.Today, Direction = TransactionDirection.Buy });
        await Context.SaveChangesAsync();
        Context.ChangeTracker.Clear();

        var page = CreatePage();
        page.Type = "phone";
        page.Availability = "available";
        page.SortBy = "name";
        page.SortDirection = "asc";
        page.Input = new BulkEditProductsInputModel
        {
            ProductIds = [phone1.Id, phone2.Id],
            Type = "Phone",
            UpdatePaidPrice = true,
            PaidPrice = 45_000,
            UpdateFinishedPrice = false,
            FinishedPrice = 99_999, // must be ignored when UpdateFinishedPrice is false
            UpdateColorId = true,
            ColorId = silver.Id,
            UpdateSupportsDualSim = true,
            SupportsDualSim = true,
            UpdateSupportsEsim = false, // mixed field unchecked -> stays true / false
            UpdateNotes = true,
            Notes = "Batch inspected",
        };

        var result = Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());
        Assert.Equal("/Products/Index", result.PageName);
        Assert.Equal("phone", result.RouteValues?["type"]);
        Assert.Equal("available", result.RouteValues?["availability"]);
        Assert.NotNull(page.TempData["SuccessMessage"]);

        Context.ChangeTracker.Clear();
        var updated1 = await Context.Products.AsNoTracking()
            .Include(p => p.PhoneProfile)
            .Include(p => p.Transactions)
            .SingleAsync(p => p.Id == phone1.Id);
        var updated2 = await Context.Products.AsNoTracking()
            .Include(p => p.PhoneProfile)
            .Include(p => p.Transactions)
            .SingleAsync(p => p.Id == phone2.Id);

        Assert.Equal("UNIQUE-001", updated1.Barcode);
        Assert.Equal("UNIQUE-002", updated2.Barcode);
        Assert.Equal("100000000000001", updated1.PhoneProfile!.IMEI1);
        Assert.Equal("200000000000001", updated2.PhoneProfile!.IMEI1);
        Assert.Equal(50_000, updated1.Price);
        Assert.Equal(55_000, updated2.Price);
        Assert.Equal(45_000, updated1.Transactions.Single(t => t.Direction == TransactionDirection.Buy).FinishedPrice);
        Assert.Equal(45_000, updated2.Transactions.Single(t => t.Direction == TransactionDirection.Buy).FinishedPrice);
        Assert.Equal(silver.Id, updated1.ColorId);
        Assert.Equal(silver.Id, updated2.ColorId);
        Assert.True(updated1.PhoneProfile.SupportsDualSim);
        Assert.True(updated2.PhoneProfile.SupportsDualSim);
        Assert.True(updated1.PhoneProfile.SupportsEsim);
        Assert.False(updated2.PhoneProfile.SupportsEsim);
        Assert.Equal("Batch inspected", updated1.PhoneProfile.Notes);
        Assert.Equal("Batch inspected", updated2.PhoneProfile.Notes);
    }

    [Fact]
    public async Task OnPostAsync_RejectsAmbiguousGuaranteeFlagsAndPreservesPageState()
    {
        var model = await CreateModelAsync("Tablet", "Apple", "iPad Pro");
        var tablet1 = CreateProduct(model, "TAB-001", 60_000);
        Context.Tablets.Add(new Tablet { ProductId = tablet1.Id });
        var tablet2 = CreateProduct(model, "TAB-002", 60_000);
        Context.Tablets.Add(new Tablet { ProductId = tablet2.Id });
        await Context.SaveChangesAsync();
        Context.ChangeTracker.Clear();

        var page = CreatePage();
        page.Input = new BulkEditProductsInputModel
        {
            ProductIds = [tablet1.Id, tablet2.Id],
            Type = "Tablet",
            UpdateGuarantee = true,
            ClearGuarantee = true,
        };

        var result = Assert.IsType<PageResult>(await page.OnPostAsync());
        Assert.False(page.ModelState.IsValid);
        Assert.True(page.ModelState.ContainsKey("Input.ClearGuarantee"));
    }

    [Fact]
    public async Task JsonHandlers_CreateManufacturerAndModelForCompatiblePhonesModal()
    {
        var page = CreatePage();
        var manufacturerResult = Assert.IsType<JsonResult>(await page.OnPostCreateManufacturerAsync("Xiaomi"));
        Assert.Null(manufacturerResult.StatusCode);

        var manufacturer = await Context.Manufacturers.AsNoTracking().SingleAsync(m => m.Name == "Xiaomi");
        var modelResult = Assert.IsType<JsonResult>(await page.OnPostCreateModelAsync(manufacturer.Id, "Redmi Note 13"));
        Assert.Null(modelResult.StatusCode);

        var modelsResult = Assert.IsType<JsonResult>(await page.OnGetModelsAsync(manufacturer.Id));
        var items = Assert.IsAssignableFrom<IEnumerable<object>>(modelsResult.Value);
        Assert.Single(items);
    }

    private async Task<Model> CreateModelAsync(string categoryName, string manufacturerName, string modelName)
    {
        var category = await Context.Categories.FirstOrDefaultAsync(c => c.Name == categoryName)
            ?? new Category { Name = categoryName };
        if (category.Id == 0)
            Context.Categories.Add(category);

        var manufacturer = await Context.Manufacturers.FirstOrDefaultAsync(m => m.Name == manufacturerName)
            ?? new Manufacturer { Name = manufacturerName };
        if (manufacturer.Id == 0)
            Context.Manufacturers.Add(manufacturer);

        await Context.SaveChangesAsync();

        var model = new Model
        {
            CategoryId = category.Id,
            ManufacturerId = manufacturer.Id,
            Name = modelName,
        };
        Context.Models.Add(model);
        await Context.SaveChangesAsync();
        return model;
    }

    private Product CreateProduct(Model model, string barcode, long? price)
    {
        var product = new Product
        {
            ModelId = model.Id,
            Barcode = barcode,
            Price = price,
        };
        Context.Products.Add(product);
        Context.SaveChanges();
        return product;
    }
}
