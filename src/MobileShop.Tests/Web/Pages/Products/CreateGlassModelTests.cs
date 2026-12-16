namespace MobileShop.Tests.Web.Pages.Products;

public class CreateGlassModelTests : RepoTestBase
{
    private readonly CreateGlassModel _model;

    public CreateGlassModelTests()
    {
        var dataService = new ProductsDataService(
            new BaseRepo<Phone>(Context),
            new BaseRepo<AppleId>(Context),
            new BaseRepo<Seller>(Context),
            new BaseRepo<Customer>(Context),
            new BaseRepo<Person>(Context),
            new BaseRepo<Manufacturer>(Context),
            new BaseRepo<Model>(Context),
            new BaseRepo<Category>(Context),
            new BaseRepo<Color>(Context),
            new BaseRepo<Guarantee>(Context),
            new BaseRepo<Transaction>(Context),
            new BaseRepo<PartNumber>(Context),
            new BaseRepo<Product>(Context),
            new BaseRepo<StorageCapacity>(Context),
            new BaseRepo<Cpu>(Context),
            new BaseRepo<Gpu>(Context),
            new BaseRepo<Connector>(Context),
            NullLogger<ProductsDataService>.Instance);

        TestDataHelpers.SeedShopSentinels(Context);
                Context.Categories.AddRange(new Category { Name = "Phone" }, new Category { Name = "Glass" });
        Context.Manufacturers.AddRange(new Manufacturer { Name = "Apple" }, new Manufacturer { Name = "Samsung" });
        Context.SaveChanges();
        _model = new CreateGlassModel(dataService);
    }

    private (Manufacturer manufacturer, Model model) SeedModel()
    {
        var manufacturer = Context.Manufacturers.First(m => m.Name == "Apple");
        var category = Context.Categories.First(c => c.Name == "Phone");
        var model = new Model { ManufacturerId = manufacturer.Id, CategoryId = category.Id, Name = "iPhone 16" };
        Context.Models.Add(model);
        Context.SaveChanges();
        return (manufacturer, model);
    }

    private static CreateGlassInputModel ValidInput(int compatibleModelId, int glassManufacturerId) => new()
    {
        SellerId = 1,
        CompatibleModelIds = [compatibleModelId],
        GlassManufacturerId = glassManufacturerId,
        Price = 100, ProfitPercent = 20m, Count = 3
    };

    [Fact]
    public async Task OnGetAsync_LoadsManufacturers()
    {
        await _model.OnGetAsync();
        Assert.Equal(2, _model.Manufacturers.Count);
        Assert.Contains(_model.Manufacturers, m => m.Name == "Apple");
        Assert.Contains(_model.Manufacturers, m => m.Name == "Samsung");
    }

    [Fact]
    public async Task OnGetModelsAsync_ReturnsModelsForManufacturer()
    {
        var (manufacturer, _) = SeedModel();
        var result = await _model.OnGetModelsAsync(manufacturer.Id);
        var json = Assert.IsType<JsonResult>(result);
        var values = Assert.IsAssignableFrom<IEnumerable<dynamic>>(json.Value);
        Assert.Single(values);
    }

    [Fact]
    public async Task OnPostAsync_InvalidModelState_RedisplaysAndDoesNotCreate()
    {
        var (manufacturer, model) = SeedModel();
        _model.Input = ValidInput(model.Id, Context.Manufacturers.First(m => m.Name == "Samsung").Id);
        _model.ModelState.AddModelError(nameof(CreateGlassInputModel.Count), "Count is invalid.");
        var result = await _model.OnPostAsync();
        Assert.IsType<PageResult>(result);
        Assert.Empty(Context.Products);
        Assert.Equal(2, _model.Manufacturers.Count);
        Assert.Single(_model.SelectedFits);
    }

    [Fact]
    public async Task OnPostAsync_ValidInput_CreatesRequestedCountAndShowsMessage()
    {
        var (manufacturer, model) = SeedModel();
        _model.Input = ValidInput(model.Id, Context.Manufacturers.First(m => m.Name == "Samsung").Id);
        var result = await _model.OnPostAsync();
        Assert.Null(Assert.IsType<RedirectToPageResult>(result).PageName);
        Assert.Equal("Created 3 glass product(s) successfully.", _model.SuccessMessage);
        Assert.Equal(3, Context.Products.Count());
        Assert.Equal(3, Context.Transactions.Count(t => t.Direction == TransactionDirection.Buy));
        Assert.All(Context.Transactions.Where(t => t.Direction == TransactionDirection.Buy), t =>
        {
            Assert.Equal(100, t.FinishedPrice);
            Assert.Equal(DateTime.Today, t.Date.Date);
            Assert.NotEqual(TimeSpan.Zero, t.Date.TimeOfDay);
        });
        Assert.All(Context.Glasses, glass => Assert.Equal(model.Id, glass.ModelFits.Single().ModelId));
        var glassCategoryId = Context.Categories.Single(c => c.Name == "Glass").Id;
        Assert.All(Context.Products, product => Assert.Equal(glassCategoryId, Context.Models.Single(m => m.Id == product.ModelId).CategoryId));

    }

    [Fact]
    public async Task OnPostAsync_allows_profit_percent_above_100()
    {
        var (manufacturer, model) = SeedModel();
        _model.Input = ValidInput(model.Id, Context.Manufacturers.First(m => m.Name == "Samsung").Id);
        _model.Input.Price = 10;
        _model.Input.ProfitPercent = 200m;
        _model.Input.ProfitAmount = null;

        var result = await _model.OnPostAsync();

        Assert.IsType<RedirectToPageResult>(result);
        Assert.True(_model.ModelState.IsValid);
        Assert.Equal("Created 3 glass product(s) successfully.", _model.SuccessMessage);
        Assert.All(Context.Products, product => Assert.Equal(30, product.Price));
        Assert.All(Context.Transactions.Where(t => t.Direction == TransactionDirection.Buy), t => Assert.Equal(10, t.FinishedPrice));
    }

    [Fact]
    public async Task OnPostAsync_ServiceValidationError_IsAddedToFieldAndRedisplays()
    {
        var (manufacturer, model) = SeedModel();
        _model.Input = ValidInput(model.Id, Context.Manufacturers.First(m => m.Name == "Samsung").Id);
        _model.Input.CompatibleModelIds = [9999];
        var result = await _model.OnPostAsync();
        Assert.IsType<PageResult>(result);
        Assert.False(_model.ModelState.IsValid);
        Assert.True(_model.ModelState.ContainsKey(nameof(CreateGlassInputModel.CompatibleModelIds)));
        Assert.Empty(Context.Products);
        Assert.Equal(2, _model.Manufacturers.Count);
    }

    [Fact]
    public async Task OnGetAsync_without_selected_phones_shows_an_empty_list()
    {
        await _model.OnGetAsync();

        Assert.Empty(_model.SelectedFits);
    }

    [Fact]
    public async Task OnPostAsync_redisplay_labels_each_selected_phone_with_its_manufacturer_in_added_order()
    {
        var (_, appleModel) = SeedModel();
        var samsung = Context.Manufacturers.First(m => m.Name == "Samsung");
        var galaxy = new Model
        {
            ManufacturerId = samsung.Id,
            CategoryId = Context.Categories.First(c => c.Name == "Phone").Id,
            Name = "Galaxy S24"
        };
        Context.Models.Add(galaxy);
        Context.SaveChanges();
        _model.Input = ValidInput(appleModel.Id, samsung.Id);
        _model.Input.CompatibleModelIds = [galaxy.Id, appleModel.Id];
        _model.ModelState.AddModelError(nameof(CreateGlassInputModel.Count), "Count is invalid.");

        var result = await _model.OnPostAsync();

        Assert.IsType<PageResult>(result);
        Assert.Equal(new[] { "Samsung Galaxy S24", "Apple iPhone 16" }, _model.SelectedFits.Select(fit => fit.Name));
    }

    [Fact]
    public async Task OnPostAsync_AllowsEmptyPrice_AndStoresNullPrices()
    {
        var (_, model) = SeedModel();
        _model.Input = ValidInput(model.Id, Context.Manufacturers.First(m => m.Name == "Samsung").Id);
        _model.Input.Price = null;
        _model.Input.ProfitPercent = null;
        _model.Input.ProfitAmount = null;
        _model.Input.Count = 2;

        var result = await _model.OnPostAsync();

        Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal(2, Context.Products.Count());
        Assert.All(Context.Products, product => Assert.Null(product.Price));
        Assert.All(Context.Transactions.Where(t => t.Direction == TransactionDirection.Buy), tx => Assert.Null(tx.FinishedPrice));
    }
}
