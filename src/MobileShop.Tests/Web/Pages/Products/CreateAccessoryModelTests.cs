namespace MobileShop.Tests.Web.Pages.Products;

public class CreateAccessoryModelTests : RepoTestBase
{
    public CreateAccessoryModelTests()
    {
        TestDataHelpers.SeedShopSentinels(Context);
    }

    private ProductsDataService Service() => new(
        new BaseRepo<Phone>(Context), new BaseRepo<AppleId>(Context), new BaseRepo<Seller>(Context),
        new BaseRepo<Customer>(Context), new BaseRepo<Person>(Context), new BaseRepo<Manufacturer>(Context),
        new BaseRepo<Model>(Context), new BaseRepo<Category>(Context), new BaseRepo<MobileShop.Models.Entities.Color>(Context),
        new BaseRepo<Guarantee>(Context), new BaseRepo<Transaction>(Context), new BaseRepo<PartNumber>(Context),
        new BaseRepo<Product>(Context), new BaseRepo<StorageCapacity>(Context), new BaseRepo<Cpu>(Context),
        new BaseRepo<Gpu>(Context), new BaseRepo<Connector>(Context), NullLogger<ProductsDataService>.Instance);

    private (Manufacturer manufacturer, Model model) Seed(string categoryName)
    {
        var manufacturer = new Manufacturer { Name = "Acme " + categoryName };
        var category = new Category { Name = categoryName };
        Context.Manufacturers.Add(manufacturer); Context.Categories.Add(category); Context.SaveChanges();
        var model = new Model { ManufacturerId = manufacturer.Id, CategoryId = category.Id, Name = categoryName + " X" };
        Context.Models.Add(model); Context.SaveChanges();
        return (manufacturer, model);
    }

    [Fact] public async Task Cable_Create_Works()
    {
        var (m, model) = Seed("Cable");
        var page = new CreateCableModel(Service()) { Input = new CreateCableInputModel { SellerId = 1, ManufacturerId = m.Id, ModelId = model.Id, Connector1Id = ConnectorTestData.UsbC, Connector2Id = ConnectorTestData.Hdmi, Length = 2, Price = 100, Count = 2 } };
        var result = Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());
        Assert.Null(result.PageName); Assert.Equal("Cable created successfully.", page.SuccessMessage); Assert.Equal(2, Context.Products.Count()); Assert.All(Context.Cables, x => Assert.Equal(2m, x.Length));
    }

    [Fact] public async Task Charger_Create_Works()
    {
        var (m, model) = Seed("Charger");
        var page = new CreateChargerModel(Service()) { Input = new CreateChargerInputModel { SellerId = 1, ManufacturerId = m.Id, ModelId = model.Id, Wattage = 65, Pd = true, PortCount = 2, Price = 100, Count = 2 } };
        Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());
        Assert.Equal(2, Context.Chargers.Count()); Assert.All(Context.Chargers, x => Assert.Equal(65, x.Wattage));
    }

    [Fact] public async Task PowerBank_Create_Works()
    {
        var (m, model) = Seed("PowerBank");
        var page = new CreatePowerBankModel(Service()) { Input = new CreatePowerBankInputModel { SellerId = 1, ManufacturerId = m.Id, ModelId = model.Id, CapacityMah = 20000, MaxWattage = 30, PortCount = 2, PortTypes = [ConnectorTestData.UsbC, ConnectorTestData.UsbA], Pd = true, Price = 100, Count = 2 } };
        Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());
        Assert.Equal(2, Context.PowerBanks.Count()); Assert.All(Context.PowerBanks, x => Assert.Equal(20000, x.CapacityMah));
        Assert.All(Context.PowerBanks, x => Assert.Equal([ConnectorTestData.UsbC, ConnectorTestData.UsbA], x.Ports.OrderBy(port => port.PortNumber).Select(port => port.ConnectorId).ToArray()));
    }

    [Fact] public async Task PowerBank_Create_Requires_a_type_for_each_port()
    {
        var (m, model) = Seed("PowerBank");
        var page = new CreatePowerBankModel(Service()) { Input = new CreatePowerBankInputModel { ManufacturerId = m.Id, ModelId = model.Id, CapacityMah = 20000, MaxWattage = 30, PortCount = 2, PortTypes = [ConnectorTestData.UsbC], Price = 100 } };

        Assert.IsType<PageResult>(await page.OnPostAsync());
        Assert.Empty(Context.Products);
        Assert.Contains(page.ModelState, entry => entry.Value?.Errors.Count > 0);
    }

    [Fact] public async Task PortableStorage_Create_Works()
    {
        var (m, model) = Seed("PortableStorage");
        var capacity = new StorageCapacity { Gb = 256 }; Context.StorageCapacities.Add(capacity); Context.SaveChanges();
        var page = new CreatePortableStorageModel(Service()) { Input = new CreatePortableStorageInputModel { SellerId = 1, ManufacturerId = m.Id, ModelId = model.Id, StorageKind = StorageKind.Ssd, StorageCapacityId = capacity.Id, Speed = 1000, Price = 100, Count = 2 } };
        Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());
        Assert.Equal(2, Context.PortableStorages.Count()); Assert.All(Context.PortableStorages, x => Assert.Equal(capacity.Id, x.StorageCapacityId));
    }

    [Fact] public async Task PortableStorage_AddModel_CreatesPortableStorageCategoryModel()
    {
        var manufacturer = new Manufacturer { Name = "Acme Storage" };
        Context.Manufacturers.Add(manufacturer);
        Context.SaveChanges();
        var page = new CreatePortableStorageModel(Service());

        Assert.IsType<JsonResult>(await page.OnPostCreateModelAsync(manufacturer.Id, "Storage X"));

        var category = Context.Categories.Single(item => item.Name == "PortableStorage");
        Assert.Equal(category.Id, Context.Models.Single(item => item.Name == "Storage X").CategoryId);
    }

    [Fact] public async Task PortableStorage_AddCapacity_CreatesSelectableCapacity()
    {
        var page = new CreatePortableStorageModel(Service());

        Assert.IsType<JsonResult>(await page.OnPostCreateStorageCapacityAsync(1024));

        Assert.Equal(1024, Context.StorageCapacities.Single().Gb);
        await page.OnGetAsync();
        Assert.Contains(page.StorageCapacities, capacity => capacity.Name == "1024 GB");
    }

    [Fact] public async Task Case_Create_Works()
    {
        var (caseManufacturer, _) = Seed("Case");
        var phoneManufacturer = new Manufacturer { Name = "PhoneCo" }; var phoneCategory = new Category { Name = "Phone" };
        Context.Manufacturers.Add(phoneManufacturer); Context.Categories.Add(phoneCategory); Context.SaveChanges();
        var phoneModel = new Model { ManufacturerId = phoneManufacturer.Id, CategoryId = phoneCategory.Id, Name = "Phone X" };
        Context.Models.Add(phoneModel); Context.SaveChanges();
        var page = new CreateCaseModel(Service()) { Input = new CreateCaseInputModel { SellerId = 1, ManufacturerId = caseManufacturer.Id, CompatibleModelIds = [phoneModel.Id], Price = 100, Count = 2 } };
        Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());
        Assert.Equal(2, Context.Cases.Count()); Assert.All(Context.CaseModelFits, x => Assert.Equal(phoneModel.Id, x.ModelId));
    }

    [Fact]
    public async Task Headphone_Create_Works()
    {
        var (m, model) = Seed("Headphone");
        var color = new MobileShop.Models.Entities.Color { Name = "Matte Black" };
        Context.Colors.Add(color);
        await Context.SaveChangesAsync();

        var page = new CreateHeadphoneModel(Service())
        {
            Input = new CreateHeadphoneInputModel
            {
                SellerId = 1,
                ManufacturerId = m.Id,
                ModelId = model.Id,
                Kind = HeadphoneKind.OverEar,
                Connection = HeadphoneConnection.WiredAndWireless,
                NoiseCancelling = true,
                ConnectorId = ConnectorTestData.UsbC,
                HasMicrophone = true,
                ColorId = color.Id,
                HasGuarantee = true,
                GuaranteeCorporation = "Shop Warranty",
                GuaranteeExpiry = new DateTime(2027, 5, 1),
                GuaranteeNotes = "12m",
                Price = 200,
                Count = 2
            }
        };

        var result = Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());
        Assert.Null(result.PageName);
        Assert.Equal("Headphones created successfully.", page.SuccessMessage);
        Assert.Equal(2, Context.Headphones.Count());
        var products = Context.Products.Include(p => p.HeadphoneProfile).Include(p => p.GuaranteeProfile).ToList();
        Assert.Equal(2, products.Count);
        Assert.All(products, p =>
        {
            Assert.Equal(color.Id, p.ColorId);
            Assert.NotNull(p.GuaranteeProfile);
            Assert.Equal("Shop Warranty", p.GuaranteeProfile!.Corporation);
            Assert.Equal(HeadphoneKind.OverEar, p.HeadphoneProfile!.Kind);
            Assert.True(p.HeadphoneProfile.NoiseCancelling);
            Assert.Equal(ConnectorTestData.UsbC, p.HeadphoneProfile.ConnectorId);
            Assert.True(p.HeadphoneProfile.HasMicrophone);
        });
    }

    [Fact]
    public async Task Headphone_AddModel_CreatesHeadphoneCategoryModel()
    {
        var manufacturer = new Manufacturer { Name = "Acme Audio" };
        Context.Manufacturers.Add(manufacturer);
        await Context.SaveChangesAsync();
        var page = new CreateHeadphoneModel(Service());

        Assert.IsType<JsonResult>(await page.OnPostCreateModelAsync(manufacturer.Id, "Headphone X"));

        var category = Context.Categories.Single(item => item.Name == "Headphone");
        Assert.Equal(category.Id, Context.Models.Single(item => item.Name == "Headphone X").CategoryId);
    }

    [Fact]
    public async Task Headphone_InvalidModelState_RepopulatesDropdowns()
    {
        var (m, model) = Seed("Headphone");
        Context.Colors.Add(new MobileShop.Models.Entities.Color { Name = "White" });
        var guaranteeProduct = TestDataHelpers.CreateProduct(Context);
        Context.Guarantees.Add(new Guarantee { ProductId = guaranteeProduct.Id, StartDate = DateTime.Today, ExpirationDate = DateTime.Today.AddYears(1), Corporation = "AudioCare" });
        await Context.SaveChangesAsync();

        var page = new CreateHeadphoneModel(Service())
        {
            Input = new CreateHeadphoneInputModel { ManufacturerId = m.Id, ModelId = model.Id }
        };
        page.ModelState.AddModelError("Input.SellerId", "Select a seller.");

        var result = Assert.IsType<PageResult>(await page.OnPostAsync());
        Assert.NotNull(result);
        Assert.Contains(page.Manufacturers, x => x.Id == m.Id);
        Assert.Contains(page.Models, x => x.Id == model.Id);
        Assert.Contains(page.Colors, x => x.Name == "White");
        Assert.Contains("AudioCare", page.Corporations);
    }

    [Fact]
    public async Task CameraLensProtector_Create_Works()
    {
        var (protectorManufacturer, _) = Seed("CameraLensProtector");
        var phoneManufacturer = new Manufacturer { Name = "PhoneCo" };
        var phoneCategory = new Category { Name = "Phone" };
        Context.Manufacturers.Add(phoneManufacturer);
        Context.Categories.Add(phoneCategory);
        Context.SaveChanges();
        var phoneModel = new Model { ManufacturerId = phoneManufacturer.Id, CategoryId = phoneCategory.Id, Name = "Phone X" };
        Context.Models.Add(phoneModel);
        Context.SaveChanges();

        var page = new CreateCameraLensProtectorModel(Service())
        {
            Input = new CreateCameraLensProtectorInputModel
            {
                SellerId = 1,
                ManufacturerId = protectorManufacturer.Id,
                CompatibleModelIds = [phoneModel.Id],
                Notes = "Sapphire",
                Price = 100,
                Count = 2
            }
        };

        var result = Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());
        Assert.Null(result.PageName);
        Assert.Equal("Created 2 camera lens protector(s) successfully.", page.SuccessMessage);
        Assert.Equal(2, Context.CameraLensProtectors.Count());
        Assert.All(Context.CameraLensProtectorModelFits, x => Assert.Equal(phoneModel.Id, x.ModelId));
    }

    [Fact]
    public async Task CameraLensProtector_InvalidModelState_RepopulatesDropdownsAndFits()
    {
        var (protectorManufacturer, _) = Seed("CameraLensProtector");
        var apple = new Manufacturer { Name = "Apple" };
        var samsung = new Manufacturer { Name = "Samsung" };
        var phoneCategory = new Category { Name = "Phone" };
        Context.Manufacturers.AddRange(apple, samsung);
        Context.Categories.Add(phoneCategory);
        Context.SaveChanges();
        var iphone = new Model { ManufacturerId = apple.Id, CategoryId = phoneCategory.Id, Name = "iPhone 16" };
        var galaxy = new Model { ManufacturerId = samsung.Id, CategoryId = phoneCategory.Id, Name = "Galaxy S24" };
        Context.Models.AddRange(iphone, galaxy);
        Context.SaveChanges();

        var page = new CreateCameraLensProtectorModel(Service())
        {
            Input = new CreateCameraLensProtectorInputModel
            {
                SellerId = 1,
                ManufacturerId = protectorManufacturer.Id,
                CompatibleModelIds = [galaxy.Id, iphone.Id],
                Price = 100,
                Count = 1
            }
        };
        page.ModelState.AddModelError("Input.SellerId", "Select a seller.");

        var result = Assert.IsType<PageResult>(await page.OnPostAsync());
        Assert.NotNull(result);
        Assert.Contains(page.Manufacturers, x => x.Id == protectorManufacturer.Id);
        Assert.Equal(new[] { "Samsung Galaxy S24", "Apple iPhone 16" }, page.SelectedFits.Select(fit => fit.Name));
    }

    [Fact]
    public async Task CameraLensProtector_GetModels_ReturnsPhoneModelsOnly()
    {
        var (protectorManufacturer, protectorModel) = Seed("CameraLensProtector");
        var phoneCategory = new Category { Name = "Phone" };
        Context.Categories.Add(phoneCategory);
        Context.SaveChanges();
        var phoneModel = new Model { ManufacturerId = protectorManufacturer.Id, CategoryId = phoneCategory.Id, Name = "Phone 16" };
        Context.Models.Add(phoneModel);
        Context.SaveChanges();

        var page = new CreateCameraLensProtectorModel(Service());
        var result = Assert.IsType<JsonResult>(await page.OnGetModelsAsync(protectorManufacturer.Id));
        var json = System.Text.Json.JsonSerializer.Serialize(result.Value);
        Assert.Contains("Phone 16", json);
        Assert.DoesNotContain(protectorModel.Name, json);
    }

    [Fact]
    public async Task Cable_Create_AllowsEmptyPrice_AndStoresNullPrices()
    {
        var (m, model) = Seed("Cable");
        var page = new CreateCableModel(Service())
        {
            Input = new CreateCableInputModel
            {
                SellerId = 1,
                ManufacturerId = m.Id,
                ModelId = model.Id,
                Connector1Id = ConnectorTestData.UsbC,
                Connector2Id = ConnectorTestData.Hdmi,
                Length = 1.5m,
                Price = null,
                Count = 2
            }
        };

        var result = Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());
        Assert.Null(result.PageName);
        Assert.Equal(2, Context.Products.Count());
        Assert.All(Context.Products, product => Assert.Null(product.Price));
        Assert.All(Context.Transactions.Where(t => t.Direction == TransactionDirection.Buy), tx => Assert.Null(tx.FinishedPrice));
    }
}
