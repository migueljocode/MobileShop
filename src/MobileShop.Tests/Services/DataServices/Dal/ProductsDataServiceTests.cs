
namespace MobileShop.Tests.Services.DataServices.Dal;

/// <summary>
/// EF Core's InMemory provider builds its entity-type model lazily and caches it in a static field.
/// When several test classes construct <see cref="AppDbContext"/> (each over its own named in-memory
/// database) at the same time, the first-time model build can race and transiently misconfigure an
/// entity type — surfacing as a missing entity in a query predicate. The catalog tests below exercise
/// color/name dedupe lookups that are sensitive to that window, so they are forced to run serially.
/// </summary>
[CollectionDefinition("MobileShop-Dal-Serial", DisableParallelization = true)]
public class MobileShopDalSerialCollection;

[Collection("MobileShop-Dal-Serial")]
public class ProductsDataServiceTests : RepoTestBase
{
    private readonly ProductsDataService _service;

    public ProductsDataServiceTests()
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

    private void SeedCatalog(out Model phoneModel, out Model appleIdModel)
    {
        var manufacturer = new Manufacturer { Name = "Apple" };
        Context.Manufacturers.Add(manufacturer);
        Context.SaveChanges();

        var phoneCategory = new Category { Name = "Phone" };
        var appleIdCategory = new Category { Name = "AppleId" };
        var glassCategory = new Category { Name = "Glass" };
        Context.Categories.AddRange(phoneCategory, appleIdCategory, glassCategory);
        Context.SaveChanges();

        phoneModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = phoneCategory.Id, Name = "iPhone 16" };
        appleIdModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = appleIdCategory.Id, Name = "Apple ID" };
        Context.Models.AddRange(phoneModel, appleIdModel);
        Context.SaveChanges();
    }

    [Fact]
    public async Task SoftDeleteProductAsync_deletes_product_and_hides_it_from_live_queries()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();

        var result = await _service.SoftDeleteProductAsync(product.Id);

        Assert.True(result.Succeeded);
        Assert.Null(await _service.GetDetailsAsync(product.Id, "phone"));
        Assert.True(Context.Products.IgnoreQueryFilters().Single(p => p.Id == product.Id).IsDeleted);
    }

    [Fact]
    public async Task GetManufacturersAsync_projects_all_seed_manufacturers()
    {
        SeedCatalog(out _, out _);
        Context.Manufacturers.Add(new Manufacturer { Name = "Samsung" });
        Context.SaveChanges();

        var options = await _service.GetManufacturersAsync();

        Assert.Equal(2, options.Count);
        Assert.Contains(options, o => o.Id == 1 && o.Name == "Apple");
        Assert.Contains(options, o => o.Name == "Samsung");
    }

    [Fact]
    public async Task GetModelsAsync_defaults_to_phone_category_and_excludes_the_apple_id_model()
    {
        SeedCatalog(out var phoneModel, out var appleIdModel);
        var otherManufacturer = new Manufacturer { Name = "Samsung" };
        Context.Manufacturers.Add(otherManufacturer);
        Context.SaveChanges();
        Context.Models.Add(new Model { ManufacturerId = otherManufacturer.Id, CategoryId = Context.Categories.First(c => c.Name == "Phone").Id, Name = "Galaxy S24" });
        Context.SaveChanges();

        var options = await _service.GetModelsAsync(1);

        Assert.Contains(options, o => o.Id == phoneModel.Id && o.Name == "iPhone 16");
        Assert.DoesNotContain(options, o => o.Id == appleIdModel.Id);
        Assert.DoesNotContain(options, o => o.Name == "Galaxy S24");
    }

    [Fact]
    public async Task GetModelsAsync_can_return_another_category()
    {
        SeedCatalog(out var phoneModel, out var appleIdModel);

        var options = await _service.GetModelsAsync(1, "AppleId");

        Assert.Single(options);
        Assert.Equal(appleIdModel.Id, options[0].Id);
        Assert.Equal("Apple ID", options[0].Name);
        Assert.DoesNotContain(options, o => o.Id == phoneModel.Id);
    }

    [Fact]
    public async Task GetColorsAsync_returns_all_colors_ordered_by_creation()
    {
        SeedCatalog(out _, out _);
        Context.Colors.AddRange(
            new MobileShop.Models.Entities.Color { Name = "Black" },
            new MobileShop.Models.Entities.Color { Name = "White" });
        Context.SaveChanges();

        var options = await _service.GetColorsAsync();

        Assert.Equal(2, options.Count);
    }

    [Fact]
    public async Task GetConnectorsAsync_returns_live_connectors_in_id_order()
    {
        var options = await _service.GetConnectorsAsync();

        Assert.Equal(
            ConnectorTestData.All.Select(item => new DropdownOptionViewModel(item.Id, item.Name)),
            options);
    }

    [Fact]
    public async Task GetConnectorsAsync_excludes_soft_deleted_connectors()
    {
        var connector = await Context.Connectors.SingleAsync(item => item.Id == 4);
        connector.IsDeleted = true;
        await Context.SaveChangesAsync();

        var options = await _service.GetConnectorsAsync();

        Assert.Equal(8, options.Count);
        Assert.DoesNotContain(options, item => item.Id == 4);
    }

    [Fact]
    public async Task GetGuaranteeCorporationsAsync_deduplicates_case_insensitively_with_ordinal_order()
    {
        SeedCatalog(out _, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Entry(product).State = EntityState.Detached;
        Context.Guarantees.AddRange(
            new Guarantee { Corporation = "Apple", StartDate = DateTime.Today, ExpirationDate = DateTime.Today.AddYears(1), ProductId = product.Id },
            new Guarantee { Corporation = "apple", StartDate = DateTime.Today, ExpirationDate = DateTime.Today.AddYears(1), ProductId = product.Id });
        Context.SaveChanges();

        var corporations = await _service.GetGuaranteeCorporationsAsync();

        Assert.Single(corporations);
        Assert.Equal("apple", corporations[0], ignoreCase: true);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_contains_both_phone_and_apple_id_rows()
    {
        SeedCatalog(out _, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        var phone = new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei(), OwnershipTransferred = false };
        var appleId = new AppleId { ProductId = product.Id, Email = "stock@example.com", Password = "secret" };
        Context.Phones.Add(phone);
        Context.AppleIds.Add(appleId);
        Context.SaveChanges();

        var rows = await _service.GetInventoryRowsAsync();

        Assert.Equal(2, rows.Count);
        var phoneRow = Assert.Single(rows, r => r.Type == "Phone");
        Assert.Equal($"IMEI: {phone.IMEI1}", phoneRow.Identifier);
        var appleRow = Assert.Single(rows, r => r.Type == "Apple ID");
        Assert.Equal("stock@example.com", appleRow.Identifier);
        Assert.Equal("N/A", appleRow.Name);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_apple_id_row_shows_customer_name_when_sold_and_na_when_unsold()
    {
        SeedCatalog(out _, out _);
        var unsoldProduct = TestDataHelpers.CreateProduct(Context);
        var soldProduct = TestDataHelpers.CreateProduct(Context);
        Context.AppleIds.AddRange(
            new AppleId { ProductId = unsoldProduct.Id, Email = "unsold@example.com", Password = "secret" },
            new AppleId { ProductId = soldProduct.Id, Email = "sold@example.com", Password = "secret" });

        var customerPerson = new Person { FirstName = "Niloofar", LastName = "Ahmadi", PhoneNumber = "09120000021" };
        Context.People.Add(customerPerson);
        Context.Customers.Add(new Customer { PersonId = customerPerson.Id, NationalId = "1111111111" });
        Context.SaveChanges();

        Context.Transactions.Add(new Transaction
        {
            ProductId = soldProduct.Id,
            SellerId = 1,
            CustomerId = Context.Customers.Single(c => c.NationalId == "1111111111").Id,
            FinishedPrice = 100,
            Date = DateTime.Today,
            Direction = TransactionDirection.Sell,
        });
        Context.SaveChanges();

        var rows = await _service.GetInventoryRowsAsync("appleid");

        var unsoldRow = Assert.Single(rows, r => r.ProductId == unsoldProduct.Id);
        Assert.Equal("N/A", unsoldRow.Name);

        var soldRow = Assert.Single(rows, r => r.ProductId == soldProduct.Id);
        Assert.Equal("Niloofar Ahmadi", soldRow.Name);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_filters_available_and_sold_rows()
    {
        SeedCatalog(out _, out _);
        var availableProduct = TestDataHelpers.CreateProduct(Context);
        var soldProduct = TestDataHelpers.CreateProduct(Context);

        Context.Phones.AddRange(
            new Phone { ProductId = availableProduct.Id, IMEI1 = TestDataHelpers.GenerateImei() },
            new Phone { ProductId = soldProduct.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.Transactions.Add(new Transaction
        {
            ProductId = soldProduct.Id,
            SellerId = 1,
            CustomerId = 1,
            FinishedPrice = 100,
            Date = DateTime.Today,
            Direction = TransactionDirection.Sell,
        });
        Context.SaveChanges();

        var available = await _service.GetInventoryRowsAsync(availability: "available");
        var sold = await _service.GetInventoryRowsAsync(availability: "sold");

        var availableRow = Assert.Single(available);
        Assert.Equal(availableProduct.Id, availableRow.ProductId);
        Assert.False(availableRow.IsSold);

        var soldRow = Assert.Single(sold);
        Assert.Equal(soldProduct.Id, soldRow.ProductId);
        Assert.True(soldRow.IsSold);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_treats_missing_and_unknown_availability_as_all()
    {
        SeedCatalog(out _, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();

        var all = await _service.GetInventoryRowsAsync();
        var explicitAll = await _service.GetInventoryRowsAsync(availability: "all");
        var unknown = await _service.GetInventoryRowsAsync(availability: "other");

        Assert.Single(all);
        Assert.Single(explicitAll);
        Assert.Single(unknown);
        Assert.Equal(all[0].ProductId, explicitAll[0].ProductId);
        Assert.Equal(all[0].ProductId, unknown[0].ProductId);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_returns_phones_first_then_apple_ids_each_ascending_by_product_id()
    {
        SeedCatalog(out _, out _);

        // Insert in a deliberately shuffled order (and with non-monotonic ids) so the test only
        // passes if the service applies its documented ordering rule.
        var products = new List<Product>();
        for (var i = 0; i < 3; i++)
            products.Add(TestDataHelpers.CreateProduct(Context));

        // Phones in reverse creation order, Apple IDs in reverse creation order.
        Context.Phones.Add(new Phone { ProductId = products[2].Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.Phones.Add(new Phone { ProductId = products[0].Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.Phones.Add(new Phone { ProductId = products[1].Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.AppleIds.Add(new AppleId { ProductId = products[2].Id, Email = "c@example.com", Password = "p" });
        Context.AppleIds.Add(new AppleId { ProductId = products[0].Id, Email = "a@example.com", Password = "p" });
        Context.AppleIds.Add(new AppleId { ProductId = products[1].Id, Email = "b@example.com", Password = "p" });
        Context.SaveChanges();

        var rows = await _service.GetInventoryRowsAsync();

        // Documented rule: the Phone block first, then the Apple ID block, each ascending by ProductId.
        Assert.Equal(
            new[] { "Phone", "Phone", "Phone", "Apple ID", "Apple ID", "Apple ID" },
            rows.Select(row => row.Type));

        Assert.Equal(
            new[] { products[0].Id, products[1].Id, products[2].Id,
                    products[0].Id, products[1].Id, products[2].Id },
            rows.Select(row => row.ProductId));
    }

    [Fact]
    public async Task GetInventoryRowsAsync_includes_glass_products_and_supports_glass_filter()
    {
        SeedCatalog(out var phoneModel, out _);
        var glassCategory = Context.Categories.Single(c => c.Name == "Glass");
        var manufacturer = Context.Manufacturers.Single(m => m.Name == "Apple");
        var glassModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = glassCategory.Id, Name = "iPhone 16 Glass" };
        Context.Models.Add(glassModel);
        Context.SaveChanges();

        var glass = new Glass
        {
            Notes = "Tempered glass",
            ModelFits =
            [
                new GlassModelFit { ModelId = phoneModel.Id, ModelNavigation = phoneModel },
                new GlassModelFit { ModelId = phoneModel.Id, ModelNavigation = phoneModel, IsDeleted = true },
            ],
        };
        var product = new Product { ModelId = glassModel.Id, Barcode = "GLASS123456", Price = 120, GlassProfile = glass };
        Context.Products.Add(product);
        Context.SaveChanges();

        var allRows = await _service.GetInventoryRowsAsync();
        var glassRows = await _service.GetInventoryRowsAsync("glass");

        var row = Assert.Single(allRows, r => r.Type == "Glass");
        Assert.Equal("Barcode: GLASS123456", row.Identifier);
        Assert.Single(glassRows);
        Assert.Equal("Glass", glassRows[0].Type);

        var details = await _service.GetDetailsAsync(product.Id, "glass");
        Assert.NotNull(details);
        Assert.Equal(["iPhone 16"], details!.CompatibleModels);
        Assert.Equal("Tempered glass", details.Notes);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_returns_empty_list_when_no_phones_or_apple_ids_exist()
    {
        SeedCatalog(out _, out _);

        var defaultRows = await _service.GetInventoryRowsAsync();
        Assert.NotNull(defaultRows);
        Assert.Empty(defaultRows);

        Assert.Empty(await _service.GetInventoryRowsAsync("phone"));
        Assert.Empty(await _service.GetInventoryRowsAsync("appleid"));
        Assert.Empty(await _service.GetInventoryRowsAsync("all"));
    }

    [Fact]
    public async Task GetInventoryRowsAsync_returns_empty_list_after_inventory_is_removed()
    {
        SeedCatalog(out _, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();

        Assert.Single(await _service.GetInventoryRowsAsync());

        Context.Entry(Context.Phones.Single()).State = EntityState.Deleted;
        Context.SaveChanges();

        // Soft-deleted inventory must drop out, and the result must be empty rather than null.
        var rows = await _service.GetInventoryRowsAsync();

        Assert.NotNull(rows);
        Assert.Empty(rows);
    }

    [Fact]
    public async Task GetSecondHandRowsAsync_only_returns_second_hand_products()
    {
        SeedCatalog(out _, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei(), OwnershipTransferred = false });
        Context.SaveChanges();

        var shProduct = TestDataHelpers.CreateProduct(Context);
        shProduct = Context.Products.First(p => p.Id == shProduct.Id);
        Context.SecondHands.Add(new SecondHand { ProductId = shProduct.Id, TestPeriodDays = 3, UsedDurationDays = 1 });
        Context.Phones.Add(new Phone { ProductId = shProduct.Id, IMEI1 = TestDataHelpers.GenerateImei(), OwnershipTransferred = false });
        Context.SaveChanges();

        var rows = await _service.GetSecondHandRowsAsync();

        Assert.Single(rows);
        Assert.Equal("Phone", rows[0].Type);
        Assert.True(rows[0].IsSecondHand);
    }

    private void AddSell(Product product, bool isDeleted = false)
    {
        Context.Transactions.Add(new Transaction
        {
            ProductId = product.Id,
            SellerId = 1,
            CustomerId = 1,
            FinishedPrice = 100,
            Date = DateTime.Today,
            Direction = TransactionDirection.Sell,
            IsDeleted = isDeleted,
        });
        Context.SaveChanges();
    }

    // ── Availability filter ────────────────────────────────────

    [Fact]
    public async Task GetInventoryRowsAsync_availability_available_returns_only_unsold_rows()
    {
        var phoneProduct = TestDataHelpers.CreateProduct(Context);
        var appleProduct = TestDataHelpers.CreateProduct(Context);
        var glassProduct = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = phoneProduct.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.AppleIds.Add(new AppleId { ProductId = appleProduct.Id, Email = "available-test@example.com", Password = "secret" });
        Context.Products.Single(p => p.Id == glassProduct.Id).GlassProfile = new Glass();
        Context.SaveChanges();
        AddSell(appleProduct);
        AddSell(glassProduct);

        var rows = await _service.GetInventoryRowsAsync(availability: "available");

        Assert.Single(rows);
        Assert.Equal("Phone", rows[0].Type);
        Assert.False(rows[0].IsSold);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_availability_sold_returns_only_sold_rows()
    {
        var phoneProduct = TestDataHelpers.CreateProduct(Context);
        var appleProduct = TestDataHelpers.CreateProduct(Context);
        var glassProduct = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = phoneProduct.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.AppleIds.Add(new AppleId { ProductId = appleProduct.Id, Email = "sold-test@example.com", Password = "secret" });
        Context.Products.Single(p => p.Id == glassProduct.Id).GlassProfile = new Glass();
        Context.SaveChanges();
        AddSell(appleProduct);
        AddSell(glassProduct);

        var rows = await _service.GetInventoryRowsAsync(availability: "sold");

        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.True(row.IsSold));
        Assert.Contains(rows, row => row.Type == "Apple ID");
        Assert.Contains(rows, row => row.Type == "Glass");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("all")]
    [InlineData("bogus")]
    public async Task GetInventoryRowsAsync_null_all_and_unrecognised_availability_return_everything(string? availability)
    {
        var phoneProduct = TestDataHelpers.CreateProduct(Context);
        var appleProduct = TestDataHelpers.CreateProduct(Context);
        var glassProduct = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = phoneProduct.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.AppleIds.Add(new AppleId { ProductId = appleProduct.Id, Email = "all-test@example.com", Password = "secret" });
        Context.Products.Single(p => p.Id == glassProduct.Id).GlassProfile = new Glass();
        Context.SaveChanges();

        var rows = await _service.GetInventoryRowsAsync(availability: availability);

        Assert.Equal(3, rows.Count);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_availability_combines_with_type()
    {
        var soldPhone = TestDataHelpers.CreateProduct(Context);
        var availablePhone = TestDataHelpers.CreateProduct(Context);
        var appleProduct = TestDataHelpers.CreateProduct(Context);
        Context.Phones.AddRange(
            new Phone { ProductId = soldPhone.Id, IMEI1 = TestDataHelpers.GenerateImei() },
            new Phone { ProductId = availablePhone.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.AppleIds.Add(new AppleId { ProductId = appleProduct.Id, Email = "type-test@example.com", Password = "secret" });
        Context.SaveChanges();
        AddSell(soldPhone);
        AddSell(appleProduct);

        var rows = await _service.GetInventoryRowsAsync("phone", availability: "sold");

        Assert.Single(rows);
        Assert.Equal(soldPhone.Id, rows[0].ProductId);
        Assert.Equal("Phone", rows[0].Type);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_availability_combines_with_part_number_filter()
    {
        SeedCatalog(out var phoneModel, out _);
        var firstProduct = TestDataHelpers.CreateProduct(Context);
        var secondProduct = TestDataHelpers.CreateProduct(Context);
        var firstPart = new PartNumber { ModelId = phoneModel.Id, Code = "AVAIL-1" };
        var secondPart = new PartNumber { ModelId = phoneModel.Id, Code = "AVAIL-2" };
        Context.PartNumbers.AddRange(firstPart, secondPart);
        Context.SaveChanges();
        Context.Phones.AddRange(
            new Phone { ProductId = firstProduct.Id, PartNumberId = firstPart.Id, IMEI1 = TestDataHelpers.GenerateImei() },
            new Phone { ProductId = secondProduct.Id, PartNumberId = secondPart.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();
        AddSell(firstProduct);

        var rows = await _service.GetInventoryRowsAsync(partNumberId: firstPart.Id, availability: "sold");

        Assert.Single(rows);
        Assert.Equal(firstProduct.Id, rows[0].ProductId);
        Assert.True(rows[0].IsSold);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_soft_deleted_sell_transaction_counts_as_available()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();
        AddSell(product, isDeleted: true);

        var availableRows = await _service.GetInventoryRowsAsync(availability: "available");
        var soldRows = await _service.GetInventoryRowsAsync(availability: "sold");

        Assert.Single(availableRows);
        Assert.False(availableRows[0].IsSold);
        Assert.Empty(soldRows);
    }

    // ── Inventory type filter ──────────────────────────────────

    [Fact]
    public async Task GetInventoryRowsAsync_phone_type_returns_only_phone_rows()
    {
        SeedCatalog(out _, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei(), OwnershipTransferred = false });
        Context.AppleIds.Add(new AppleId { ProductId = product.Id, Email = "stock@example.com", Password = "secret" });
        Context.SaveChanges();

        var rows = await _service.GetInventoryRowsAsync("phone");

        Assert.Single(rows);
        Assert.Equal("Phone", rows[0].Type);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_appleid_type_returns_only_apple_id_rows()
    {
        SeedCatalog(out _, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei(), OwnershipTransferred = false });
        Context.AppleIds.Add(new AppleId { ProductId = product.Id, Email = "stock@example.com", Password = "secret" });
        Context.SaveChanges();

        var rows = await _service.GetInventoryRowsAsync("appleid");

        Assert.Single(rows);
        Assert.Equal("Apple ID", rows[0].Type);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_all_and_unrecognised_type_return_both_blocks()
    {
        SeedCatalog(out _, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei(), OwnershipTransferred = false });
        Context.AppleIds.Add(new AppleId { ProductId = product.Id, Email = "stock@example.com", Password = "secret" });
        Context.SaveChanges();

        Assert.Equal(2, (await _service.GetInventoryRowsAsync("all")).Count);
        Assert.Equal(2, (await _service.GetInventoryRowsAsync("unknown")).Count);
    }

    // ── PartNumber filter ──────────────────────────────────────

    [Fact]
    public async Task GetInventoryRowsAsync_part_number_filter_returns_only_phones_with_that_part_number()
    {
        SeedCatalog(out var phoneModel, out _);
        var matching = TestDataHelpers.CreateProduct(Context);
        var other = TestDataHelpers.CreateProduct(Context);
        Context.PartNumbers.AddRange(
            new PartNumber { ModelId = phoneModel.Id, Code = "CH/ZAA", SupportsDualSim = true },
            new PartNumber { ModelId = phoneModel.Id, Code = "LL/A", SupportsEsim = true });
        Context.SaveChanges();
        var matchingPnId = Context.PartNumbers.First(pn => pn.Code == "CH/ZAA").Id;
        var otherPnId = Context.PartNumbers.First(pn => pn.Code == "LL/A").Id;

        Context.Phones.Add(new Phone { ProductId = matching.Id, IMEI1 = TestDataHelpers.GenerateImei(), PartNumberId = matchingPnId });
        Context.Phones.Add(new Phone { ProductId = other.Id, IMEI1 = TestDataHelpers.GenerateImei(), PartNumberId = otherPnId });
        Context.SaveChanges();

        var rows = await _service.GetInventoryRowsAsync(partNumberId: matchingPnId);

        var row = Assert.Single(rows);
        Assert.Equal("Phone", row.Type);
        Assert.Equal(matching.Id, row.ProductId);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_part_number_filter_excludes_apple_ids()
    {
        SeedCatalog(out var phoneModel, out _);
        var phoneProduct = TestDataHelpers.CreateProduct(Context);
        var appleProduct = TestDataHelpers.CreateProduct(Context);
        Context.PartNumbers.Add(new PartNumber { ModelId = phoneModel.Id, Code = "CH/ZAA", SupportsDualSim = true });
        Context.SaveChanges();
        var pnId = Context.PartNumbers.First(pn => pn.Code == "CH/ZAA").Id;

        Context.Phones.Add(new Phone { ProductId = phoneProduct.Id, IMEI1 = TestDataHelpers.GenerateImei(), PartNumberId = pnId });
        Context.AppleIds.Add(new AppleId { ProductId = appleProduct.Id, Email = "stock@example.com", Password = "secret" });
        Context.SaveChanges();

        var rows = await _service.GetInventoryRowsAsync("all", pnId);

        Assert.All(rows, row => Assert.Equal("Phone", row.Type));
        Assert.DoesNotContain(rows, row => row.Type == "Apple ID");
    }

    [Fact]
    public async Task GetInventoryRowsAsync_non_positive_part_number_is_treated_as_no_filter()
    {
        SeedCatalog(out var phoneModel, out _);
        var phoneProduct = TestDataHelpers.CreateProduct(Context);
        var appleProduct = TestDataHelpers.CreateProduct(Context);
        Context.PartNumbers.Add(new PartNumber { ModelId = phoneModel.Id, Code = "CH/ZAA", SupportsDualSim = true });
        Context.SaveChanges();
        var pnId = Context.PartNumbers.First(pn => pn.Code == "CH/ZAA").Id;

        Context.Phones.Add(new Phone { ProductId = phoneProduct.Id, IMEI1 = TestDataHelpers.GenerateImei(), PartNumberId = pnId });
        Context.AppleIds.Add(new AppleId { ProductId = appleProduct.Id, Email = "stock@example.com", Password = "secret" });
        Context.SaveChanges();

        // Zero and negative ids must behave exactly like no selection: both blocks, unfiltered.
        Assert.Equal(2, (await _service.GetInventoryRowsAsync("all", 0)).Count);
        Assert.Equal(2, (await _service.GetInventoryRowsAsync("all", -5)).Count);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_type_route_still_applies_with_part_number_filter()
    {
        SeedCatalog(out var phoneModel, out _);
        var matching = TestDataHelpers.CreateProduct(Context);
        var other = TestDataHelpers.CreateProduct(Context);
        Context.PartNumbers.AddRange(
            new PartNumber { ModelId = phoneModel.Id, Code = "CH/ZAA", SupportsDualSim = true },
            new PartNumber { ModelId = phoneModel.Id, Code = "LL/A", SupportsEsim = true });
        Context.SaveChanges();
        var matchingPnId = Context.PartNumbers.First(pn => pn.Code == "CH/ZAA").Id;
        var otherPnId = Context.PartNumbers.First(pn => pn.Code == "LL/A").Id;

        Context.Phones.Add(new Phone { ProductId = matching.Id, IMEI1 = TestDataHelpers.GenerateImei(), PartNumberId = matchingPnId });
        Context.Phones.Add(new Phone { ProductId = other.Id, IMEI1 = TestDataHelpers.GenerateImei(), PartNumberId = otherPnId });
        Context.SaveChanges();

        // The "appleid" type route still excludes phones even when a part number is supplied.
        Assert.Empty(await _service.GetInventoryRowsAsync("appleid", matchingPnId));
    }

    // ── PartNumber options ─────────────────────────────────────

    [Fact]
    public async Task GetPartNumbersAsync_without_model_returns_every_part_number()
    {
        SeedCatalog(out var phoneModel, out var appleIdModel);
        Context.PartNumbers.AddRange(
            new PartNumber { ModelId = phoneModel.Id, Code = "CH/ZAA", SupportsDualSim = true },
            new PartNumber { ModelId = appleIdModel.Id, Code = "LL/A", SupportsEsim = true });
        Context.SaveChanges();

        var options = await _service.GetPartNumbersAsync();

        Assert.Equal(2, options.Count);
        Assert.Contains(options, o => o.Name == "CH/ZAA");
        Assert.Contains(options, o => o.Name == "LL/A");
    }

    // ── Inventory-derived PartNumber options ──────────────────

    [Fact]
    public async Task GetInventoryPartNumbersAsync_only_returns_part_numbers_attached_to_inventory()
    {
        SeedCatalog(out var phoneModel, out _);
        var usedProduct = TestDataHelpers.CreateProduct(Context);
        Context.PartNumbers.AddRange(
            new PartNumber { ModelId = phoneModel.Id, Code = "CH/ZAA", SupportsDualSim = true },
            new PartNumber { ModelId = phoneModel.Id, Code = "UNUSED", SupportsEsim = true });
        Context.SaveChanges();
        var usedId = Context.PartNumbers.First(pn => pn.Code == "CH/ZAA").Id;

        Context.Phones.Add(new Phone { ProductId = usedProduct.Id, IMEI1 = TestDataHelpers.GenerateImei(), PartNumberId = usedId });
        Context.SaveChanges();

        var options = await _service.GetInventoryPartNumbersAsync();

        var option = Assert.Single(options);
        Assert.Equal("CH/ZAA", option.Name);
        Assert.Equal(usedId, option.Id);
    }

    [Fact]
    public async Task GetInventoryPartNumbersAsync_is_empty_when_no_phone_carries_a_part_number()
    {
        SeedCatalog(out var phoneModel, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        Context.PartNumbers.Add(new PartNumber { ModelId = phoneModel.Id, Code = "CH/ZAA" });
        Context.SaveChanges();
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();

        var options = await _service.GetInventoryPartNumbersAsync();

        Assert.Empty(options);
    }

    // ── List projection PartNumberLabel ───────────────────────

    [Fact]
    public async Task GetInventoryRowsAsync_phone_row_exposes_part_number_code_and_missing_shows_na()
    {
        SeedCatalog(out var phoneModel, out _);
        var withPart = TestDataHelpers.CreateProduct(Context);
        var withoutPart = TestDataHelpers.CreateProduct(Context);
        Context.PartNumbers.Add(new PartNumber { ModelId = phoneModel.Id, Code = "CH/ZAA", SupportsDualSim = true });
        Context.SaveChanges();
        var pnId = Context.PartNumbers.First(pn => pn.Code == "CH/ZAA").Id;

        Context.Phones.Add(new Phone { ProductId = withPart.Id, IMEI1 = TestDataHelpers.GenerateImei(), PartNumberId = pnId });
        Context.Phones.Add(new Phone { ProductId = withoutPart.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();

        var rows = await _service.GetInventoryRowsAsync("phone");

        var withPartRow = Assert.Single(rows, r => r.ProductId == withPart.Id);
        Assert.Equal("CH/ZAA", withPartRow.PartNumberLabel);
        var withoutPartRow = Assert.Single(rows, r => r.ProductId == withoutPart.Id);
        Assert.Equal("N/A", withoutPartRow.PartNumberLabel);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_apple_id_row_shows_na_part_number()
    {
        SeedCatalog(out var phoneModel, out _);
        var appleProduct = TestDataHelpers.CreateProduct(Context);
        Context.PartNumbers.Add(new PartNumber { ModelId = phoneModel.Id, Code = "CH/ZAA" });
        Context.SaveChanges();
        Context.AppleIds.Add(new AppleId { ProductId = appleProduct.Id, Email = "stock@example.com", Password = "secret" });
        Context.SaveChanges();

        var rows = await _service.GetInventoryRowsAsync("appleid");

        var row = Assert.Single(rows);
        Assert.Equal("Apple ID", row.Type);
        Assert.Equal("N/A", row.PartNumberLabel);
    }

    // ── Details ───────────────────────────────────────────────

    [Fact]
    public async Task GetDetailsAsync_for_phone_returns_improved_imei_and_unsold_labels()
    {
        SeedCatalog(out var phoneModel, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        product.ModelId = phoneModel.Id;
        product = Context.Products.First(p => p.Id == product.Id);
        Context.Products.Update(product);
        var phone = new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei(), IMEI2 = TestDataHelpers.GenerateImei(), OwnershipTransferred = false };
        Context.Phones.Add(phone);
        Context.SaveChanges();

        var details = await _service.GetDetailsAsync(phone.ProductId, "phone");

        Assert.NotNull(details);
        Assert.Equal("Phone", details!.Type);
        Assert.Equal($"IMEI: {phone.IMEI1} / {phone.IMEI2}", details.Identifier);
        Assert.Equal("Not sold", details.OwnerLabel);
        Assert.Equal("None", details.GuaranteeLabel);
    }

    [Fact]
    public async Task GetDetailsAsync_for_phone_uses_product_id_when_profile_ids_collide()
    {
        SeedCatalog(out var phoneModel, out _);
        var targetProduct = TestDataHelpers.CreateProduct(Context);
        var otherProduct = TestDataHelpers.CreateProduct(Context);

        var trackedTarget = Context.Products.Single(product => product.Id == targetProduct.Id);
        trackedTarget.ModelId = phoneModel.Id;
        var trackedOther = Context.Products.Single(product => product.Id == otherProduct.Id);
        trackedOther.ModelId = phoneModel.Id;
        Context.SaveChanges();

        // Add the unrelated phone first so its profile ID collides with the target product ID.
        var conflictingPhone = new Phone
        {
            ProductId = otherProduct.Id,
            IMEI1 = TestDataHelpers.GenerateImei(),
            OwnershipTransferred = false
        };
        var targetPhone = new Phone
        {
            ProductId = targetProduct.Id,
            IMEI1 = TestDataHelpers.GenerateImei(),
            OwnershipTransferred = false
        };
        Context.Phones.AddRange(conflictingPhone, targetPhone);
        Context.SaveChanges();

        Assert.Equal(targetProduct.Id, conflictingPhone.Id);
        Assert.NotEqual(targetProduct.Id, targetPhone.Id);

        var details = await _service.GetDetailsAsync(targetProduct.Id, "phone");

        Assert.NotNull(details);
        Assert.Equal(targetProduct.Id, details!.ProductId);
        Assert.Equal($"IMEI: {targetPhone.IMEI1}", details.Identifier);
    }

    [Fact]
    public async Task GetDetailsAsync_for_apple_id_uses_base_product_id_when_profile_ids_collide()
    {
        SeedCatalog(out _, out var appleIdModel);
        var unrelatedProduct = TestDataHelpers.CreateProduct(Context);
        var product = TestDataHelpers.CreateProduct(Context);
        product.ModelId = appleIdModel.Id;
        product = Context.Products.First(p => p.Id == product.Id);
        Context.Products.Update(product);
        var appleId = new AppleId { ProductId = product.Id, Email = "detail@example.com", Password = "secret", Notes = "Recovery info stored separately", SecurityAnswer1 = "Sara", SecurityAnswer2 = "Doctor" };
        var conflictingAppleId = new AppleId { ProductId = unrelatedProduct.Id, Email = "wrong@example.com", Password = "wrong" };
        Context.AppleIds.AddRange(appleId, conflictingAppleId);
        Context.SaveChanges();

        Assert.Equal(product.Id, conflictingAppleId.Id);
        Assert.NotEqual(product.Id, appleId.Id);
        var details = await _service.GetDetailsAsync(product.Id, " Apple ID ");

        Assert.NotNull(details);
        Assert.Equal("Apple ID", details!.Type);
        Assert.Equal("Email: detail@example.com", details.Identifier);
        Assert.Equal("secret", details.AppleIdPassword);
        Assert.Equal("Sara", details.SecurityAnswer1);
        Assert.Equal("Doctor", details.SecurityAnswer2);
        Assert.Null(details.SecurityAnswer3);
        Assert.Equal("Recovery info stored separately", details.Notes);
    }

    [Fact]
    public async Task GetDetailsAsync_returns_null_for_unknown_id()
    {
        SeedCatalog(out _, out _);
        var details = await _service.GetDetailsAsync(999, "phone");
        Assert.Null(details);
    }

    [Fact]
    public async Task GetDetailsAsync_returns_null_for_unknown_type_instead_of_falling_back_to_phone()
    {
        SeedCatalog(out var phoneModel, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        product.ModelId = phoneModel.Id;
        product = Context.Products.First(p => p.Id == product.Id);
        Context.Products.Update(product);
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei(), OwnershipTransferred = false });
        Context.SaveChanges();

        var details = await _service.GetDetailsAsync(product.Id, "unsupported-type");

        Assert.Null(details);
    }

    [Fact]
    public async Task GetDetailsAsync_includes_transactions_descending_with_shop_fallback()
    {
        SeedCatalog(out var phoneModel, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        product.ModelId = phoneModel.Id;
        product = Context.Products.First(p => p.Id == product.Id);
        Context.Products.Update(product);
        var phone = new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei(), OwnershipTransferred = false };
        Context.Phones.Add(phone);
        Context.SaveChanges();

        var sellerPerson = new Person { FirstName = "Ali", LastName = "Seller", PhoneNumber = "09120000021" };
        var customerPerson = new Person { FirstName = "Sara", LastName = "Customer", PhoneNumber = "09120000022" };
        Context.People.AddRange(sellerPerson, customerPerson);
        Context.SaveChanges();

        var seller = new Seller { PersonId = sellerPerson.Id, EntityType = SellerEntityType.Real };
        var customer = new Customer { PersonId = customerPerson.Id, NationalId = "3333333333" };
        Context.Sellers.Add(seller);
        Context.Customers.Add(customer);
        Context.SaveChanges();

        // The shared projection renders the sentinel Shop seller as null in production,
        // which InMemory cannot express (it inner-joins and drops the row), so this test
        // covers the named-label branches with real people on both legs.
        Context.Transactions.AddRange(
            new Transaction { ProductId = product.Id, SellerId = seller.Id, CustomerId = customer.Id, FinishedPrice = 100, Date = new DateTime(2026, 1, 1), Direction = TransactionDirection.Buy },
            new Transaction { ProductId = product.Id, SellerId = seller.Id, CustomerId = customer.Id, FinishedPrice = 150, Date = new DateTime(2026, 2, 1), Direction = TransactionDirection.Sell });
        Context.SaveChanges();

        var details = await _service.GetDetailsAsync(phone.ProductId, "phone");

        Assert.NotNull(details);
        Assert.Equal(2, details!.Transactions.Count);
        Assert.Equal(new DateTime(2026, 2, 1), details.Transactions[0].Date);
        Assert.Equal(ShopLabels.ZoneMobile, details.Transactions[0].SellerLabel);
        Assert.Equal("Sara Customer", details.Transactions[0].CustomerLabel);
        Assert.Equal(new DateTime(2026, 1, 1), details.Transactions[1].Date);
        Assert.Equal("Ali Seller", details.Transactions[1].SellerLabel);
        Assert.Equal(ShopLabels.ZoneMobile, details.Transactions[1].CustomerLabel);
    }

    // ── Phone details PartNumber / SIM ────────────────────────

    private Phone SeedPhoneWithPartNumber(out PartNumber partNumber, bool supportsDualSim, bool supportsEsim)
    {
        SeedCatalog(out var phoneModel, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        var tracked = Context.Products.First(p => p.Id == product.Id);
        tracked.ModelId = phoneModel.Id;
        Context.Products.Update(tracked);

        partNumber = new PartNumber
        {
            ModelId = phoneModel.Id,
            Code = "CH/ZAA",
            SupportsDualSim = supportsDualSim,
            SupportsEsim = supportsEsim
        };
        Context.PartNumbers.Add(partNumber);
        Context.SaveChanges();

        var phone = new Phone
        {
            ProductId = product.Id,
            IMEI1 = TestDataHelpers.GenerateImei(),
            OwnershipTransferred = false,
            PartNumberId = partNumber.Id
        };
        Context.Phones.Add(phone);
        Context.SaveChanges();
        return phone;
    }

    private Phone SeedPhoneWithoutPartNumber()
    {
        SeedCatalog(out var phoneModel, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        var tracked = Context.Products.First(p => p.Id == product.Id);
        tracked.ModelId = phoneModel.Id;
        Context.Products.Update(tracked);

        var phone = new Phone
        {
            ProductId = product.Id,
            IMEI1 = TestDataHelpers.GenerateImei(),
            OwnershipTransferred = false
        };
        Context.Phones.Add(phone);
        Context.SaveChanges();
        return phone;
    }

    [Fact]
    public async Task GetDetailsAsync_phone_with_part_number_shows_code_and_capabilities()
    {
        var phone = SeedPhoneWithPartNumber(out var partNumber, supportsDualSim: true, supportsEsim: false);

        var details = await _service.GetDetailsAsync(phone.ProductId, "phone");

        Assert.NotNull(details);
        Assert.Equal("CH/ZAA", details!.PartNumberLabel);
        Assert.Equal("Yes", details.DualSimLabel);
        Assert.Equal("No", details.EsimLabel);
        Assert.Equal(partNumber.Code, details.PartNumberLabel);
    }

    [Fact]
    public async Task GetDetailsAsync_phone_with_part_number_that_supports_both_shows_yes_for_both()
    {
        var phone = SeedPhoneWithPartNumber(out _, supportsDualSim: true, supportsEsim: true);

        var details = await _service.GetDetailsAsync(phone.ProductId, "phone");

        Assert.NotNull(details);
        Assert.Equal("Yes", details!.DualSimLabel);
        Assert.Equal("Yes", details.EsimLabel);
    }

    [Fact]
    public async Task GetDetailsAsync_phone_without_part_number_loads_and_shows_na()
    {
        var phone = SeedPhoneWithoutPartNumber();

        var details = await _service.GetDetailsAsync(phone.ProductId, "phone");

        Assert.NotNull(details);
        Assert.Null(Context.Phones.Single(p => p.Id == phone.Id).PartNumberId);
        Assert.Equal("N/A", details!.PartNumberLabel);
        Assert.Equal("N/A", details.DualSimLabel);
        Assert.Equal("N/A", details.EsimLabel);
    }

    [Fact]
    public async Task GetDetailsAsync_phone_with_false_capabilities_is_not_treated_as_missing_part_number()
    {
        // A real part number with both capabilities false must render "No", never the "N/A"
        // used for a phone that has no part number at all.
        var phone = SeedPhoneWithPartNumber(out _, supportsDualSim: false, supportsEsim: false);

        var details = await _service.GetDetailsAsync(phone.ProductId, "phone");

        Assert.NotNull(details);
        Assert.Equal("CH/ZAA", details!.PartNumberLabel);
        Assert.Equal("No", details.DualSimLabel);
        Assert.Equal("No", details.EsimLabel);
    }

    [Fact]
    public async Task GetDetailsAsync_apple_id_details_remain_unchanged_without_part_number_fields()
    {
        SeedCatalog(out _, out var appleIdModel);
        var product = TestDataHelpers.CreateProduct(Context);
        var tracked = Context.Products.First(p => p.Id == product.Id);
        tracked.ModelId = appleIdModel.Id;
        Context.Products.Update(tracked);
        var appleId = new AppleId { ProductId = product.Id, Email = "unchanged@example.com", Password = "secret" };
        Context.AppleIds.Add(appleId);
        Context.SaveChanges();

        var details = await _service.GetDetailsAsync(product.Id, "appleid");

        Assert.NotNull(details);
        Assert.Equal("Apple ID", details!.Type);
        Assert.Equal("Email: unchanged@example.com", details.Identifier);
        // The phone-only part-number fields keep their defaults for Apple IDs.
        Assert.Equal("N/A", details.PartNumberLabel);
        Assert.Equal("N/A", details.DualSimLabel);
        Assert.Equal("N/A", details.EsimLabel);
    }

    // ── CreateManufacturer / CreateModel / CreateColor ───────

    [Fact]
    public async Task CreateManufacturerAsync_creates_and_returns_new_option()
    {
        var result = await _service.CreateManufacturerAsync("  Sony  ");

        Assert.True(result.Succeeded);
        Assert.Equal(200, result.StatusCode);
        Assert.NotNull(result.Option);
        Assert.Equal("Sony", result.Option!.Name);
    }

    [Fact]
    public async Task CreateManufacturerAsync_returns_existing_option_on_duplicate()
    {
        SeedCatalog(out _, out _);
        var result = await _service.CreateManufacturerAsync("Apple");

        Assert.True(result.Succeeded);
        Assert.Equal(200, result.StatusCode);
        Assert.NotNull(result.Option);
        Assert.Equal(1, result.Option!.Id);
    }

    [Fact]
    public async Task CreateManufacturerAsync_rejects_blank_name()
    {
        var result = await _service.CreateManufacturerAsync("   ");

        Assert.False(result.Succeeded);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal("Name is required.", result.Error);
    }

    [Fact]
    public async Task CreateModelAsync_creates_model_under_known_manufacturer_and_phone_category()
    {
        SeedCatalog(out _, out _);

        var result = await _service.CreateModelAsync(1, "Pixel 9");

        Assert.True(result.Succeeded);
        Assert.Equal(200, result.StatusCode);
        Assert.NotNull(result.Option);
        Assert.Equal("Pixel 9", result.Option!.Name);
        var model = Context.Models.First(m => m.Id == result.Option.Id);
        Assert.Equal(1, model.ManufacturerId);
        Assert.Equal(Context.Categories.First(c => c.Name == "Phone").Id, model.CategoryId);
    }

    [Fact]
    public async Task CreateModelAsync_returns_404_for_unknown_manufacturer()
    {
        SeedCatalog(out _, out _);
        var result = await _service.CreateModelAsync(999, "Pixel 9");

        Assert.False(result.Succeeded);
        Assert.Equal(404, result.StatusCode);
        Assert.Equal("Manufacturer not found.", result.Error);
    }

    [Fact]
    public async Task CreateModelAsync_reuses_existing_case_insensitive_match_for_same_manufacturer_and_category()
    {
        SeedCatalog(out _, out _);

        var first = await _service.CreateModelAsync(1, "iPhone 16");
        var second = await _service.CreateModelAsync(1, "iphone 16");

        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);
        Assert.Equal(first.Option!.Id, second.Option!.Id);
        Assert.Equal(1, Context.Models.Count(m => m.ManufacturerId == 1 && m.CategoryId == Context.Categories.Single(c => c.Name == "Phone").Id && m.Name == "iPhone 16"));
    }

    [Fact]
    public async Task CreateModelAsync_allows_same_name_for_different_manufacturer_or_category()
    {
        SeedCatalog(out _, out _);
        var samsung = await _service.CreateManufacturerAsync("Samsung");
        var phoneCategory = Context.Categories.Single(c => c.Name == "Phone");

        var sameManufacturer = await _service.CreateModelAsync(1, "iPhone 16");
        var differentManufacturer = await _service.CreateModelAsync(samsung.Option!.Id, "iPhone 16");
        var differentCategory = await _service.CreateModelAsync(1, "iPhone 16", "SmartWatch");

        Assert.True(sameManufacturer.Succeeded);
        Assert.True(differentManufacturer.Succeeded);
        Assert.True(differentCategory.Succeeded);
        Assert.NotEqual(sameManufacturer.Option!.Id, differentManufacturer.Option!.Id);
        Assert.NotEqual(sameManufacturer.Option!.Id, differentCategory.Option!.Id);
        Assert.NotEqual(phoneCategory.Id, Context.Models.Single(m => m.Id == differentCategory.Option!.Id).CategoryId);
    }

    [Fact]
        public async Task CreateColorAsync_creates_and_dedupes()
    {
        SeedCatalog(out _, out _);
        var black = new MobileShop.Models.Entities.Color { Name = "Black" };
        Context.Colors.Add(black);
        Context.SaveChanges();

        var created = await _service.CreateColorAsync("Red");
        Assert.True(created.Succeeded);
        Assert.NotNull(created.Option);
        Assert.Equal("Red", created.Option!.Name);

        var dupe = await _service.CreateColorAsync("Black");
        Assert.True(dupe.Succeeded);
        Assert.NotNull(dupe.Option);
        Assert.Equal(black.Id, dupe.Option!.Id);
        Assert.Equal("Black", dupe.Option!.Name);
    }

    [Fact]
    public async Task CreateColorAsync_rejects_blank_name()
    {
        var result = await _service.CreateColorAsync("   ");

        Assert.False(result.Succeeded);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal("Name is required.", result.Error);
    }

    [Fact]
    public async Task Cpu_and_gpu_lookup_creation_trims_names_and_reuses_existing_options()
    {
        var cpu = await _service.CreateCpuAsync(" Core i7 ");
        var duplicateCpu = await _service.CreateCpuAsync("core i7");
        var gpu = await _service.CreateGpuAsync(" RTX 4070 ");

        Assert.True(cpu.Succeeded);
        Assert.Equal("Core i7", cpu.Option!.Name);
        Assert.Equal(cpu.Option.Id, duplicateCpu.Option!.Id);
        Assert.True(gpu.Succeeded);
        Assert.Equal("RTX 4070", gpu.Option!.Name);
        Assert.Single(Context.Cpus);
        Assert.Single(Context.Gpus);
    }

    [Fact]
    public async Task Cpu_and_gpu_lookup_creation_rejects_blank_names()
    {
        var cpu = await _service.CreateCpuAsync(" ");
        var gpu = await _service.CreateGpuAsync("");

        Assert.False(cpu.Succeeded);
        Assert.Equal(400, cpu.StatusCode);
        Assert.False(gpu.Succeeded);
        Assert.Equal(400, gpu.StatusCode);
        Assert.Empty(Context.Cpus);
        Assert.Empty(Context.Gpus);
    }

    // ── Stage N Step 1: finished price + notes ────────────────

    private static MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel PhonePricing(int paid, decimal? percent, int? amount) => new()
    {
        SellerId = 1,
        ManufacturerId = 1,
        ModelId = 0, // set by caller after catalog seeding
        Price = paid,
        ProfitPercent = percent,
        ProfitAmount = amount,
        IMEI1 = TestDataHelpers.GenerateImei(),
    };

    [Fact]
    public async Task CreatePhoneAsync_finished_price_with_percent_only()
    {
        SeedCatalog(out var phoneModel, out _);
        var input = PhonePricing(1000, percent: 10, amount: null);
        input.ModelId = phoneModel.Id;

        var result = await _service.CreatePhoneAsync(input);

        Assert.True(result.Succeeded);
        var phone = await Context.Phones.FirstAsync(p => p.IMEI1 == input.IMEI1);
        var product = await Context.Products.FirstAsync(p => p.Id == phone.ProductId);
        Assert.Equal(1100, product.Price);
        var purchase = Assert.Single(Context.Transactions.Where(transaction => transaction.ProductId == product.Id));
        Assert.Equal(TransactionDirection.Buy, purchase.Direction);
        Assert.Equal(1000, purchase.FinishedPrice);
    }

    [Fact]
    public async Task CreatePhoneAsync_finished_price_with_amount_only()
    {
        SeedCatalog(out var phoneModel, out _);
        var input = PhonePricing(1000, percent: null, amount: 250);
        input.ModelId = phoneModel.Id;

        var result = await _service.CreatePhoneAsync(input);

        Assert.True(result.Succeeded);
        var phone = await Context.Phones.FirstAsync(p => p.IMEI1 == input.IMEI1);
        var product = await Context.Products.FirstAsync(p => p.Id == phone.ProductId);
        Assert.Equal(1250, product.Price);
    }

    [Fact]
    public async Task CreatePhoneAsync_finished_price_prefers_amount_when_both_present()
    {
        SeedCatalog(out var phoneModel, out _);
        // Amount-first safety net: 1000 + 50 (amount) wins over 1000 + 10% (1100).
        var input = PhonePricing(1000, percent: 10, amount: 50);
        input.ModelId = phoneModel.Id;

        var result = await _service.CreatePhoneAsync(input);

        Assert.True(result.Succeeded);
        var phone = await Context.Phones.FirstAsync(p => p.IMEI1 == input.IMEI1);
        var product = await Context.Products.FirstAsync(p => p.Id == phone.ProductId);
        Assert.Equal(1050, product.Price);
    }

    [Fact]
    public async Task CreatePhoneAsync_persists_second_hand_and_guarantee_notes()
    {
        SeedCatalog(out var phoneModel, out _);
        var input = PhonePricing(1000, null, null);
        input.ModelId = phoneModel.Id;
        input.IsSecondHand = true;
        input.SecondHandNotes = "  scuffed corner  ";
        input.HasGuarantee = true;
        input.GuaranteeNotes = " box included ";

        var result = await _service.CreatePhoneAsync(input);

        Assert.True(result.Succeeded);
        var phone = await Context.Phones.FirstAsync(p => p.IMEI1 == input.IMEI1);
        var product = await Context.Products.Include(p => p.SecondHandProfile).Include(p => p.GuaranteeProfile)
            .FirstAsync(p => p.Id == phone.ProductId);
        Assert.Equal("scuffed corner", product.SecondHandProfile!.Notes);
        Assert.Equal("box included", product.GuaranteeProfile!.Notes);
        Assert.Equal(DateTime.Today, product.GuaranteeProfile.StartDate);
    }

    [Fact]
    public async Task CreatePhoneAsync_flags_false_leave_profiles_null_and_blank_notes_trim_to_null()
    {
        SeedCatalog(out var phoneModel, out _);
        var input = PhonePricing(1000, null, null);
        input.ModelId = phoneModel.Id;
        input.IsSecondHand = false;
        input.SecondHandNotes = "   ";
        input.HasGuarantee = false;
        input.GuaranteeNotes = "   ";

        var result = await _service.CreatePhoneAsync(input);

        Assert.True(result.Succeeded);
        var phone = await Context.Phones.FirstAsync(p => p.IMEI1 == input.IMEI1);
        var product = await Context.Products.Include(p => p.SecondHandProfile).Include(p => p.GuaranteeProfile)
            .FirstAsync(p => p.Id == phone.ProductId);
        Assert.Null(product.SecondHandProfile);
        Assert.Null(product.GuaranteeProfile);
    }

    [Fact]
    public async Task CreateAppleIdAsync_rejects_missing_password()
    {
        SeedCatalog(out _, out _);
        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel
        {
            SellerId = 1,
            Price = 200,
            Email = "missing-password@example.com",
            Password = "   ",
        };

        var result = await _service.CreateAppleIdAsync(input);

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel.Password), result.ErrorField);
        Assert.Empty(Context.AppleIds);
    }

    [Fact]
    public async Task CreateAppleIdAsync_finished_price_with_percent()
    {
        SeedCatalog(out _, out _);
        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel
        {
            SellerId = 1,
            Price = 200,
            ProfitPercent = 50,
            Email = "pricing-percent@example.com",
            Password = "secret123",
        };

        var result = await _service.CreateAppleIdAsync(input);

        Assert.True(result.Succeeded);
        var appleId = await Context.AppleIds.FirstAsync(a => a.Email == input.Email);
        var product = await Context.Products.FirstAsync(p => p.Id == appleId.ProductId);
        Assert.Equal(300, product.Price);
    }

    [Fact]
    public async Task CreateAppleIdAsync_finished_price_allows_percent_above_100()
    {
        SeedCatalog(out _, out _);
        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel
        {
            SellerId = 1,
            Price = 200,
            ProfitPercent = 250,
            Email = "pricing-percent-above-100@example.com",
            Password = "secret123",
        };

        var result = await _service.CreateAppleIdAsync(input);

        Assert.True(result.Succeeded);
        var appleId = await Context.AppleIds.FirstAsync(a => a.Email == input.Email);
        var product = await Context.Products.FirstAsync(p => p.Id == appleId.ProductId);
        Assert.Equal(700, product.Price);
    }

    [Fact]
    public async Task CreateAppleIdAsync_stores_trimmed_security_answers_and_nulls_blank_ones()
    {
        SeedCatalog(out _, out _);
        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel
        {
            SellerId = 1,
            Price = 200,
            Email = "security-answers@example.com",
            Password = "secret123",
            SecurityAnswer1 = "  Sara  ",
            SecurityAnswer2 = "Doctor",
            SecurityAnswer3 = "   ",
        };

        var result = await _service.CreateAppleIdAsync(input);

        Assert.True(result.Succeeded);
        var appleId = await Context.AppleIds.FirstAsync(a => a.Email == input.Email);
        Assert.Equal("Sara", appleId.SecurityAnswer1);
        Assert.Equal("Doctor", appleId.SecurityAnswer2);
        Assert.Null(appleId.SecurityAnswer3);
    }

    [Fact]
    public async Task CreateAppleIdAsync_finished_price_with_amount()
    {
        SeedCatalog(out _, out _);
        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel
        {
            SellerId = 1,
            Price = 200,
            ProfitAmount = 40,
            Email = "pricing-amount@example.com",
            Password = "secret123",
        };

        var result = await _service.CreateAppleIdAsync(input);

        Assert.True(result.Succeeded);
        var appleId = await Context.AppleIds.FirstAsync(a => a.Email == input.Email);
        var product = await Context.Products.FirstAsync(p => p.Id == appleId.ProductId);
        Assert.Equal(240, product.Price);
    }

    // ── CreatePhoneAsync: PartNumber ─────────────────────────

    [Fact]
    public async Task CreatePhoneAsync_persists_selected_part_number()
    {
        SeedCatalog(out var phoneModel, out _);
        Context.PartNumbers.Add(new PartNumber { ModelId = phoneModel.Id, Code = "CH/ZAA", SupportsDualSim = true });
        Context.SaveChanges();
        var pnId = Context.PartNumbers.First(pn => pn.Code == "CH/ZAA").Id;

        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = 1,
            ModelId = phoneModel.Id,
            Price = 999,
            IMEI1 = TestDataHelpers.GenerateImei(),
            PartNumberId = pnId,
        };

        var result = await _service.CreatePhoneAsync(input);

        Assert.True(result.Succeeded);
        var phone = await Context.Phones.FirstAsync(p => p.IMEI1 == input.IMEI1);
        Assert.Equal(pnId, phone.PartNumberId);
    }

    [Fact]
    public async Task CreatePhoneAsync_omitted_part_number_stays_null()
    {
        SeedCatalog(out var phoneModel, out _);

        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = 1,
            ModelId = phoneModel.Id,
            Price = 999,
            IMEI1 = TestDataHelpers.GenerateImei(),
            PartNumberId = null,
        };

        var result = await _service.CreatePhoneAsync(input);

        Assert.True(result.Succeeded);
        var phone = await Context.Phones.FirstAsync(p => p.IMEI1 == input.IMEI1);
        Assert.Null(phone.PartNumberId);
    }

    [Fact]
    public async Task CreatePhoneAsync_rejects_part_number_belonging_to_another_model()
    {
        SeedCatalog(out var phoneModel, out _);
        // A part number owned by a different model must not be attachable.
        var otherModel = new Model { ManufacturerId = 1, CategoryId = Context.Categories.First(c => c.Name == "Phone").Id, Name = "Other" };
        Context.Models.Add(otherModel);
        Context.SaveChanges();
        Context.PartNumbers.Add(new PartNumber { ModelId = otherModel.Id, Code = "FOREIGN" });
        Context.SaveChanges();
        var foreignPnId = Context.PartNumbers.First(pn => pn.Code == "FOREIGN").Id;

        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = 1,
            ModelId = phoneModel.Id,
            Price = 999,
            IMEI1 = TestDataHelpers.GenerateImei(),
            PartNumberId = foreignPnId,
        };

        var result = await _service.CreatePhoneAsync(input);

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel.PartNumberId), result.ErrorField);
        Assert.False(await Context.Phones.AnyAsync(p => p.IMEI1 == input.IMEI1));
    }

    // ── CreatePhoneAsync ─────────────────────────────────────

    [Fact]
    public async Task CreatePhoneAsync_creates_phone_and_returns_entity_id()
    {
        SeedCatalog(out var phoneModel, out _);
        var color = new MobileShop.Models.Entities.Color { Name = "Black" };
        Context.Colors.Add(color);
        Context.SaveChanges();

        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = 1,
            ModelId = phoneModel.Id,
            Price = 999,
            IMEI1 = TestDataHelpers.GenerateImei(),
            ColorId = color.Id,
        };

        var result = await _service.CreatePhoneAsync(input);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.EntityId);
        var phone = await Context.Phones.FirstAsync(p => p.IMEI1 == input.IMEI1);
        Assert.Equal(result.EntityId, phone.Id);
        var purchase = Assert.Single(Context.Transactions.Where(transaction => transaction.ProductId == phone.ProductId));
        Assert.Equal(TransactionDirection.Buy, purchase.Direction);
        Assert.Equal(1, purchase.SellerId);
        Assert.Equal(ZoneMobileCustomerId(), purchase.CustomerId);
    }

    [Fact]
    public async Task CreatePhoneAsync_registers_ZoneMobile_customer_when_missing()
    {
        SeedCatalog(out var phoneModel, out _);
        var shop = Context.People.Single(person =>
            person.FirstName == "Zone" && person.LastName == "Mobile");
        Context.Customers.RemoveRange(Context.Customers.Where(customer => customer.PersonId == shop.Id));
        Context.SaveChanges();

        var result = await _service.CreatePhoneAsync(new CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = phoneModel.ManufacturerId,
            ModelId = phoneModel.Id,
            Price = 100,
            IMEI1 = TestDataHelpers.GenerateImei(),
        });

        Assert.True(result.Succeeded);
        var shopCustomer = Assert.Single(Context.Customers.Where(customer => customer.PersonId == shop.Id));
        Assert.Equal("0099999999", shopCustomer.NationalId);
        var transaction = Assert.Single(Context.Transactions);
        Assert.Equal(shopCustomer.Id, transaction.CustomerId);
    }

    [Fact]
    public async Task CreatePhoneAsync_fails_with_actionable_message_when_ZoneMobile_person_missing()
    {
        SeedCatalog(out var phoneModel, out _);
        var supplierPerson = new Person { FirstName = "Supplier", LastName = "One", PhoneNumber = "09120000011" };
        Context.People.Add(supplierPerson);
        Context.SaveChanges();
        var supplier = new Seller { PersonId = supplierPerson.Id, EntityType = SellerEntityType.Real };
        Context.Sellers.Add(supplier);
        var shop = Context.People.Single(person =>
            person.FirstName == "Zone" && person.LastName == "Mobile");
        Context.Customers.RemoveRange(Context.Customers.Where(customer => customer.PersonId == shop.Id));
        Context.Sellers.RemoveRange(Context.Sellers.Where(seller => seller.PersonId == shop.Id));
        Context.People.Remove(shop);
        Context.SaveChanges();

        var result = await _service.CreatePhoneAsync(new CreatePhoneInputModel
        {
            SellerId = supplier.Id,
            ManufacturerId = phoneModel.ManufacturerId,
            ModelId = phoneModel.Id,
            Price = 100,
            IMEI1 = TestDataHelpers.GenerateImei(),
        });

        Assert.False(result.Succeeded);
        Assert.Contains("Zone Mobile", result.Message);
        Assert.Contains("People", result.Message);
        Assert.Empty(Context.Transactions);
        Assert.Empty(Context.Phones);
    }

    private int ZoneMobileCustomerId() =>
        Context.Customers.Single(customer =>
            customer.PersonNavigation.FirstName == "Zone" && customer.PersonNavigation.LastName == "Mobile").Id;

    [Fact]
    public async Task CreatePhoneAsync_rejects_duplicate_imei_on_correct_field()
    {
        SeedCatalog(out var phoneModel, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = "123456789012345", OwnershipTransferred = false });
        Context.SaveChanges();

        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel
        {
            ManufacturerId = 1,
            ModelId = phoneModel.Id,
            Price = 999,
            IMEI1 = "123456789012345",
        };

        var result = await _service.CreatePhoneAsync(input);

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel.IMEI1), result.ErrorField);
    }

    [Fact]
    public async Task CreatePhoneAsync_applies_shop_warranty_and_second_hand_defaults()
    {
        SeedCatalog(out var phoneModel, out _);
        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = 1,
            ModelId = phoneModel.Id,
            Price = 500,
            IMEI1 = TestDataHelpers.GenerateImei(),
            IsSecondHand = true,
            TestPeriodDays = 15,
            HasGuarantee = true,
            GuaranteeCorporation = "  Premium Care  ",
        };

        var result = await _service.CreatePhoneAsync(input);

        Assert.True(result.Succeeded);
        var phone = await Context.Phones.FirstAsync(p => p.Id == result.EntityId);
        Assert.NotNull(phone.ProductNavigation.SecondHandProfile);
        Assert.Equal(15, phone.ProductNavigation.SecondHandProfile!.TestPeriodDays);
        Assert.Equal("Premium Care", phone.ProductNavigation.GuaranteeProfile!.Corporation);
        Assert.Equal(DateTime.Today.AddYears(1), phone.ProductNavigation.GuaranteeProfile.ExpirationDate);
    }

    // ── CreateGlassesAsync ────────────────────────────────────

    [Fact]
    public async Task CreateGlassesAsync_creates_exact_count_with_shared_price_distinct_barcodes_and_fits()
    {
        SeedCatalog(out var phoneModel, out _);
        var supplierPerson = new Person { FirstName = "Supplier", LastName = "Two", PhoneNumber = "09120000010" };
        Context.People.Add(supplierPerson);
        Context.SaveChanges();
        var supplier = new Seller { PersonId = supplierPerson.Id, EntityType = SellerEntityType.Real };
        Context.Sellers.Add(supplier);
        Context.SaveChanges();
        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            SellerId = supplier.Id,
            CompatibleModelIds = [phoneModel.Id], GlassManufacturerId = 1, Price = 100, ProfitPercent = 25, Count = 3
        };

        var result = await _service.CreateGlassesAsync(input);

        Assert.True(result.Succeeded);
        var products = await Context.Products.Include(p => p.GlassProfile).ThenInclude(g => g!.ModelFits).ToListAsync();
        var glassModel = Assert.Single(Context.Models.Where(m => m.CategoryId == Context.Categories.First(c => c.Name == "Glass").Id && m.ManufacturerId == 1 && m.Name == "iPhone 16 Glass"));

        Assert.Equal(3, products.Count);
        Assert.All(products, p => Assert.Equal(125, p.Price));
        var purchases = await Context.Transactions.Where(t => t.Direction == TransactionDirection.Buy).ToListAsync();
        Assert.Equal(3, purchases.Count);
        Assert.All(purchases, t => Assert.Equal(100, t.FinishedPrice));
        Assert.All(purchases, t =>
        {
            Assert.Equal(DateTime.Today, t.Date.Date);
            Assert.NotEqual(TimeSpan.Zero, t.Date.TimeOfDay);
        });
        Assert.All(purchases, t => Assert.Equal(supplier.Id, t.SellerId));
        var shopCustomerId = ZoneMobileCustomerId();
        Assert.All(purchases, t => Assert.Equal(shopCustomerId, t.CustomerId));
        Assert.All(products, p => Assert.Equal(glassModel.Id, p.ModelId));
        Assert.Equal(3, products.Select(p => p.Barcode).Distinct().Count());
        Assert.All(products, p => Assert.Equal(12, p.Barcode.Length));
        Assert.All(products, p => Assert.NotNull(p.GlassProfile));
        Assert.All(products, p => Assert.Single(p.GlassProfile!.ModelFits));
        Assert.All(products, p => Assert.Equal(phoneModel.Id, p.GlassProfile!.ModelFits.Single().ModelId));
    }

    [Fact]
    public async Task CreateGlassesAsync_uses_integer_paid_price_and_allows_profit_over_100_percent()
    {
        SeedCatalog(out var phoneModel, out _);

        var result = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            SellerId = 1,
            CompatibleModelIds = [phoneModel.Id],
            GlassManufacturerId = 1,
            Price = 10,
            ProfitPercent = 200,
            Count = 1,
        });

        Assert.True(result.Succeeded);
        var product = Assert.Single(await Context.Products.ToListAsync());
        Assert.Equal(30, product.Price);
        var purchase = Assert.Single(await Context.Transactions.Where(t => t.Direction == TransactionDirection.Buy).ToListAsync());
        Assert.Equal(10, purchase.FinishedPrice);
        Assert.Equal(DateTime.Today, purchase.Date.Date);
        Assert.NotEqual(TimeSpan.Zero, purchase.Date.TimeOfDay);
    }

    [Fact]
    public async Task CreateGlassesAsync_uses_profit_amount_over_percent()
    {
        SeedCatalog(out var phoneModel, out _);
        var result = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            SellerId = 1,
            CompatibleModelIds = [phoneModel.Id], GlassManufacturerId = 1, Price = 100, ProfitPercent = 50, ProfitAmount = 20, Count = 2
        });

        Assert.True(result.Succeeded);
        Assert.Equal(2, await Context.Products.CountAsync());
        Assert.All(await Context.Products.ToListAsync(), p => Assert.Equal(120, p.Price));
    }

    [Fact]
    public async Task CreateGlassesAsync_accepts_count_without_an_upper_cap()
    {
        SeedCatalog(out var phoneModel, out _);

        var one = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            SellerId = 1,
            CompatibleModelIds = [phoneModel.Id], GlassManufacturerId = 1, Price = 10, Count = 1
        });
        Assert.True(one.Succeeded);
        Assert.Single(await Context.Products.ToListAsync());

        var fiveHundredAndOne = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            SellerId = 1,
            CompatibleModelIds = [phoneModel.Id], GlassManufacturerId = 1, Price = 10, Count = 501
        });
        Assert.True(fiveHundredAndOne.Succeeded);
        Assert.Equal(502, await Context.Products.CountAsync());
    }

    [Fact]
    public async Task CreateGlassesAsync_rejects_non_positive_count()
    {
        SeedCatalog(out var phoneModel, out _);

        var result = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            CompatibleModelIds = [phoneModel.Id], GlassManufacturerId = 1, Price = 10, Count = 0
        });

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel.Count), result.ErrorField);
        Assert.Empty(await Context.Products.ToListAsync());
    }

    [Fact]
    public async Task CreateGlassesAsync_accepts_phones_from_several_manufacturers_and_names_the_glass_by_all_of_them()
    {
        SeedCatalog(out var phoneModel, out _);
        var otherManufacturer = new Manufacturer { Name = "Samsung" };
        Context.Manufacturers.Add(otherManufacturer);
        Context.SaveChanges();
        var otherModel = new Model
        {
            ManufacturerId = otherManufacturer.Id,
            CategoryId = Context.Categories.First(c => c.Name == "Phone").Id,
            Name = "Galaxy S24"
        };
        Context.Models.Add(otherModel);
        Context.SaveChanges();

        var result = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            SellerId = 1,
            CompatibleModelIds = [phoneModel.Id, otherModel.Id],
            GlassManufacturerId = 1,
            Price = 10,
            Count = 2
        });

        Assert.True(result.Succeeded);
        var glasses = await Context.Glasses.Include(g => g.ModelFits).ToListAsync();
        Assert.Equal(2, glasses.Count);
        Assert.All(glasses, glass =>
        {
            Assert.Equal(2, glass.ModelFits.Count);
            Assert.Contains(glass.ModelFits, fit => fit.ModelId == phoneModel.Id);
            Assert.Contains(glass.ModelFits, fit => fit.ModelId == otherModel.Id);
        });
        Assert.Single(Context.Models.Where(m => m.Name == "Galaxy S24 / iPhone 16 Glass"));
    }
    [Fact]
    public async Task CreateGlassesAsync_rejects_disallowed_model_category()
    {
        SeedCatalog(out _, out var appleIdModel);

        var result = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            CompatibleModelIds = [appleIdModel.Id], GlassManufacturerId = 1, Price = 10, Count = 2
        });

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel.CompatibleModelIds), result.ErrorField);
        Assert.Empty(await Context.Products.ToListAsync());
    }

    [Fact]
    public async Task CreateGlassesAsync_rejects_unknown_phone_id()
    {
        SeedCatalog(out var phoneModel, out _);

        var result = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            SellerId = 1,
            CompatibleModelIds = [phoneModel.Id, 999],
            GlassManufacturerId = 1,
            Price = 10,
            Count = 2
        });

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel.CompatibleModelIds), result.ErrorField);
        Assert.Empty(await Context.Products.ToListAsync());
    }

    [Fact]
    public async Task CreateGlassesAsync_rejects_an_empty_phone_list()
    {
        SeedCatalog(out _, out _);

        var result = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            SellerId = 1,
            CompatibleModelIds = [],
            GlassManufacturerId = 1,
            Price = 10,
            Count = 1
        });

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel.CompatibleModelIds), result.ErrorField);
        Assert.Empty(await Context.Products.ToListAsync());
    }

    [Fact]
    public async Task CreateGlassesAsync_collapses_duplicate_phone_ids_into_one_fit()
    {
        SeedCatalog(out var phoneModel, out _);

        var result = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            SellerId = 1,
            CompatibleModelIds = [phoneModel.Id, phoneModel.Id],
            GlassManufacturerId = 1,
            Price = 10,
            Count = 1
        });

        Assert.True(result.Succeeded);
        var glass = await Context.Glasses.Include(g => g.ModelFits).SingleAsync();
        Assert.Single(glass.ModelFits);
        Assert.Single(Context.Models.Where(m => m.Name == "iPhone 16 Glass"));
    }

    [Fact]
    public async Task CreateGlassesAsync_rejects_a_valid_phone_mixed_with_a_disallowed_model_without_writing_rows()
    {
        SeedCatalog(out var phoneModel, out var appleIdModel);

        var result = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            SellerId = 1,
            CompatibleModelIds = [phoneModel.Id, appleIdModel.Id],
            GlassManufacturerId = 1,
            Price = 10,
            Count = 2
        });

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel.CompatibleModelIds), result.ErrorField);
        Assert.Empty(await Context.Products.ToListAsync());
    }
    [Fact]
    public async Task CreateAppleIdAsync_creates_apple_id_and_returns_entity_id()
    {
        SeedCatalog(out _, out var appleIdModel);
        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel
        {
            SellerId = 1,
            Price = 99,
            Email = "new@example.com",
            Password = "secret123",
            Notes = "note",
        };

        var result = await _service.CreateAppleIdAsync(input);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.EntityId);
        var appleId = await Context.AppleIds.FirstAsync(a => a.Id == result.EntityId);
        Assert.Equal("new@example.com", appleId.Email);
        Assert.Equal("secret123", appleId.Password);
        Assert.Equal("note", appleId.Notes);
        var purchase = Assert.Single(Context.Transactions.Where(transaction => transaction.ProductId == appleId.ProductId));
        Assert.Equal(TransactionDirection.Buy, purchase.Direction);
        Assert.Equal(1, purchase.SellerId);
        Assert.Equal(ZoneMobileCustomerId(), purchase.CustomerId);
    }

    [Fact]
    public async Task CreateAppleIdAsync_rejects_duplicate_email()
    {
        SeedCatalog(out _, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        product = Context.Products.First(p => p.Id == product.Id);
        Context.AppleIds.Add(new AppleId { ProductId = product.Id, Email = "dupe@example.com", Password = "secret" });
        Context.SaveChanges();

        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel
        {
            SellerId = 1,
            Price = 99,
            Email = "dupe@example.com",
            Password = "secret123",
        };

        var result = await _service.CreateAppleIdAsync(input);

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel.Email), result.ErrorField);
    }

    // ── CreateModelAsync: creates a missing category ────────

    [Fact]
    public async Task CreateModelAsync_creates_missing_category()
    {
        var manufacturer = new Manufacturer { Name = "Apple" };
        Context.Manufacturers.Add(manufacturer);
        var appleIdCategory = new Category { Name = "AppleId" };
        Context.Categories.Add(appleIdCategory);
        Context.SaveChanges();

        var result = await _service.CreateModelAsync(manufacturer.Id, "Pixel 9", "SmartWatch");

        Assert.True(result.Succeeded);
        var model = Context.Models.Single(item => item.Id == result.Option!.Id);
        Assert.Equal("SmartWatch", Context.Categories.Single(category => category.Id == model.CategoryId).Name);
    }

    [Fact]
    public async Task CreateAppleIdAsync_creates_AppleId_category_when_missing()
    {
        var manufacturer = new Manufacturer { Name = "Apple" };
        Context.Manufacturers.Add(manufacturer);
        var phoneCategory = new Category { Name = "Phone" };
        Context.Categories.Add(phoneCategory);
        Context.SaveChanges();
        // Note: "AppleId" category intentionally absent.

        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel
        {
            SellerId = 1,
            Price = 99,
            Email = "new@example.com",
            Password = "secret123",
        };

        var result = await _service.CreateAppleIdAsync(input);

        Assert.True(result.Succeeded);
        Assert.Single(Context.Categories, c => c.Name == "AppleId");
    }

    // ── CreatePhoneAsync: unknown ManufacturerId ─────────

    [Fact]
    public async Task CreatePhoneAsync_rejects_unknown_manufacturer()
    {
        SeedCatalog(out var phoneModel, out _);
        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel
        {
            ManufacturerId = 999,
            ModelId = phoneModel.Id,
            Price = 999,
            IMEI1 = TestDataHelpers.GenerateImei(),
        };

        var result = await _service.CreatePhoneAsync(input);

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel.ManufacturerId), result.ErrorField);
    }

    // ── CreatePhoneAsync: model belongs to another manufacturer ──

    [Fact]
    public async Task CreatePhoneAsync_rejects_model_from_another_manufacturer()
    {
        SeedCatalog(out var phoneModel, out _);
        var otherManufacturer = new Manufacturer { Name = "Samsung" };
        Context.Manufacturers.Add(otherManufacturer);
        Context.SaveChanges();
        var otherModel = new Model { ManufacturerId = otherManufacturer.Id, CategoryId = Context.Categories.First(c => c.Name == "Phone").Id, Name = "Galaxy S24" };
        Context.Models.Add(otherModel);
        Context.SaveChanges();

        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel
        {
            ManufacturerId = 1,
            ModelId = otherModel.Id,
            Price = 999,
            IMEI1 = TestDataHelpers.GenerateImei(),
        };

        var result = await _service.CreatePhoneAsync(input);

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel.ModelId), result.ErrorField);
    }

    // ── CreatePhoneAsync: unknown ColorId ────────────────

    [Fact]
    public async Task CreatePhoneAsync_rejects_unknown_color()
    {
        SeedCatalog(out var phoneModel, out _);
        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel
        {
            ManufacturerId = 1,
            ModelId = phoneModel.Id,
            Price = 999,
            IMEI1 = TestDataHelpers.GenerateImei(),
            ColorId = 999,
        };

        var result = await _service.CreatePhoneAsync(input);

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel.ColorId), result.ErrorField);
    }

    // ── CreateAppleIdAsync: implicit model created once ──

    [Fact]
    public async Task CreateAppleIdAsync_creates_implicit_model_once_for_two_emails()
    {
        SeedCatalog(out _, out _);
        var input1 = new MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel
        {
            SellerId = 1,
            Price = 99,
            Email = "first@example.com",
            Password = "secret123",
        };
        var input2 = new MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel
        {
            SellerId = 1,
            Price = 99,
            Email = "second@example.com",
            Password = "secret456",
        };

        var result1 = await _service.CreateAppleIdAsync(input1);
        var result2 = await _service.CreateAppleIdAsync(input2);

        Assert.True(result1.Succeeded);
        Assert.True(result2.Succeeded);
        var appleIdCategory = Context.Categories.First(c => c.Name == "AppleId");
        var appleManufacturer = Context.Manufacturers.First(m => m.Name == "Apple");
        Assert.Single(Context.Models.Where(m => m.ManufacturerId == appleManufacturer.Id && m.CategoryId == appleIdCategory.Id && m.Name == "iPhone"));
    }

    // ── CreateAppleIdAsync: duplicate email case-insensitive ──

    [Fact]
    public async Task CreateAppleIdAsync_rejects_duplicate_email_case_insensitive()
    {
        SeedCatalog(out _, out _);
        Context.AppleIds.Add(new AppleId { ProductId = TestDataHelpers.CreateProduct(Context).Id, Email = "Dupe@Example.com", Password = "secret" });
        Context.SaveChanges();

        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel
        {
            Price = 99,
            Email = "dupe@example.com",
            Password = "secret123",
        };

        var result = await _service.CreateAppleIdAsync(input);

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel.Email), result.ErrorField);
    }

    // ── CreatePhoneAsync: barcode length ─────────────────

    [Fact]
    public async Task CreatePhoneAsync_success_barcode_length_is_12()
    {
        SeedCatalog(out var phoneModel, out _);
        var input = new MobileShop.Models.ViewModels.Web.BindModels.CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = 1,
            ModelId = phoneModel.Id,
            Price = 999,
            IMEI1 = TestDataHelpers.GenerateImei(),
        };

        var result = await _service.CreatePhoneAsync(input);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.EntityId);
        var product = Context.Products.First(p => p.Id == result.EntityId);
        Assert.Equal(12, product.Barcode.Length);
    }

    // ── PartNumber list/create ──────────────────────────

    [Fact]
    public async Task GetPartNumbersAsync_returns_only_part_numbers_for_the_given_model()
    {
        SeedCatalog(out var phoneModel13, out _);
        var phoneCategory = Context.Categories.First(c => c.Name == "Phone");
        var samsung = new Manufacturer { Name = "Samsung" };
        Context.Manufacturers.Add(samsung);
        Context.SaveChanges();
        var phoneModelGalaxy = new Model { ManufacturerId = samsung.Id, CategoryId = phoneCategory.Id, Name = "Galaxy S24" };
        Context.Models.Add(phoneModelGalaxy);
        Context.SaveChanges();

        Context.PartNumbers.AddRange(
            new PartNumber { ModelId = phoneModel13.Id, Code = "MQ0K3LL/A", SupportsDualSim = true, SupportsEsim = false },
            new PartNumber { ModelId = phoneModelGalaxy.Id, Code = "SM-S921B", SupportsDualSim = false, SupportsEsim = false });
        Context.SaveChanges();

        var options = await _service.GetPartNumbersAsync(phoneModel13.Id);

        Assert.Single(options);
        Assert.Contains(options, o => o.Name == "MQ0K3LL/A");
        Assert.DoesNotContain(options, o => o.Name == "SM-S921B");
    }

    [Fact]
    public async Task GetPartNumbersAsync_returns_empty_for_model_with_no_part_numbers()
    {
        SeedCatalog(out var phoneModel, out _);

        var options = await _service.GetPartNumbersAsync(phoneModel.Id);

        Assert.Empty(options);
    }

    [Fact]
    public async Task CreatePartNumberAsync_creates_and_returns_new_option()
    {
        SeedCatalog(out var phoneModel, out _);
        Assert.False(Context.PartNumbers.Any(pn => pn.ModelId == phoneModel.Id));

        var result = await _service.CreatePartNumberAsync(phoneModel.Id, "  MQ0K3LL/A  ", supportsDualSim: true, supportsEsim: false);

        Assert.True(result.Succeeded);
        Assert.Equal(200, result.StatusCode);
        Assert.NotNull(result.Option);
        Assert.Equal("MQ0K3LL/A", result.Option!.Name);

        var partNumber = Context.PartNumbers.First(pn => pn.Id == result.Option.Id);
        Assert.Equal(phoneModel.Id, partNumber.ModelId);
        Assert.True(partNumber.SupportsDualSim);
        Assert.False(partNumber.SupportsEsim);
    }

    [Fact]
    public async Task CreatePartNumberAsync_returns_existing_option_on_duplicate()
    {
        SeedCatalog(out var phoneModel, out _);
        Context.PartNumbers.Add(new PartNumber
        {
            ModelId = phoneModel.Id,
            Code = "MQ0K3LL/A",
            SupportsDualSim = true,
            SupportsEsim = false
        });
        Context.SaveChanges();

        var result = await _service.CreatePartNumberAsync(phoneModel.Id, "MQ0K3LL/A", supportsDualSim: true, supportsEsim: false);

        Assert.True(result.Succeeded);
        Assert.Equal(200, result.StatusCode);
        Assert.NotNull(result.Option);
        Assert.Equal(1, Context.PartNumbers.Count());
    }

    [Fact]
    public async Task CreatePartNumberAsync_returns_404_for_unknown_model()
    {
        var result = await _service.CreatePartNumberAsync(999, "CH/ZAA", supportsDualSim: true, supportsEsim: true);

        Assert.False(result.Succeeded);
        Assert.Equal(404, result.StatusCode);
        Assert.Equal("Model not found.", result.Error);
    }

    [Fact]
    public async Task CreatePartNumberAsync_rejects_blank_code()
    {
        SeedCatalog(out var phoneModel, out _);

        var result = await _service.CreatePartNumberAsync(phoneModel.Id, "   ", supportsDualSim: true, supportsEsim: true);

        Assert.False(result.Succeeded);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal("Code is required.", result.Error);
    }

    [Fact]
    public async Task CreatePhoneAsync_computes_large_finished_price_exactly()
    {
        SeedCatalog(out var phoneModel, out _);

        var result = await _service.CreatePhoneAsync(new CreatePhoneInputModel
        {
            SellerId = 1,
            ModelId = phoneModel.Id,
            ManufacturerId = phoneModel.ManufacturerId,
            Price = 2_000_000_000L,
            ProfitPercent = 25m,
            IMEI1 = TestDataHelpers.GenerateImei()
        });

        Assert.True(result.Succeeded);
        var phone = Context.Phones.Single(p => p.Id == result.EntityId);
        Assert.Equal(2_500_000_000L, phone.ProductNavigation.Price);
    }

    [Fact]
    public async Task CreatePhoneAsync_accepts_long_max_price()
    {
        SeedCatalog(out var phoneModel, out _);

        var result = await _service.CreatePhoneAsync(new CreatePhoneInputModel
        {
            ModelId = phoneModel.Id,
            ManufacturerId = phoneModel.ManufacturerId,
            SellerId = 1,
            Price = long.MaxValue,
            IMEI1 = TestDataHelpers.GenerateImei()
        });

        Assert.True(result.Succeeded);
        Assert.Equal(long.MaxValue, Context.Products.Single().Price);
    }

    [Fact]
    public async Task CreateAppleIdAsync_accepts_long_max_price()
    {
        SeedCatalog(out _, out _);

        var result = await _service.CreateAppleIdAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel
        {
            SellerId = 1,
            Price = long.MaxValue,
            Email = "limit@example.com",
            Password = "password",
        });

        Assert.True(result.Succeeded);
        Assert.Equal(long.MaxValue, Context.Products.Single().Price);
    }

    [Fact]
    public async Task CreateAppleIdAsync_rejects_computed_price_above_money_limit_without_writing()
    {
        SeedCatalog(out _, out _);

        var result = await _service.CreateAppleIdAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel
        {
            Price = MoneyLimits.MaxRials - 1,
            ProfitPercent = 1m,
            Email = "computed-limit@example.com",
            Password = "password",
        });

        Assert.False(result.Succeeded);
        Assert.Equal("The price is too large.", result.Message);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreateAppleIdInputModel.Price), result.ErrorField);
        Assert.Empty(Context.Products);
        Assert.Empty(Context.AppleIds);
    }

    [Fact]
    public async Task CreateGlassesAsync_rejects_computed_price_above_money_limit_without_writing_any_rows()
    {
        SeedCatalog(out var phoneModel, out _);

        var result = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            CompatibleModelIds = [phoneModel.Id],
            GlassManufacturerId = 1,
            Price = MoneyLimits.MaxRials,
            ProfitPercent = 1m,
            Count = 3,
        });

        Assert.False(result.Succeeded);
        Assert.Equal("The price is too large.", result.Message);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel.Price), result.ErrorField);
        Assert.Empty(Context.Products);
        Assert.Empty(Context.Glasses);
        Assert.Equal(2, Context.Models.Count());
    }

    [Fact]
    public async Task CreateGlassesAsync_rejects_decimal_overflow_in_computed_price_instead_of_throwing()
    {
        SeedCatalog(out var phoneModel, out _);

        var result = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            CompatibleModelIds = [phoneModel.Id],
            GlassManufacturerId = 1,
            Price = MoneyLimits.MaxRials,
            ProfitPercent = decimal.MaxValue,
            Count = 1,
        });

        Assert.False(result.Succeeded);
        Assert.Equal("The price is too large.", result.Message);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel.Price), result.ErrorField);
        Assert.Empty(Context.Products);
        Assert.Empty(Context.Glasses);
        Assert.Equal(2, Context.Models.Count());
    }

    [Fact]
    public async Task CreateGlassesAsync_stores_large_valid_finished_price_for_every_product()
    {
        SeedCatalog(out var phoneModel, out _);

        var result = await _service.CreateGlassesAsync(new MobileShop.Models.ViewModels.Web.BindModels.CreateGlassInputModel
        {
            SellerId = 1,
            CompatibleModelIds = [phoneModel.Id],
            GlassManufacturerId = 1,
            Price = 2_000_000_000L,
            ProfitPercent = 25m,
            Count = 3,
        });

        Assert.True(result.Succeeded);
        var products = await Context.Products.ToListAsync();
        Assert.Equal(3, products.Count);
        Assert.All(products, product => Assert.Equal(2_500_000_000L, product.Price));
    }

    [Fact]
    public async Task CreateTabletAsync_creates_tablet_with_price_guarantee_and_second_hand()
    {
        var manufacturer = new Manufacturer { Name = "Samsung" }; var category = new Category { Name = "Tablet" }; Context.Manufacturers.Add(manufacturer); Context.Categories.Add(category); Context.SaveChanges();
        var model = new Model { ManufacturerId = manufacturer.Id, CategoryId = category.Id, Name = "Tab S10" }; Context.Models.Add(model); Context.SaveChanges();
        var result = await _service.CreateTabletAsync(new CreateTabletInputModel { SellerId = 1, ManufacturerId = manufacturer.Id, ModelId = model.Id, Price = 1_000_000, ProfitPercent = 10, IsSecondHand = true, SecondHandNotes = "Minor wear", HasGuarantee = true, GuaranteeCorporation = "Samsung" });
        Assert.True(result.Succeeded); var tablet = await Context.Tablets.Include(x => x.ProductNavigation).SingleAsync(); Assert.Equal(result.EntityId, tablet.ProductId); Assert.Equal(1_100_000, tablet.ProductNavigation.Price); Assert.Equal("Minor wear", tablet.ProductNavigation.SecondHandProfile!.Notes); Assert.Equal("Samsung", tablet.ProductNavigation.GuaranteeProfile!.Corporation);
    }

    [Fact]
    public async Task CreateDeviceAsync_records_one_buy_transaction_for_each_created_device()
    {
        var manufacturer = new Manufacturer { Name = "Samsung" };
        var categories = new[]
        {
            new Category { Name = "Tablet" },
            new Category { Name = "SmartWatch" },
            new Category { Name = "Laptop" },
        };
        Context.Manufacturers.Add(manufacturer);
        Context.Categories.AddRange(categories);
        Context.SaveChanges();

        var models = categories.Select(category => new Model
        {
            ManufacturerId = manufacturer.Id,
            CategoryId = category.Id,
            Name = $"{category.Name} model",
        }).ToArray();
        Context.Models.AddRange(models);
        Context.SaveChanges();

        await _service.CreateTabletAsync(new CreateTabletInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id, ModelId = models[0].Id, Price = 1000,
        });
        await _service.CreateSmartWatchAsync(new CreateSmartWatchInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id, ModelId = models[1].Id, Price = 2000,
        });
        var cpu = await _service.CreateCpuAsync("Core i5");
        var gpu = await _service.CreateGpuAsync("Integrated");
        await _service.CreateLaptopAsync(new CreateLaptopInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id, ModelId = models[2].Id, Price = 3000,
            CpuId = cpu.Option!.Id, GpuId = gpu.Option!.Id, DisplaySize = 15.6m,
        });

        var purchases = await Context.Transactions.OrderBy(transaction => transaction.ProductId).ToListAsync();
        Assert.Equal(3, purchases.Count);
        Assert.All(purchases, transaction => Assert.Equal(TransactionDirection.Buy, transaction.Direction));
        Assert.All(purchases, transaction => Assert.Equal(1, transaction.SellerId));
        var shopCustomerId = ZoneMobileCustomerId();
        Assert.All(purchases, transaction => Assert.Equal(shopCustomerId, transaction.CustomerId));
        Assert.Equal([1000, 2000, 3000], purchases.Select(transaction => transaction.FinishedPrice));
        Assert.Equal(3, purchases.Select(transaction => transaction.ProductId).Distinct().Count());
    }

    [Fact]
    public async Task GetInventoryRowsAsync_includes_new_device_types()
    {
        var manufacturer = new Manufacturer { Name = "Test" }; Context.Manufacturers.Add(manufacturer); var categories = new[] { new Category { Name = "Tablet" }, new Category { Name = "SmartWatch" }, new Category { Name = "Laptop" } }; Context.Categories.AddRange(categories); Context.SaveChanges();
        var models = categories.Select((c, i) => new Model { ManufacturerId = manufacturer.Id, CategoryId = c.Id, Name = $"Device {i}" }).ToArray(); Context.Models.AddRange(models); Context.SaveChanges();
        var cpu = new Cpu { Name = "CPU" }; var gpu = new Gpu { Name = "GPU" }; Context.Cpus.Add(cpu); Context.Gpus.Add(gpu); Context.SaveChanges();
        Context.Tablets.Add(new Tablet { ProductNavigation = new Product { ModelId = models[0].Id, Barcode = "TAB001", Price = 1 } }); Context.SmartWatches.Add(new SmartWatch { ProductNavigation = new Product { ModelId = models[1].Id, Barcode = "WATCH001", Price = 2 } }); Context.Laptops.Add(new Laptop { ProductNavigation = new Product { ModelId = models[2].Id, Barcode = "LAP001", Price = 3 }, CpuId = cpu.Id, GpuId = gpu.Id, DisplaySize = 15.6m }); Context.SaveChanges();
        var rows = await _service.GetInventoryRowsAsync(); Assert.Contains(rows, r => r.Type == "Tablet"); Assert.Contains(rows, r => r.Type == "Smart Watch"); Assert.Contains(rows, r => r.Type == "Laptop");
    }
    [Fact]
    public async Task GetDetailsAsync_projects_laptop_specifications_and_notes()
    {
        var manufacturer = new Manufacturer { Name = "Lenovo" }; var category = new Category { Name = "Laptop" }; var cpu = new Cpu { Name = "Core Ultra 7" }; var gpu = new Gpu { Name = "RTX 4060" }; Context.Manufacturers.Add(manufacturer); Context.Categories.Add(category); Context.Cpus.Add(cpu); Context.Gpus.Add(gpu); Context.SaveChanges(); var model = new Model { ManufacturerId = manufacturer.Id, CategoryId = category.Id, Name = "ThinkPad" }; Context.Models.Add(model); Context.SaveChanges();
        var laptop = new Laptop { CpuId = cpu.Id, GpuId = gpu.Id, DisplaySize = 16m, Notes = "Business", ProductNavigation = new Product { ModelId = model.Id, Barcode = "LAPDETAIL", Price = 10 } }; Context.Laptops.Add(laptop); Context.SaveChanges(); var details = await _service.GetDetailsAsync(laptop.Id, "laptop");
        Assert.NotNull(details); Assert.Equal("Core Ultra 7", details!.Cpu); Assert.Equal("RTX 4060", details.Gpu); Assert.Equal(16m, details.DisplaySize); Assert.Equal("Business", details.Notes);
    }

    [Fact]
    public async Task Accessory_creation_creates_bulk_rows_with_unique_barcodes_and_finished_price()
    {
        var manufacturer = new Manufacturer { Name = "Accessory Co" };
        var phoneManufacturer = new Manufacturer { Name = "Phone Co" };
        Context.Manufacturers.AddRange(manufacturer, phoneManufacturer);
        var categories = new[]
        {
            new Category { Name = "Cable" }, new Category { Name = "Charger" }, new Category { Name = "PowerBank" },
            new Category { Name = "PortableStorage" }, new Category { Name = "Case" }, new Category { Name = "Phone" }
        };
        Context.Categories.AddRange(categories);
        Context.SaveChanges();
        var cableModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = categories[0].Id, Name = "C-C Cable" };
        var chargerModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = categories[1].Id, Name = "65W Charger" };
        var powerBankModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = categories[2].Id, Name = "20K Power Bank" };
        var storageModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = categories[3].Id, Name = "USB SSD" };
        var phoneModel = new Model { ManufacturerId = phoneManufacturer.Id, CategoryId = categories[5].Id, Name = "Phone X" };
        Context.Models.AddRange(cableModel, chargerModel, powerBankModel, storageModel, phoneModel);
        var capacity = new StorageCapacity { Gb = 512 };
        Context.StorageCapacities.Add(capacity);
        Context.SaveChanges();

        var cable = await _service.CreateCablesAsync(new CreateCableInputModel { SellerId = 1, ManufacturerId = manufacturer.Id, ModelId = cableModel.Id, Connector1Id = ConnectorTestData.UsbC, Connector2Id = ConnectorTestData.UsbC, Length = 1.5m, Price = 1000, ProfitPercent = 10, Count = 2 });
        var charger = await _service.CreateChargersAsync(new CreateChargerInputModel { SellerId = 1, ManufacturerId = manufacturer.Id, ModelId = chargerModel.Id, Wattage = 65, Pd = true, PortCount = 2, Price = 2000, ProfitAmount = 500, Count = 2 });
        var powerBank = await _service.CreatePowerBanksAsync(new CreatePowerBankInputModel { SellerId = 1, ManufacturerId = manufacturer.Id, ModelId = powerBankModel.Id, CapacityMah = 20000, MaxWattage = 30, PortCount = 2, PortTypes = [ConnectorTestData.UsbC, ConnectorTestData.UsbA], Pd = true, Price = 3000, Count = 2 });
        var storage = await _service.CreatePortableStoragesAsync(new CreatePortableStorageInputModel { SellerId = 1, ManufacturerId = manufacturer.Id, ModelId = storageModel.Id, StorageKind = StorageKind.Ssd, StorageCapacityId = capacity.Id, Speed = 1000, Price = 4000, Count = 2 });
        var @case = await _service.CreateCasesAsync(new CreateCaseInputModel { SellerId = 1, ManufacturerId = manufacturer.Id, CompatibleModelIds = [phoneModel.Id], Price = 5000, ProfitPercent = 10, Count = 2 });

        Assert.True(cable.Succeeded);
        Assert.True(charger.Succeeded);
        Assert.True(powerBank.Succeeded);
        Assert.True(storage.Succeeded);
        Assert.True(@case.Succeeded);
        Assert.Equal(10, Context.Products.Count());
        Assert.Equal(10, Context.Transactions.Count(t => t.Direction == TransactionDirection.Buy));
        Assert.Equal(10, Context.Products.Select(p => p.Barcode).Distinct().Count());
        Assert.All(Context.Transactions, transaction => Assert.Equal(1, transaction.SellerId));
        var shopCustomerId = ZoneMobileCustomerId();
        Assert.All(Context.Transactions, transaction => Assert.Equal(shopCustomerId, transaction.CustomerId));
        Assert.All(Context.Products, product => Assert.True(product.Price >= 1000));
        Assert.Equal(2, Context.CaseModelFits.Count());
    }

    [Fact]
    public async Task GetInventoryRowsAsync_and_GetDetailsAsync_include_accessory_types_and_specs()
    {
        var manufacturer = new Manufacturer { Name = "Accessory Co" };
        var phoneManufacturer = new Manufacturer { Name = "Phone Co" };
        Context.Manufacturers.AddRange(manufacturer, phoneManufacturer);
        var categories = new[]
        {
            new Category { Name = "Cable" }, new Category { Name = "Charger" }, new Category { Name = "PowerBank" },
            new Category { Name = "PortableStorage" }, new Category { Name = "Case" }, new Category { Name = "Phone" }
        };
        Context.Categories.AddRange(categories);
        Context.SaveChanges();
        var cableModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = categories[0].Id, Name = "Cable" };
        var chargerModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = categories[1].Id, Name = "Charger" };
        var powerBankModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = categories[2].Id, Name = "Power Bank" };
        var storageModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = categories[3].Id, Name = "Storage" };
        var phoneModel = new Model { ManufacturerId = phoneManufacturer.Id, CategoryId = categories[5].Id, Name = "Phone X" };
        Context.Models.AddRange(cableModel, chargerModel, powerBankModel, storageModel, phoneModel);
        var capacity = new StorageCapacity { Gb = 256 };
        Context.StorageCapacities.Add(capacity);
        Context.SaveChanges();
        await _service.CreateCablesAsync(new CreateCableInputModel { SellerId = 1, ManufacturerId = manufacturer.Id, ModelId = cableModel.Id, Connector1Id = ConnectorTestData.UsbC, Connector2Id = ConnectorTestData.Hdmi, Length = 2, Price = 100 });
        await _service.CreateChargersAsync(new CreateChargerInputModel { SellerId = 1, ManufacturerId = manufacturer.Id, ModelId = chargerModel.Id, Wattage = 45, Pd = true, PortCount = 1, Price = 100 });
        await _service.CreatePowerBanksAsync(new CreatePowerBankInputModel { SellerId = 1, ManufacturerId = manufacturer.Id, ModelId = powerBankModel.Id, CapacityMah = 10000, MaxWattage = 20, PortCount = 2, PortTypes = [ConnectorTestData.UsbC, ConnectorTestData.Hdmi], Pd = false, Price = 100 });
        await _service.CreatePortableStoragesAsync(new CreatePortableStorageInputModel { SellerId = 1, ManufacturerId = manufacturer.Id, ModelId = storageModel.Id, StorageKind = StorageKind.UsbFlash, StorageCapacityId = capacity.Id, Speed = 200, Price = 100 });
        var caseResult = await _service.CreateCasesAsync(new CreateCaseInputModel { SellerId = 1, ManufacturerId = manufacturer.Id, CompatibleModelIds = [phoneModel.Id], Price = 100 });
        var rows = await _service.GetInventoryRowsAsync();
        Assert.Contains(rows, row => row.Type == "Cable");
        Assert.Contains(rows, row => row.Type == "Charger");
        Assert.Contains(rows, row => row.Type == "Power Bank");
        Assert.Contains(rows, row => row.Type == "Portable Storage");
        Assert.Contains(rows, row => row.Type == "Case");

        var cableId = Context.Products.Single(p => p.CableProfile != null).Id;
        var cableDetails = await _service.GetDetailsAsync(cableId, "cable");
        Assert.NotNull(cableDetails);
        Assert.Equal("USB-C", cableDetails!.Connector1Name);
        Assert.Equal(2m, cableDetails.CableLength);

        var caseDetails = await _service.GetDetailsAsync(caseResult.EntityId!.Value, "case");
        Assert.NotNull(caseDetails);
        Assert.Contains("Phone X", caseDetails!.CompatibleModels);

        var powerBank = Context.Products.Single(product => product.PowerBankProfile != null);
        var powerBankDetails = await _service.GetDetailsAsync(powerBank.Id, "powerbank");
        Assert.NotNull(powerBankDetails);
        Assert.Equal(["USB-C", "HDMI"], powerBankDetails!.PortTypes);
    }

    [Fact]
    public async Task CreatePowerBanksAsync_maps_connector_ids_in_port_order_and_rejects_invalid_ids_or_count_mismatch()
    {
        var manufacturer = new Manufacturer { Name = "Power Co" };
        var category = new Category { Name = "PowerBank" };
        Context.Manufacturers.Add(manufacturer);
        Context.Categories.Add(category);
        Context.SaveChanges();
        var model = new Model { ManufacturerId = manufacturer.Id, CategoryId = category.Id, Name = "Brick 20K" };
        Context.Models.Add(model);
        Context.SaveChanges();

        var created = await _service.CreatePowerBanksAsync(new CreatePowerBankInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = model.Id,
            CapacityMah = 20000,
            MaxWattage = 45,
            PortCount = 2,
            PortTypes = [ConnectorTestData.UsbC, ConnectorTestData.Hdmi],
            Pd = true,
            Price = 5000,
        });
        Assert.True(created.Succeeded);
        var savedPorts = Context.PowerBankPorts
            .Where(port => port.PowerBankNavigation.ProductId == created.EntityId)
            .OrderBy(port => port.PortNumber)
            .ToList();
        Assert.Equal([ConnectorTestData.UsbC, ConnectorTestData.Hdmi], savedPorts.Select(port => port.ConnectorId).ToArray());

        foreach (var badId in new[] { 0, 10 })
        {
            var bad = await _service.CreatePowerBanksAsync(new CreatePowerBankInputModel
            {
                SellerId = 1,
                ManufacturerId = manufacturer.Id,
                ModelId = model.Id,
                CapacityMah = 20000,
                MaxWattage = 45,
                PortCount = 2,
                PortTypes = [ConnectorTestData.UsbC, badId],
                Price = 5000,
            });
            Assert.False(bad.Succeeded);
            Assert.Equal(nameof(CreatePowerBankInputModel.PortTypes), bad.ErrorField);
        }

        var mismatch = await _service.CreatePowerBanksAsync(new CreatePowerBankInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = model.Id,
            CapacityMah = 20000,
            MaxWattage = 45,
            PortCount = 2,
            PortTypes = [ConnectorTestData.UsbC],
            Price = 5000,
        });
        Assert.False(mismatch.Succeeded);
        Assert.Equal(nameof(CreatePowerBankInputModel.PortTypes), mismatch.ErrorField);
    }

    [Fact]
    public async Task CreatePortableStoragesAsync_rejects_unknown_capacity()
    {
        SeedCatalog(out var phoneModel, out _);
        var manufacturer = await Context.Manufacturers.FindAsync(phoneModel.ManufacturerId);

        var result = await _service.CreatePortableStoragesAsync(new CreatePortableStorageInputModel
        {
            ManufacturerId = manufacturer!.Id,
            ModelId = phoneModel.Id,
            StorageKind = StorageKind.Ssd,
            StorageCapacityId = int.MaxValue,
            Price = 100
        });

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(CreatePortableStorageInputModel.StorageCapacityId), result.ErrorField);
        Assert.Empty(Context.Products);
    }

    [Fact]
    public async Task CreateCablesAsync_maps_connector_ids_and_rejects_invalid_or_soft_deleted_ids()
    {
        SeedCatalog(out _, out _);
        var manufacturer = new Manufacturer { Name = "CableCo" };
        var category = new Category { Name = "Cable" };
        Context.Manufacturers.Add(manufacturer);
        Context.Categories.Add(category);
        Context.SaveChanges();
        var model = new Model { ManufacturerId = manufacturer.Id, CategoryId = category.Id, Name = "USB-C to Lightning" };
        Context.Models.Add(model);
        var softDeleted = await Context.Connectors.SingleAsync(item => item.Id == ConnectorTestData.UsbB);
        softDeleted.IsDeleted = true;
        Context.SaveChanges();

        var valid = await _service.CreateCablesAsync(new CreateCableInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = model.Id,
            Connector1Id = ConnectorTestData.UsbC,
            Connector2Id = ConnectorTestData.Lightning,
            Length = 1.2m,
            Price = 100
        });
        Assert.True(valid.Succeeded);
        var cable = await Context.Cables.SingleAsync();
        Assert.Equal(ConnectorTestData.UsbC, cable.Connector1Id);
        Assert.Equal(ConnectorTestData.Lightning, cable.Connector2Id);

        foreach (var badId in new[] { 0, 10, ConnectorTestData.UsbB })
        {
            var bad1 = await _service.CreateCablesAsync(new CreateCableInputModel
            {
                SellerId = 1,
                ManufacturerId = manufacturer.Id,
                ModelId = model.Id,
                Connector1Id = badId,
                Connector2Id = ConnectorTestData.UsbC,
                Length = 1m,
                Price = 100
            });
            Assert.False(bad1.Succeeded);
            Assert.Equal(nameof(CreateCableInputModel.Connector1Id), bad1.ErrorField);

            var bad2 = await _service.CreateCablesAsync(new CreateCableInputModel
            {
                SellerId = 1,
                ManufacturerId = manufacturer.Id,
                ModelId = model.Id,
                Connector1Id = ConnectorTestData.UsbC,
                Connector2Id = badId,
                Length = 1m,
                Price = 100
            });
            Assert.False(bad2.Succeeded);
            Assert.Equal(nameof(CreateCableInputModel.Connector2Id), bad2.ErrorField);
        }
    }

    // ── UpdateProductAsync ───────────────────────────────

    [Fact]
    public async Task UpdateProductAsync_edits_phone_identifier_imei_and_stores_finished_price()
    {
        SeedCatalog(out var phoneModel, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        var tracked = Context.Products.First(p => p.Id == product.Id);
        tracked.ModelId = phoneModel.Id;
        Context.Products.Update(tracked);
        Context.Phones.Add(new Phone
        {
            ProductId = product.Id,
            IMEI1 = "345678901234567",
            OwnershipTransferred = true,
            SupportsDualSim = true,
            SupportsEsim = true,
        });
        Context.SaveChanges();

        var input = new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Phone",
            Identifier = "EDITEDBARCODE1",
            IMEI1 = "456789012345678",
            FinishedPrice = 1100,
        };

        var result = await _service.UpdateProductAsync(input);

        Assert.True(result.Succeeded);
        Assert.True(result.Changed);
        var updated = await Context.Products
            .AsNoTracking()
            .Include(p => p.PhoneProfile)
            .SingleAsync(p => p.Id == product.Id);
        Assert.Equal("EDITEDBARCODE1", updated.Barcode);
        Assert.Equal(1100, updated.Price);
        Assert.Equal("456789012345678", updated.PhoneProfile!.IMEI1);
        // The edit form carries no SIM capability checkboxes, so an edit must not
        // reset the per-unit flags the phone row already stores.
        Assert.True(updated.PhoneProfile.SupportsDualSim);
        Assert.True(updated.PhoneProfile.SupportsEsim);
    }

    [Fact]
    public async Task UpdateProductAsync_rejects_missing_cable_connector_without_mutating_product()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Cables.Add(new Cable { ProductId = product.Id, Connector1Id = ConnectorTestData.UsbC, Connector2Id = ConnectorTestData.UsbA, Length = 1.5m });
        Context.SaveChanges();

        var result = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Cable",
            Identifier = "CHANGED-BARCODE",
            FinishedPrice = product.Price,
            Connector1Id = null,
            Connector2Id = ConnectorTestData.UsbA,
        });

        Assert.False(result.Succeeded);
        Assert.Equal("Connector1Id", result.ErrorField);
        var unchanged = await Context.Products.AsNoTracking().SingleAsync(item => item.Id == product.Id);
        var cable = await Context.Cables.AsNoTracking().SingleAsync(item => item.ProductId == product.Id);
        Assert.Equal(product.Barcode, unchanged.Barcode);
        Assert.Equal(product.Price, unchanged.Price);
        Assert.Equal(ConnectorTestData.UsbC, cable.Connector1Id);
    }

    [Fact]
    public async Task UpdateProductAsync_rejects_undefined_cable_connector_without_mutating_product()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Cables.Add(new Cable { ProductId = product.Id, Connector1Id = ConnectorTestData.UsbC, Connector2Id = ConnectorTestData.UsbA, Length = 1.5m });
        Context.SaveChanges();

        var result = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Cable",
            Identifier = "CHANGED-BARCODE",
            FinishedPrice = product.Price,
            Connector1Id = 999,
            Connector2Id = ConnectorTestData.UsbA,
        });

        Assert.False(result.Succeeded);
        Assert.Equal("Connector1Id", result.ErrorField);
        var unchanged = await Context.Products.AsNoTracking().SingleAsync(item => item.Id == product.Id);
        Assert.Equal(product.Barcode, unchanged.Barcode);
        Assert.Equal(product.Price, unchanged.Price);
    }

    [Fact]
    public async Task UpdateProductAsync_persists_valid_cable_connectors()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Cables.Add(new Cable { ProductId = product.Id, Connector1Id = ConnectorTestData.UsbC, Connector2Id = ConnectorTestData.UsbA, Length = 1.5m });
        Context.SaveChanges();

        var result = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Cable",
            Identifier = product.Barcode,
            FinishedPrice = product.Price,
            Connector1Id = ConnectorTestData.Lightning,
            Connector2Id = ConnectorTestData.MicroUsb,
            CableLength = 2m,
        });

        Assert.True(result.Succeeded);
        var updated = await Context.Cables.AsNoTracking().SingleAsync(item => item.ProductId == product.Id);
        Assert.Equal(ConnectorTestData.Lightning, updated.Connector1Id);
        Assert.Equal(ConnectorTestData.MicroUsb, updated.Connector2Id);
        Assert.Equal(2m, updated.Length);
    }

    [Fact]
    public async Task UpdateProductAsync_cable_noop_post_reports_no_changes()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Cables.Add(new Cable { ProductId = product.Id, Connector1Id = ConnectorTestData.UsbC, Connector2Id = ConnectorTestData.UsbA, Length = 1.5m });
        Context.SaveChanges();

        var result = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Cable",
            Identifier = product.Barcode,
            FinishedPrice = product.Price,
            Connector1Id = ConnectorTestData.UsbC,
            Connector2Id = ConnectorTestData.UsbA,
            CableLength = 1.5m,
        });

        Assert.True(result.Succeeded);
        Assert.False(result.Changed);
    }

    [Fact]
    public async Task UpdateProductAsync_charger_noop_preserves_unexposed_profiles_and_price()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Chargers.Add(new Charger { ProductId = product.Id, Wattage = 20, Pd = true, PortCount = 2, Notes = "charger note" });
        Context.SecondHands.Add(new SecondHand { ProductId = product.Id, TestPeriodDays = 60, UsedDurationDays = 120, Notes = "used profile" });
        Context.Guarantees.Add(new Guarantee { ProductId = product.Id, StartDate = new DateTime(2025, 1, 1), ExpirationDate = new DateTime(2027, 1, 1), Corporation = "Warranty Co", Notes = "warranty profile" });
        await Context.SaveChangesAsync();

        var result = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Charger",
            Identifier = product.Barcode,
            FinishedPrice = product.Price,
            Wattage = 20,
            Pd = true,
            PortCount = 2,
            Notes = "charger note",
        });

        Assert.True(result.Succeeded);
        Assert.False(result.Changed);
        var updated = await Context.Products.AsNoTracking()
            .Include(item => item.ChargerProfile)
            .Include(item => item.SecondHandProfile)
            .Include(item => item.GuaranteeProfile)
            .SingleAsync(item => item.Id == product.Id);
        Assert.Equal(product.Price, updated.Price);
        Assert.Equal(product.Barcode, updated.Barcode);
        Assert.Equal(20, updated.ChargerProfile!.Wattage);
        Assert.Equal(60, updated.SecondHandProfile!.TestPeriodDays);
        Assert.Equal(120, updated.SecondHandProfile.UsedDurationDays);
        Assert.Equal("used profile", updated.SecondHandProfile.Notes);
        Assert.Equal("Warranty Co", updated.GuaranteeProfile!.Corporation);
        Assert.Equal("warranty profile", updated.GuaranteeProfile.Notes);
    }

    [Fact]
    public async Task UpdateProductAsync_rejects_forged_type_before_mutating_product()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Chargers.Add(new Charger { ProductId = product.Id, Wattage = 20, Pd = true, PortCount = 2 });
        await Context.SaveChangesAsync();

        var result = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Phone",
            Identifier = "FORGED-CHANGE",
            FinishedPrice = (product.Price ?? 0L) + 500,
            IMEI1 = "123456789012345",
        });

        Assert.False(result.Succeeded);
        Assert.Equal("Type", result.ErrorField);
        var unchanged = await Context.Products.AsNoTracking().SingleAsync(item => item.Id == product.Id);
        Assert.Equal(product.Barcode, unchanged.Barcode);
        Assert.Equal(product.Price, unchanged.Price);
    }

    [Fact]
    public async Task UpdateProductAsync_charger_real_change_preserves_unexposed_profiles()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Chargers.Add(new Charger { ProductId = product.Id, Wattage = 20, Pd = true, PortCount = 2, Notes = "charger note" });
        Context.SecondHands.Add(new SecondHand { ProductId = product.Id, TestPeriodDays = 60, UsedDurationDays = 120, Notes = "used profile" });
        Context.Guarantees.Add(new Guarantee { ProductId = product.Id, StartDate = new DateTime(2025, 1, 1), ExpirationDate = new DateTime(2027, 1, 1), Corporation = "Warranty Co", Notes = "warranty profile" });
        await Context.SaveChangesAsync();

        var result = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Charger",
            Identifier = product.Barcode,
            FinishedPrice = product.Price,
            Wattage = 30,
            Pd = true,
            PortCount = 2,
            Notes = "charger note",
        });

        Assert.True(result.Succeeded);
        Assert.True(result.Changed);
        var updated = await Context.Products.AsNoTracking()
            .Include(item => item.ChargerProfile)
            .Include(item => item.SecondHandProfile)
            .Include(item => item.GuaranteeProfile)
            .SingleAsync(item => item.Id == product.Id);
        Assert.Equal(30, updated.ChargerProfile!.Wattage);
        Assert.Equal(60, updated.SecondHandProfile!.TestPeriodDays);
        Assert.Equal("Warranty Co", updated.GuaranteeProfile!.Corporation);
    }

    [Fact]
    public async Task UpdateProductAsync_succeeds_when_nothing_changed()
    {
        SeedCatalog(out var phoneModel, out _);
        var product = TestDataHelpers.CreateProduct(Context);
        var tracked = Context.Products.First(p => p.Id == product.Id);
        tracked.ModelId = phoneModel.Id;
        Context.Products.Update(tracked);
        Context.Phones.Add(new Phone
        {
            ProductId = product.Id,
            IMEI1 = "345678901234567",
            OwnershipTransferred = false,
        });
        Context.SaveChanges();

        var input = new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Phone",
            Identifier = product.Barcode,
            IMEI1 = "345678901234567",
            FinishedPrice = product.Price,
            ProfitPercent = null,
            ProfitAmount = null,
        };

        var result = await _service.UpdateProductAsync(input);

        Assert.True(result.Succeeded);
        Assert.False(result.Changed);
        var updated = await Context.Products
            .AsNoTracking()
            .Include(p => p.PhoneProfile)
            .SingleAsync(p => p.Id == product.Id);
        Assert.Equal(product.Barcode, updated.Barcode);
        Assert.Equal(product.Price, updated.Price);
        Assert.Equal("345678901234567", updated.PhoneProfile!.IMEI1);
    }

    [Fact]
    public async Task UpdateProductAsync_power_bank_syncs_port_rows_and_count()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        Context.PowerBanks.Add(new PowerBank
        {
            ProductId = product.Id, CapacityMah = 10000, MaxWattage = 20, PortCount = 2,
            Ports = [new PowerBankPort { PortNumber = 1, ConnectorId = ConnectorTestData.UsbC }, new PowerBankPort { PortNumber = 2, ConnectorId = ConnectorTestData.UsbA }]
        });
        await Context.SaveChangesAsync();
        var result = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id, Type = "Power Bank", Identifier = product.Barcode, FinishedPrice = product.Price,
            CapacityMah = 12000, MaxWattage = 30, PortCount = 2,
            PortTypes = [ConnectorTestData.Hdmi, ConnectorTestData.Lightning], Pd = true
        });
        Assert.True(result.Succeeded);
        var updated = await Context.PowerBanks.AsNoTracking().Include(bank => bank.Ports).SingleAsync(bank => bank.ProductId == product.Id);
        Assert.Equal(2, updated.PortCount);
        Assert.Equal(new[] { ConnectorTestData.Hdmi, ConnectorTestData.Lightning }, updated.Ports.OrderBy(port => port.PortNumber).Select(port => port.ConnectorId));
        Assert.Equal(new[] { 1, 2 }, updated.Ports.OrderBy(port => port.PortNumber).Select(port => port.PortNumber));
    }

    [Fact]
    public async Task UpdateProductAsync_rejects_power_bank_port_count_mismatch_before_mutation()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        Context.PowerBanks.Add(new PowerBank { ProductId = product.Id, CapacityMah = 10000, MaxWattage = 20, PortCount = 1, Ports = [new PowerBankPort { PortNumber = 1, ConnectorId = ConnectorTestData.UsbC }] });
        await Context.SaveChangesAsync();
        var result = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id, Type = "Power Bank", Identifier = "should-not-save", FinishedPrice = (product.Price ?? 0L) + 100,
            PortCount = 2, PortTypes = [ConnectorTestData.UsbA]
        });
        Assert.False(result.Succeeded);
        var unchanged = await Context.Products.AsNoTracking().SingleAsync(item => item.Id == product.Id);
        Assert.Equal(product.Barcode, unchanged.Barcode);
        Assert.Equal(product.Price, unchanged.Price);
    }

    [Fact]
    public async Task UpdateProductAsync_power_bank_rejects_invalid_connector_ids_and_preserves_port_order()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        Context.PowerBanks.Add(new PowerBank
        {
            ProductId = product.Id, CapacityMah = 10000, MaxWattage = 20, PortCount = 2,
            Ports = [new PowerBankPort { PortNumber = 1, ConnectorId = ConnectorTestData.UsbC }, new PowerBankPort { PortNumber = 2, ConnectorId = ConnectorTestData.UsbA }]
        });
        await Context.SaveChangesAsync();

        foreach (var badId in new[] { 0, 10 })
        {
            var rejected = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
            {
                ProductId = product.Id,
                Type = "Power Bank",
                Identifier = product.Barcode,
                FinishedPrice = product.Price,
                CapacityMah = 10000,
                MaxWattage = 20,
                PortCount = 2,
                PortTypes = [ConnectorTestData.UsbC, badId],
            });
            Assert.False(rejected.Succeeded);
            Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel.PortTypes), rejected.ErrorField);
        }

        var reordered = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Power Bank",
            Identifier = product.Barcode,
            FinishedPrice = product.Price,
            CapacityMah = 10000,
            MaxWattage = 20,
            PortCount = 2,
            PortTypes = [ConnectorTestData.Jack35, ConnectorTestData.UsbC],
        });
        Assert.True(reordered.Succeeded);
        var updatedPorts = await Context.PowerBankPorts
            .AsNoTracking()
            .Where(port => port.PowerBankNavigation.ProductId == product.Id)
            .OrderBy(port => port.PortNumber)
            .ToListAsync();
        Assert.Equal([1, 2], updatedPorts.Select(port => port.PortNumber).ToArray());
        Assert.Equal([ConnectorTestData.Jack35, ConnectorTestData.UsbC], updatedPorts.Select(port => port.ConnectorId).ToArray());
    }

    [Fact]
    public async Task UpdateProductAsync_case_uses_phone_model_ids_and_rejects_ineligible_models()
    {
        SeedCatalog(out var phoneModel, out var appleIdModel);
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Cases.Add(new Case { ProductId = product.Id });
        await Context.SaveChangesAsync();
        var result = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id, Type = "Case", Identifier = product.Barcode, FinishedPrice = product.Price,
            CompatibleModels = [phoneModel.Id]
        });
        Assert.True(result.Succeeded);
        var caseProfile = await Context.Cases.AsNoTracking().Include(item => item.ModelFits).SingleAsync(item => item.ProductId == product.Id);
        Assert.Contains(caseProfile.ModelFits, fit => fit.ModelId == phoneModel.Id);
        var invalid = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id, Type = "Case", Identifier = product.Barcode, FinishedPrice = product.Price,
            CompatibleModels = [appleIdModel.Id]
        });
        Assert.False(invalid.Succeeded);
        Assert.Equal("CompatibleModels", invalid.ErrorField);
        var stillValid = await Context.Cases.AsNoTracking().Include(item => item.ModelFits).SingleAsync(item => item.ProductId == product.Id);
        Assert.Contains(stillValid.ModelFits, fit => fit.ModelId == phoneModel.Id);
    }

    // ── Headphone (Stage 2) ─────────────────────────────

    private (Manufacturer Manufacturer, Model Model) SeedHeadphoneModel(string name = "WH-1000XM5")
    {
        var manufacturer = new Manufacturer { Name = "Sony" };
        var category = new Category { Name = "Headphone" };
        Context.Manufacturers.Add(manufacturer);
        Context.Categories.Add(category);
        Context.SaveChanges();

        var model = new Model { ManufacturerId = manufacturer.Id, CategoryId = category.Id, Name = name };
        Context.Models.Add(model);
        Context.SaveChanges();
        return (manufacturer, model);
    }

    [Fact]
    public async Task CreateHeadphonesAsync_creates_batch_with_color_and_separate_guarantees_and_purchase_transactions()
    {
        var (manufacturer, model) = SeedHeadphoneModel();
        var color = new MobileShop.Models.Entities.Color { Name = "Silver" };
        Context.Colors.Add(color);
        Context.SaveChanges();

        var expiry = new DateTime(2028, 5, 1);
        var result = await _service.CreateHeadphonesAsync(new CreateHeadphoneInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = model.Id,
            Kind = HeadphoneKind.OverEar,
            Connection = HeadphoneConnection.WiredAndWireless,
            NoiseCancelling = true,
            ConnectorId = ConnectorTestData.UsbC,
            HasMicrophone = true,
            ColorId = color.Id,
            HasGuarantee = true,
            GuaranteeCorporation = "  Sony Care  ",
            GuaranteeExpiry = expiry,
            GuaranteeNotes = "  Full coverage  ",
            Price = 10_000_000,
            ProfitPercent = 10,
            Count = 2,
        });

        Assert.True(result.Succeeded);
        var headphones = await Context.Headphones
            .Include(h => h.ProductNavigation).ThenInclude(p => p.GuaranteeProfile)
            .OrderBy(h => h.ProductId)
            .ToListAsync();
        Assert.Equal(2, headphones.Count);
        Assert.All(headphones, h =>
        {
            Assert.Equal(HeadphoneKind.OverEar, h.Kind);
            Assert.Equal(HeadphoneConnection.WiredAndWireless, h.Connection);
            Assert.True(h.NoiseCancelling);
            Assert.Equal(ConnectorTestData.UsbC, h.ConnectorId);
            Assert.True(h.HasMicrophone);
            Assert.Equal(color.Id, h.ProductNavigation.ColorId);
            Assert.Equal(11_000_000, h.ProductNavigation.Price);
            Assert.NotNull(h.ProductNavigation.GuaranteeProfile);
            Assert.Equal("Sony Care", h.ProductNavigation.GuaranteeProfile!.Corporation);
            Assert.Equal(expiry, h.ProductNavigation.GuaranteeProfile.ExpirationDate);
            Assert.Equal("Full coverage", h.ProductNavigation.GuaranteeProfile.Notes);
        });
        Assert.Equal(2, Context.Guarantees.Select(g => g.Id).Distinct().Count());
        Assert.Equal(2, Context.Transactions.Count(t => t.Direction == TransactionDirection.Buy && t.FinishedPrice == 10_000_000));
    }

    [Fact]
    public async Task CreateHeadphonesAsync_without_color_or_guarantee_persists_none()
    {
        var (manufacturer, model) = SeedHeadphoneModel("AirPods");

        var result = await _service.CreateHeadphonesAsync(new CreateHeadphoneInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = model.Id,
            Kind = HeadphoneKind.Earbuds,
            Connection = HeadphoneConnection.Wireless,
            NoiseCancelling = false,
            ConnectorId = null,
            HasMicrophone = null,
            ColorId = null,
            HasGuarantee = false,
            GuaranteeCorporation = "Should Be Ignored",
            GuaranteeExpiry = new DateTime(1990, 1, 1),
            Price = 5_000_000,
            Count = 1,
        });

        Assert.True(result.Succeeded);
        var product = await Context.Products
            .Include(p => p.HeadphoneProfile)
            .Include(p => p.GuaranteeProfile)
            .SingleAsync();
        Assert.Null(product.ColorId);
        Assert.Null(product.GuaranteeProfile);
        Assert.NotNull(product.HeadphoneProfile);
        Assert.Null(product.HeadphoneProfile!.ConnectorId);
        Assert.Null(product.HeadphoneProfile.HasMicrophone);
    }

    [Fact]
    public async Task CreateHeadphonesAsync_maps_connector_id_and_rejects_invalid_or_soft_deleted_id()
    {
        var (manufacturer, model) = SeedHeadphoneModel("Studio");
        var softDeleted = await Context.Connectors.SingleAsync(item => item.Id == ConnectorTestData.UsbB);
        softDeleted.IsDeleted = true;
        await Context.SaveChangesAsync();

        var withConnector = await _service.CreateHeadphonesAsync(new CreateHeadphoneInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = model.Id,
            Kind = HeadphoneKind.OverEar,
            Connection = HeadphoneConnection.Wired,
            ConnectorId = ConnectorTestData.Jack35,
            Price = 1_000_000,
        });
        Assert.True(withConnector.Succeeded);
        var saved = await Context.Headphones.SingleAsync(h => h.ProductId == withConnector.EntityId);
        Assert.Equal(ConnectorTestData.Jack35, saved.ConnectorId);

        foreach (var badId in new[] { 0, 10, ConnectorTestData.UsbB })
        {
            var bad = await _service.CreateHeadphonesAsync(new CreateHeadphoneInputModel
            {
                SellerId = 1,
                ManufacturerId = manufacturer.Id,
                ModelId = model.Id,
                Kind = HeadphoneKind.OverEar,
                Connection = HeadphoneConnection.Wired,
                ConnectorId = badId,
                Price = 1_000_000,
            });
            Assert.False(bad.Succeeded);
            Assert.Equal(nameof(CreateHeadphoneInputModel.ConnectorId), bad.ErrorField);
        }
    }

    [Fact]
    public async Task CreateHeadphonesAsync_rejects_unknown_color_undefined_kind_and_unknown_model()
    {
        var (manufacturer, model) = SeedHeadphoneModel();

        var badColor = await _service.CreateHeadphonesAsync(new CreateHeadphoneInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = model.Id,
            Kind = HeadphoneKind.Earbuds,
            Connection = HeadphoneConnection.Wireless,
            ColorId = 9999,
            Price = 1000,
        });
        Assert.False(badColor.Succeeded);
        Assert.Equal(nameof(CreateHeadphoneInputModel.ColorId), badColor.ErrorField);

        var badKind = await _service.CreateHeadphonesAsync(new CreateHeadphoneInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = model.Id,
            Kind = (HeadphoneKind)999,
            Connection = HeadphoneConnection.Wireless,
            Price = 1000,
        });
        Assert.False(badKind.Succeeded);
        Assert.Equal(nameof(CreateHeadphoneInputModel.Kind), badKind.ErrorField);

        var badModel = await _service.CreateHeadphonesAsync(new CreateHeadphoneInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = 9999,
            Kind = HeadphoneKind.Headset,
            Connection = HeadphoneConnection.Wired,
            Price = 1000,
        });
        Assert.False(badModel.Succeeded);
        Assert.Empty(Context.Products);
    }

    [Fact]
    public async Task GetInventoryRowsAsync_and_GetDetailsAsync_include_headphones_with_and_without_color()
    {
        var (manufacturer, model) = SeedHeadphoneModel();
        var color = new MobileShop.Models.Entities.Color { Name = "Matte Black" };
        Context.Colors.Add(color);
        Context.SaveChanges();

        var withColorResult = await _service.CreateHeadphonesAsync(new CreateHeadphoneInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = model.Id,
            Kind = HeadphoneKind.OverEar,
            Connection = HeadphoneConnection.WiredAndWireless,
            NoiseCancelling = true,
            ConnectorId = ConnectorTestData.Jack35,
            HasMicrophone = true,
            ColorId = color.Id,
            HasGuarantee = true,
            GuaranteeCorporation = "Shop Warranty",
            GuaranteeExpiry = new DateTime(2027, 6, 1),
            Price = 2_000_000,
        });
        var withoutColorResult = await _service.CreateHeadphonesAsync(new CreateHeadphoneInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = model.Id,
            Kind = HeadphoneKind.Earbuds,
            Connection = HeadphoneConnection.Wireless,
            NoiseCancelling = false,
            Price = 1_000_000,
        });
        Assert.True(withColorResult.Succeeded);
        Assert.True(withoutColorResult.Succeeded);

        var headphoneRows = await _service.GetInventoryRowsAsync("headphone");
        Assert.Equal(2, headphoneRows.Count);
        Assert.All(headphoneRows, row => Assert.Equal("Headphone", row.Type));
        Assert.Contains(headphoneRows, row => row.ProductId == withColorResult.EntityId && row.Color == "Matte Black");

        var allRows = await _service.GetInventoryRowsAsync("all");
        Assert.Equal(2, allRows.Count(row => row.Type == "Headphone"));

        var detailsWithColor = await _service.GetDetailsAsync(withColorResult.EntityId!.Value, "headphone");
        Assert.NotNull(detailsWithColor);
        Assert.Equal("Headphone", detailsWithColor!.Type);
        Assert.Equal("Matte Black", detailsWithColor.Color);
        Assert.Contains("Shop Warranty", detailsWithColor.GuaranteeLabel);
        Assert.Equal(HeadphoneKind.OverEar, detailsWithColor.HeadphoneKind);
        Assert.Equal(HeadphoneConnection.WiredAndWireless, detailsWithColor.HeadphoneConnection);
        Assert.True(detailsWithColor.NoiseCancelling);
        Assert.Equal("3.5 mm jack", detailsWithColor.HeadphoneConnectorName);
        Assert.True(detailsWithColor.HasMicrophone);

        var detailsNoColor = await _service.GetDetailsAsync(withoutColorResult.EntityId!.Value, "headphone");
        Assert.NotNull(detailsNoColor);
        Assert.Null(detailsNoColor!.Color);
        Assert.Equal("None", detailsNoColor.GuaranteeLabel);
        Assert.Null(detailsNoColor.HeadphoneConnectorName);
        Assert.Null(detailsNoColor.HasMicrophone);
    }

    [Fact]
    public async Task UpdateProductAsync_headphone_edits_fields_color_and_guarantee_and_ignores_second_hand()
    {
        var (manufacturer, model) = SeedHeadphoneModel();
        var color1 = new MobileShop.Models.Entities.Color { Name = "Black" };
        var color2 = new MobileShop.Models.Entities.Color { Name = "White" };
        Context.Colors.AddRange(color1, color2);
        Context.SaveChanges();

        var created = await _service.CreateHeadphonesAsync(new CreateHeadphoneInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = model.Id,
            Kind = HeadphoneKind.Earbuds,
            Connection = HeadphoneConnection.Wireless,
            NoiseCancelling = false,
            ConnectorId = ConnectorTestData.UsbC,
            HasMicrophone = true,
            ColorId = color1.Id,
            Price = 1_000_000,
        });
        var product = await Context.Products.AsNoTracking().SingleAsync(p => p.Id == created.EntityId);

        var update = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Headphone",
            Identifier = product.Barcode,
            PaidPrice = 1_000_000,
            FinishedPrice = 1_500_000,
            ColorId = color2.Id,
            IsSecondHand = true,
            GuaranteeCorporation = "Sony Official",
            GuaranteeExpiry = new DateTime(2029, 1, 15),
            GuaranteeNotes = "Extended",
            HeadphoneKind = HeadphoneKind.Headset,
            HeadphoneConnection = HeadphoneConnection.WiredAndWireless,
            HeadphoneNoiseCancelling = true,
            HeadphoneConnectorId = ConnectorTestData.Jack35,
            HeadphoneHasMicrophone = false,
            Notes = "Edited notes",
        });

        Assert.True(update.Succeeded);
        Assert.True(update.Changed);

        var updated = await _service.GetProductForEditAsync(product.Id);
        Assert.NotNull(updated);
        Assert.Equal(color2.Id, updated!.ColorId);
        Assert.Null(updated.SecondHandProfile);
        Assert.NotNull(updated.GuaranteeProfile);
        Assert.Equal("Sony Official", updated.GuaranteeProfile!.Corporation);
        Assert.Equal(new DateTime(2029, 1, 15), updated.GuaranteeProfile.ExpirationDate);
        Assert.Equal("Extended", updated.GuaranteeProfile.Notes);
        Assert.Equal(HeadphoneKind.Headset, updated.HeadphoneProfile!.Kind);
        Assert.Equal(HeadphoneConnection.WiredAndWireless, updated.HeadphoneProfile.Connection);
        Assert.True(updated.HeadphoneProfile.NoiseCancelling);
        Assert.Equal(ConnectorTestData.Jack35, updated.HeadphoneProfile.ConnectorId);
        Assert.False(updated.HeadphoneProfile.HasMicrophone);
        Assert.Equal("Edited notes", updated.HeadphoneProfile.Notes);
    }

    [Fact]
    public async Task UpdateProductAsync_headphone_clears_optional_fields_detects_guarantee_only_change_and_rejects_bad_enum()
    {
        var (manufacturer, model) = SeedHeadphoneModel();
        var created = await _service.CreateHeadphonesAsync(new CreateHeadphoneInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = model.Id,
            Kind = HeadphoneKind.Headset,
            Connection = HeadphoneConnection.Wired,
            NoiseCancelling = true,
            ConnectorId = ConnectorTestData.Jack35,
            HasMicrophone = true,
            Price = 1_000_000,
        });
        var product = await Context.Products.AsNoTracking().SingleAsync(p => p.Id == created.EntityId);

        // Clear optional Connector and HasMicrophone
        var cleared = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Headphone",
            Identifier = product.Barcode,
            PaidPrice = 1_000_000,
            FinishedPrice = product.Price,
            HeadphoneKind = HeadphoneKind.Headset,
            HeadphoneConnection = HeadphoneConnection.Wired,
            HeadphoneNoiseCancelling = true,
            HeadphoneConnectorId = null,
            HeadphoneHasMicrophone = null,
        });
        Assert.True(cleared.Succeeded);
        Assert.True(cleared.Changed);
        var afterClear = await Context.Headphones.AsNoTracking().SingleAsync(h => h.ProductId == product.Id);
        Assert.Null(afterClear.ConnectorId);
        Assert.Null(afterClear.HasMicrophone);

        // Guarantee-only edit must be detected as changed
        var guaranteeOnly = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Headphone",
            Identifier = product.Barcode,
            PaidPrice = 1_000_000,
            FinishedPrice = product.Price,
            HeadphoneKind = HeadphoneKind.Headset,
            HeadphoneConnection = HeadphoneConnection.Wired,
            HeadphoneNoiseCancelling = true,
            GuaranteeCorporation = "Shop Warranty",
            GuaranteeExpiry = new DateTime(2028, 3, 10),
        });
        Assert.True(guaranteeOnly.Succeeded);
        Assert.True(guaranteeOnly.Changed);

        // Undefined enum rejected without mutating
        var invalid = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Headphone",
            Identifier = "SHOULD-NOT-CHANGE",
            PaidPrice = 1_000_000,
            FinishedPrice = product.Price,
            HeadphoneKind = (HeadphoneKind)999,
        });
        Assert.False(invalid.Succeeded);
        Assert.Equal(nameof(MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel.HeadphoneKind), invalid.ErrorField);
        var unchanged = await Context.Products.AsNoTracking().SingleAsync(p => p.Id == product.Id);
        Assert.Equal(product.Barcode, unchanged.Barcode);
    }

    [Fact]
    public async Task UpdateProductAsync_devices_still_persist_color_second_hand_and_guarantee()
    {
        var manufacturer = new Manufacturer { Name = "Apple" };
        var tabletCategory = new Category { Name = "Tablet" };
        var color = new MobileShop.Models.Entities.Color { Name = "Space Gray" };
        Context.Manufacturers.Add(manufacturer);
        Context.Categories.Add(tabletCategory);
        Context.Colors.Add(color);
        Context.SaveChanges();

        var tabletModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = tabletCategory.Id, Name = "iPad Pro" };
        Context.Models.Add(tabletModel);
        Context.SaveChanges();

        var created = await _service.CreateTabletAsync(new CreateTabletInputModel
        {
            SellerId = 1,
            ManufacturerId = manufacturer.Id,
            ModelId = tabletModel.Id,
            Price = 20_000_000,
        });
        Assert.True(created.Succeeded);
        var product = await Context.Products.AsNoTracking().SingleAsync(p => p.Id == created.EntityId);

        var updated = await _service.UpdateProductAsync(new MobileShop.Models.ViewModels.Web.BindModels.EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Tablet",
            Identifier = product.Barcode,
            PaidPrice = 20_000_000,
            FinishedPrice = 21_000_000,
            ColorId = color.Id,
            IsSecondHand = true,
            GuaranteeCorporation = "AppleCare",
            GuaranteeExpiry = new DateTime(2028, 12, 31),
        });
        Assert.True(updated.Succeeded);
        Assert.True(updated.Changed);

        var saved = await Context.Products
            .AsNoTracking()
            .Include(p => p.SecondHandProfile)
            .Include(p => p.GuaranteeProfile)
            .SingleAsync(p => p.Id == product.Id);
        Assert.Equal(color.Id, saved.ColorId);
        Assert.NotNull(saved.SecondHandProfile);
        Assert.NotNull(saved.GuaranteeProfile);
        Assert.Equal("AppleCare", saved.GuaranteeProfile!.Corporation);
    }

    // ── CameraLensProtector ─────────────────────────────

    [Fact]
    public async Task CreateCameraLensProtectorsAsync_creates_batch_auto_creates_category_and_buy_transactions()
    {
        SeedCatalog(out var phoneModel, out _);
        var protectorManufacturer = new Manufacturer { Name = "Spigen" };
        Context.Manufacturers.Add(protectorManufacturer);
        Context.SaveChanges();

        var supplierPerson = new Person { FirstName = "Lens", LastName = "Supplier", PhoneNumber = "09120000099" };
        Context.People.Add(supplierPerson);
        Context.SaveChanges();
        var supplier = new Seller { PersonId = supplierPerson.Id, EntityType = SellerEntityType.Real };
        Context.Sellers.Add(supplier);
        Context.SaveChanges();

        Assert.Null(Context.Categories.FirstOrDefault(c => c.Name == "CameraLensProtector"));

        var result = await _service.CreateCameraLensProtectorsAsync(new CreateCameraLensProtectorInputModel
        {
            SellerId = supplier.Id,
            ManufacturerId = protectorManufacturer.Id,
            CompatibleModelIds = [phoneModel.Id, phoneModel.Id],
            Notes = "  Sapphire ring  ",
            Price = 100,
            ProfitPercent = 25,
            Count = 3,
        });

        Assert.True(result.Succeeded);
        var category = Assert.Single(Context.Categories.Where(c => c.Name == "CameraLensProtector"));
        var protectorModel = Assert.Single(Context.Models.Where(m =>
            m.ManufacturerId == protectorManufacturer.Id &&
            m.CategoryId == category.Id &&
            m.Name == "iPhone 16 Camera Lens Protector"));

        var products = await Context.Products
            .Include(p => p.CameraLensProtectorProfile)
            .ThenInclude(c => c!.ModelFits)
            .Where(p => p.CameraLensProtectorProfile != null)
            .OrderBy(p => p.Id)
            .ToListAsync();

        Assert.Equal(3, products.Count);
        Assert.All(products, p =>
        {
            Assert.Equal(125, p.Price);
            Assert.Equal(protectorModel.Id, p.ModelId);
            Assert.Equal(12, p.Barcode.Length);
            Assert.Equal("Sapphire ring", p.CameraLensProtectorProfile!.Notes);
            var fit = Assert.Single(p.CameraLensProtectorProfile.ModelFits);
            Assert.Equal(phoneModel.Id, fit.ModelId);
        });
        Assert.Equal(3, products.Select(p => p.Barcode).Distinct().Count());

        var purchases = await Context.Transactions.Where(t => t.Direction == TransactionDirection.Buy).ToListAsync();
        Assert.Equal(3, purchases.Count);
        var shopCustomerId = ZoneMobileCustomerId();
        Assert.All(purchases, t =>
        {
            Assert.Equal(100, t.FinishedPrice);
            Assert.Equal(supplier.Id, t.SellerId);
            Assert.Equal(shopCustomerId, t.CustomerId);
        });
    }

    [Fact]
    public async Task CreateCameraLensProtectorsAsync_rejects_invalid_inputs_without_writing_rows()
    {
        SeedCatalog(out var phoneModel, out var appleIdModel);

        var badCount = await _service.CreateCameraLensProtectorsAsync(new CreateCameraLensProtectorInputModel
        {
            SellerId = 1, ManufacturerId = 1, CompatibleModelIds = [phoneModel.Id], Price = 100, Count = 0
        });
        Assert.False(badCount.Succeeded);
        Assert.Equal(nameof(CreateCameraLensProtectorInputModel.Count), badCount.ErrorField);

        var badPrice = await _service.CreateCameraLensProtectorsAsync(new CreateCameraLensProtectorInputModel
        {
            SellerId = 1, ManufacturerId = 1, CompatibleModelIds = [phoneModel.Id], Price = MoneyLimits.MaxRials, ProfitPercent = 1m, Count = 1
        });
        Assert.False(badPrice.Succeeded);
        Assert.Equal(nameof(CreateCameraLensProtectorInputModel.Price), badPrice.ErrorField);

        var badManufacturer = await _service.CreateCameraLensProtectorsAsync(new CreateCameraLensProtectorInputModel
        {
            SellerId = 1, ManufacturerId = 999, CompatibleModelIds = [phoneModel.Id], Price = 100, Count = 1
        });
        Assert.False(badManufacturer.Succeeded);
        Assert.Equal(nameof(CreateCameraLensProtectorInputModel.ManufacturerId), badManufacturer.ErrorField);

        var emptyFits = await _service.CreateCameraLensProtectorsAsync(new CreateCameraLensProtectorInputModel
        {
            SellerId = 1, ManufacturerId = 1, CompatibleModelIds = [], Price = 100, Count = 1
        });
        Assert.False(emptyFits.Succeeded);
        Assert.Equal(nameof(CreateCameraLensProtectorInputModel.CompatibleModelIds), emptyFits.ErrorField);

        var nonPhone = await _service.CreateCameraLensProtectorsAsync(new CreateCameraLensProtectorInputModel
        {
            SellerId = 1, ManufacturerId = 1, CompatibleModelIds = [phoneModel.Id, appleIdModel.Id], Price = 100, Count = 1
        });
        Assert.False(nonPhone.Succeeded);
        Assert.Equal(nameof(CreateCameraLensProtectorInputModel.CompatibleModelIds), nonPhone.ErrorField);

        var badSeller = await _service.CreateCameraLensProtectorsAsync(new CreateCameraLensProtectorInputModel
        {
            SellerId = 999, ManufacturerId = 1, CompatibleModelIds = [phoneModel.Id], Price = 100, Count = 1
        });
        Assert.False(badSeller.Succeeded);
        Assert.Equal(nameof(CreateCameraLensProtectorInputModel.SellerId), badSeller.ErrorField);

        Assert.Empty(await Context.Products.ToListAsync());
    }

    [Fact]
    public async Task GetInventoryRowsAsync_and_GetDetailsAsync_support_camera_lens_protector_and_exclude_deleted_fits()
    {
        SeedCatalog(out var phoneModel, out _);
        var phoneCategory = Context.Categories.First(c => c.Name == "Phone");
        var secondPhone = new Model { ManufacturerId = 1, CategoryId = phoneCategory.Id, Name = "iPhone 16 Pro" };
        Context.Models.Add(secondPhone);
        Context.SaveChanges();

        var created = await _service.CreateCameraLensProtectorsAsync(new CreateCameraLensProtectorInputModel
        {
            SellerId = 1,
            ManufacturerId = 1,
            CompatibleModelIds = [phoneModel.Id, secondPhone.Id],
            Notes = "Anti-reflective",
            Price = 500_000,
            Count = 1,
        });
        Assert.True(created.Succeeded);
        var productId = created.EntityId!.Value;

        var filtered = await _service.GetInventoryRowsAsync("cameralensprotector");
        var row = Assert.Single(filtered);
        Assert.Equal("Camera Lens Protector", row.Type);
        Assert.Equal(productId, row.ProductId);

        var all = await _service.GetInventoryRowsAsync("all");
        Assert.Contains(all, r => r.ProductId == productId && r.Type == "Camera Lens Protector");

        var fitToDelete = await Context.CameraLensProtectorModelFits.FirstAsync(f => f.ModelId == secondPhone.Id);
        fitToDelete.IsDeleted = true;
        await Context.SaveChangesAsync();

        var byKey = await _service.GetDetailsAsync(productId, "cameralensprotector");
        var byDisplay = await _service.GetDetailsAsync(productId, "Camera Lens Protector");
        Assert.NotNull(byKey);
        Assert.NotNull(byDisplay);
        Assert.Equal("Camera Lens Protector", byDisplay!.Type);
        Assert.Equal("Anti-reflective", byDisplay.Notes);
        Assert.Equal(["iPhone 16"], byDisplay.CompatibleModels);
    }

    [Fact]
    public async Task UpdateProductAsync_camera_lens_protector_synchronizes_fits_isolates_shared_model_and_rejects_invalid()
    {
        SeedCatalog(out var phone1, out var appleIdModel);
        var phoneCategory = Context.Categories.First(c => c.Name == "Phone");
        var phone2 = new Model { ManufacturerId = 1, CategoryId = phoneCategory.Id, Name = "iPhone 16 Pro" };
        Context.Models.Add(phone2);
        Context.SaveChanges();

        var created = await _service.CreateCameraLensProtectorsAsync(new CreateCameraLensProtectorInputModel
        {
            SellerId = 1,
            ManufacturerId = 1,
            CompatibleModelIds = [phone1.Id],
            Notes = "Initial",
            Price = 1_000_000,
            Count = 2,
        });
        Assert.True(created.Succeeded);

        var units = await Context.Products
            .AsNoTracking()
            .OrderBy(p => p.Id)
            .ToListAsync();
        var unit1 = units[0];
        var unit2 = units[1];

        var noChange = await _service.UpdateProductAsync(new EditProductInputModel
        {
            ProductId = unit1.Id,
            Type = "Camera Lens Protector",
            Identifier = unit1.Barcode,
            PaidPrice = 1_000_000,
            FinishedPrice = unit1.Price,
            Notes = "Initial",
            CompatibleModels = [phone1.Id],
        });
        Assert.True(noChange.Succeeded);
        Assert.False(noChange.Changed);

        var emptyReject = await _service.UpdateProductAsync(new EditProductInputModel
        {
            ProductId = unit1.Id,
            Type = "Camera Lens Protector",
            Identifier = unit1.Barcode,
            PaidPrice = 1_000_000,
            FinishedPrice = unit1.Price,
            CompatibleModels = [],
        });
        Assert.False(emptyReject.Succeeded);
        Assert.Equal(nameof(EditProductInputModel.CompatibleModels), emptyReject.ErrorField);

        var nonPhoneReject = await _service.UpdateProductAsync(new EditProductInputModel
        {
            ProductId = unit1.Id,
            Type = "Camera Lens Protector",
            Identifier = unit1.Barcode,
            PaidPrice = 1_000_000,
            FinishedPrice = unit1.Price,
            CompatibleModels = [appleIdModel.Id],
        });
        Assert.False(nonPhoneReject.Succeeded);
        Assert.Equal(nameof(EditProductInputModel.CompatibleModels), nonPhoneReject.ErrorField);

        // Update unit1 to phone2 only -> unit1 moves to a new Model, unit2 stays on original Model.
        var updateToPhone2 = await _service.UpdateProductAsync(new EditProductInputModel
        {
            ProductId = unit1.Id,
            Type = "Camera Lens Protector",
            Identifier = unit1.Barcode,
            PaidPrice = 1_000_000,
            FinishedPrice = unit1.Price,
            Notes = "  Updated  ",
            CompatibleModels = [phone2.Id],
        });
        Assert.True(updateToPhone2.Succeeded);
        Assert.True(updateToPhone2.Changed);

        var reloaded1 = await Context.Products.AsNoTracking()
            .Include(p => p.ModelNavigation)
            .Include(p => p.CameraLensProtectorProfile!).ThenInclude(c => c.ModelFits)
            .SingleAsync(p => p.Id == unit1.Id);
        var reloaded2 = await Context.Products.AsNoTracking()
            .Include(p => p.ModelNavigation)
            .SingleAsync(p => p.Id == unit2.Id);

        Assert.Equal("Updated", reloaded1.CameraLensProtectorProfile!.Notes);
        Assert.Equal("iPhone 16 Pro Camera Lens Protector", reloaded1.ModelNavigation.Name);
        Assert.Equal(unit2.ModelId, reloaded2.ModelId);
        Assert.Equal("iPhone 16 Camera Lens Protector", reloaded2.ModelNavigation.Name);
        Assert.Single(reloaded1.CameraLensProtectorProfile.ModelFits);
        Assert.Equal(phone2.Id, reloaded1.CameraLensProtectorProfile.ModelFits.Single().ModelId);

        // Re-adding phone1 revives/adds fit without error and updates fits.
        var reAddPhone1 = await _service.UpdateProductAsync(new EditProductInputModel
        {
            ProductId = unit1.Id,
            Type = "Camera Lens Protector",
            Identifier = unit1.Barcode,
            PaidPrice = 1_000_000,
            FinishedPrice = unit1.Price,
            Notes = "Updated",
            CompatibleModels = [phone1.Id, phone2.Id],
        });
        Assert.True(reAddPhone1.Succeeded);
        Assert.True(reAddPhone1.Changed);

        var fitModelIds = await Context.CameraLensProtectorModelFits
            .Where(f => f.CameraLensProtectorId == reloaded1.CameraLensProtectorProfile.Id)
            .Select(f => f.ModelId)
            .ToListAsync();
        Assert.Equal(2, fitModelIds.Count);
        Assert.Contains(phone1.Id, fitModelIds);
        Assert.Contains(phone2.Id, fitModelIds);
    }

    // ── SoftDeleteProductsAsync ──────────────────────────

    [Fact]
    public async Task SoftDeleteProductsAsync_soft_deletes_multiple_products_and_preserves_transactions()
    {
        SeedCatalog(out var phoneModel, out _);
        var phoneProduct = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = phoneProduct.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();

        var protectorResult = await _service.CreateCameraLensProtectorsAsync(new CreateCameraLensProtectorInputModel
        {
            SellerId = 1,
            ManufacturerId = 1,
            CompatibleModelIds = [phoneModel.Id],
            Price = 500_000,
            Count = 1,
        });
        Assert.True(protectorResult.Succeeded);
        var protectorId = protectorResult.EntityId!.Value;

        var customerPerson = new Person { FirstName = "Buyer", LastName = "One", PhoneNumber = "09120000088" };
        Context.People.Add(customerPerson);
        Context.SaveChanges();
        var customer = new Customer { PersonId = customerPerson.Id, NationalId = "8888888888" };
        Context.Customers.Add(customer);
        Context.SaveChanges();
        Context.Transactions.Add(new Transaction
        {
            ProductId = protectorId,
            SellerId = 1,
            CustomerId = customer.Id,
            FinishedPrice = 600_000,
            Date = DateTime.Today,
            Direction = TransactionDirection.Sell,
        });
        Context.SaveChanges();

        var result = await _service.SoftDeleteProductsAsync([phoneProduct.Id, protectorId]);

        Assert.True(result.Succeeded);
        Assert.Empty(await _service.GetInventoryRowsAsync("all"));
        Assert.Null(await _service.GetDetailsAsync(phoneProduct.Id, "phone"));
        Assert.Null(await _service.GetDetailsAsync(protectorId, "cameralensprotector"));
        Assert.True(Context.Products.IgnoreQueryFilters().Single(p => p.Id == phoneProduct.Id).IsDeleted);
        Assert.True(Context.Products.IgnoreQueryFilters().Single(p => p.Id == protectorId).IsDeleted);
        Assert.Equal(2, Context.Transactions.IgnoreQueryFilters().Count(t => t.ProductId == protectorId));
    }

    [Fact]
    public async Task SoftDeleteProductsAsync_deduplicates_duplicate_ids()
    {
        var p1 = TestDataHelpers.CreateProduct(Context);
        var p2 = TestDataHelpers.CreateProduct(Context);

        var result = await _service.SoftDeleteProductsAsync([p1.Id, p1.Id, p2.Id, p1.Id]);

        Assert.True(result.Succeeded);
        Assert.True(Context.Products.IgnoreQueryFilters().Single(p => p.Id == p1.Id).IsDeleted);
        Assert.True(Context.Products.IgnoreQueryFilters().Single(p => p.Id == p2.Id).IsDeleted);
    }

    [Fact]
    public async Task SoftDeleteProductsAsync_rejects_empty_and_non_positive_ids()
    {
        var p1 = TestDataHelpers.CreateProduct(Context);

        var empty = await _service.SoftDeleteProductsAsync([]);
        Assert.False(empty.Succeeded);
        Assert.Equal("Select at least one product to remove.", empty.Message);

        var nonPositive = await _service.SoftDeleteProductsAsync([p1.Id, 0]);
        Assert.False(nonPositive.Succeeded);
        Assert.Equal("Select valid products to remove.", nonPositive.Message);

        var negative = await _service.SoftDeleteProductsAsync([-1]);
        Assert.False(negative.Succeeded);
        Assert.Equal("Select valid products to remove.", negative.Message);

        Assert.False(Context.Products.IgnoreQueryFilters().Single(p => p.Id == p1.Id).IsDeleted);
    }

    [Fact]
    public async Task SoftDeleteProductsAsync_is_atomic_when_any_id_is_missing_or_already_deleted()
    {
        var live = TestDataHelpers.CreateProduct(Context);
        var alreadyDeleted = TestDataHelpers.CreateProduct(Context);
        alreadyDeleted.IsDeleted = true;
        Context.SaveChanges();

        var withMissing = await _service.SoftDeleteProductsAsync([live.Id, 999999]);
        Assert.False(withMissing.Succeeded);
        Assert.Equal("One or more selected products could not be found.", withMissing.Message);
        Assert.False(Context.Products.IgnoreQueryFilters().Single(p => p.Id == live.Id).IsDeleted);

        var withAlreadyDeleted = await _service.SoftDeleteProductsAsync([live.Id, alreadyDeleted.Id]);
        Assert.False(withAlreadyDeleted.Succeeded);
        Assert.Equal("One or more selected products could not be found.", withAlreadyDeleted.Message);
        Assert.False(Context.Products.IgnoreQueryFilters().Single(p => p.Id == live.Id).IsDeleted);
    }

    [Fact]
    public async Task SearchInventoryAsync_returns_empty_when_query_and_filters_are_unset()
    {
        SeedCatalog(out var phoneModel, out _);
        var product = new Product { ModelId = phoneModel.Id, Barcode = "B-EMPTY-1", Price = 50_000_000 };
        Context.Products.Add(product);
        Context.SaveChanges();
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();

        var defaultResult = await _service.SearchInventoryAsync(null);
        var allResult = await _service.SearchInventoryAsync("   ", "all", "all");

        Assert.Empty(defaultResult.Items);
        Assert.Equal(0, defaultResult.TotalCount);
        Assert.Empty(allResult.Items);
        Assert.Equal(0, allResult.TotalCount);
    }

    [Fact]
    public async Task SearchInventoryAsync_matches_across_product_types_imei2_barcode_email_part_number_and_color()
    {
        SeedCatalog(out var phoneModel, out var appleIdModel);
        var color = new MobileShop.Models.Entities.Color { Name = "Titanium" };
        Context.Colors.Add(color);
        Context.SaveChanges();

        var partNumber = new PartNumber { ModelId = phoneModel.Id, Code = "ZAA", SupportsDualSim = true, SupportsEsim = true };
        Context.PartNumbers.Add(partNumber);
        Context.SaveChanges();

        var phoneProduct = new Product
        {
            ModelId = phoneModel.Id,
            ColorId = color.Id,
            Barcode = "BAR-PHONE-99",
            Price = 75_000_000,
        };
        Context.Products.Add(phoneProduct);
        Context.SaveChanges();
        Context.Phones.Add(new Phone
        {
            ProductId = phoneProduct.Id,
            PartNumberId = partNumber.Id,
            IMEI1 = "111111111111111",
            IMEI2 = "222222222222222",
        });

        var appleIdProduct = new Product
        {
            ModelId = appleIdModel.Id,
            Barcode = "BAR-APPLEID-77",
            Price = 1_500_000,
        };
        Context.Products.Add(appleIdProduct);
        Context.SaveChanges();
        Context.AppleIds.Add(new AppleId
        {
            ProductId = appleIdProduct.Id,
            Email = "vip.shop@example.com",
            Password = "Secret123!",
        });
        Context.SaveChanges();

        var byImei2 = await _service.SearchInventoryAsync("222222222222222");
        var byBarcode = await _service.SearchInventoryAsync("BAR-PHONE-99");
        var byPartNumber = await _service.SearchInventoryAsync("ZAA");
        var byColor = await _service.SearchInventoryAsync("titanium");
        var byEmail = await _service.SearchInventoryAsync("vip.shop");

        Assert.Equal(phoneProduct.Id, Assert.Single(byImei2.Items).ProductId);
        Assert.Equal(phoneProduct.Id, Assert.Single(byBarcode.Items).ProductId);
        Assert.Equal(phoneProduct.Id, Assert.Single(byPartNumber.Items).ProductId);
        Assert.Equal(phoneProduct.Id, Assert.Single(byColor.Items).ProductId);
        Assert.Equal(appleIdProduct.Id, Assert.Single(byEmail.Items).ProductId);
    }

    [Fact]
    public async Task SearchInventoryAsync_matches_multi_token_queries_and_compatible_models()
    {
        SeedCatalog(out var phoneModel, out _);
        var caseCategory = new Category { Name = "Case" };
        Context.Categories.Add(caseCategory);
        Context.SaveChanges();

        var spigen = new Manufacturer { Name = "Spigen" };
        Context.Manufacturers.Add(spigen);
        Context.SaveChanges();

        var caseModel = new Model { ManufacturerId = spigen.Id, CategoryId = caseCategory.Id, Name = "Ultra Hybrid" };
        Context.Models.Add(caseModel);
        Context.SaveChanges();

        var caseProduct = new Product
        {
            ModelId = caseModel.Id,
            Barcode = "CASE-ULTRA-1",
            Price = 1_200_000,
            CaseProfile = new Case
            {
                ModelFits = [new CaseModelFit { ModelId = phoneModel.Id, ModelNavigation = phoneModel }],
            },
        };
        Context.Products.Add(caseProduct);
        Context.SaveChanges();

        var multiToken = await _service.SearchInventoryAsync("spigen iphone 16");
        var noMatch = await _service.SearchInventoryAsync("spigen samsung");

        Assert.Equal(caseProduct.Id, Assert.Single(multiToken.Items).ProductId);
        Assert.Empty(noMatch.Items);
    }

    [Fact]
    public async Task SearchInventoryAsync_filters_by_type_and_availability_orders_available_first_and_reports_total_count()
    {
        SeedCatalog(out var phoneModel, out var appleIdModel);
        var soldPhoneProduct = new Product { ModelId = phoneModel.Id, Barcode = "P-SOLD", Price = 60_000_000 };
        var availPhoneA = new Product { ModelId = phoneModel.Id, Barcode = "P-AVAIL-A", Price = 62_000_000 };
        var availPhoneB = new Product { ModelId = phoneModel.Id, Barcode = "P-AVAIL-B", Price = 64_000_000 };
        var availAppleId = new Product { ModelId = appleIdModel.Id, Barcode = "A-AVAIL", Price = 1_000_000 };
        Context.Products.AddRange(soldPhoneProduct, availPhoneA, availPhoneB, availAppleId);
        Context.SaveChanges();

        Context.Phones.AddRange(
            new Phone { ProductId = soldPhoneProduct.Id, IMEI1 = TestDataHelpers.GenerateImei() },
            new Phone { ProductId = availPhoneA.Id, IMEI1 = TestDataHelpers.GenerateImei() },
            new Phone { ProductId = availPhoneB.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.AppleIds.Add(new AppleId { ProductId = availAppleId.Id, Email = "avail@example.com", Password = "Secret123!" });
        Context.Transactions.Add(new Transaction
        {
            ProductId = soldPhoneProduct.Id,
            SellerId = 1,
            CustomerId = 1,
            FinishedPrice = 65_000_000,
            Direction = TransactionDirection.Sell,
            Date = new DateTime(2026, 4, 1),
        });
        Context.SaveChanges();

        var allPhonesCapped = await _service.SearchInventoryAsync(null, "phone", "all", take: 2);
        Assert.Equal(3, allPhonesCapped.TotalCount);
        Assert.Equal(2, allPhonesCapped.Items.Count);
        Assert.All(allPhonesCapped.Items, item => Assert.False(item.IsSold));

        var soldOnly = await _service.SearchInventoryAsync(null, "phone", "sold", take: 20);
        Assert.Equal(1, soldOnly.TotalCount);
        Assert.Equal(soldPhoneProduct.Id, Assert.Single(soldOnly.Items).ProductId);

        var availableOnly = await _service.SearchInventoryAsync(null, "all", "available", take: 20);
        Assert.Equal(3, availableOnly.TotalCount);
        Assert.DoesNotContain(availableOnly.Items, item => item.IsSold);
    }

    [Fact]
    public async Task SearchInventoryAsync_excludes_soft_deleted_products_and_populates_suggested_price()
    {
        SeedCatalog(out var phoneModel, out _);
        var live = new Product { ModelId = phoneModel.Id, Barcode = "LIVE-99", Price = 82_000_000 };
        var deleted = new Product { ModelId = phoneModel.Id, Barcode = "DEL-99", Price = 85_000_000, IsDeleted = true };
        Context.Products.AddRange(live, deleted);
        Context.SaveChanges();
        Context.Phones.AddRange(
            new Phone { ProductId = live.Id, IMEI1 = TestDataHelpers.GenerateImei() },
            new Phone { ProductId = deleted.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();

        var result = await _service.SearchInventoryAsync("99");

        var item = Assert.Single(result.Items);
        Assert.Equal(live.Id, item.ProductId);
        Assert.Equal(82_000_000, item.SuggestedPrice);
    }

    [Fact]
    public async Task GetDetailsAsync_populates_catalog_price_for_products()
    {
        SeedCatalog(out var phoneModel, out var appleIdModel);
        var glassCategory = Context.Categories.Single(c => c.Name == "Glass");
        var manufacturer = Context.Manufacturers.Single(m => m.Name == "Apple");
        var glassModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = glassCategory.Id, Name = "iPhone 16 Glass" };
        Context.Models.Add(glassModel);
        Context.SaveChanges();

        var phoneProduct = new Product { ModelId = phoneModel.Id, Barcode = "PRICE-P", Price = 91_000_000 };
        var appleIdProduct = new Product { ModelId = appleIdModel.Id, Barcode = "PRICE-A", Price = 2_400_000 };
        var glassProduct = new Product { ModelId = glassModel.Id, Barcode = "PRICE-G", Price = 450_000, GlassProfile = new Glass { Notes = "Clear" } };
        Context.Products.AddRange(phoneProduct, appleIdProduct, glassProduct);
        Context.SaveChanges();

        Context.Phones.Add(new Phone { ProductId = phoneProduct.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.AppleIds.Add(new AppleId { ProductId = appleIdProduct.Id, Email = "price@example.com", Password = "Secret123!" });
        Context.SaveChanges();

        var phoneDetails = await _service.GetDetailsAsync(phoneProduct.Id, "phone");
        var appleIdDetails = await _service.GetDetailsAsync(appleIdProduct.Id, "appleid");
        var glassDetails = await _service.GetDetailsAsync(glassProduct.Id, "glass");

        Assert.Equal(91_000_000, phoneDetails!.Price);
        Assert.Equal(2_400_000, appleIdDetails!.Price);
        Assert.Equal(450_000, glassDetails!.Price);
    }

    [Fact]
    public async Task Create_paths_allow_null_price_and_reject_profit_without_paid_price()
    {
        SeedCatalog(out var phoneModel, out _);
        var tabletCategory = new Category { Name = "Tablet" };
        var cableCategory = new Category { Name = "Cable" };
        Context.Categories.AddRange(tabletCategory, cableCategory);
        Context.SaveChanges();

        var apple = Context.Manufacturers.Single(m => m.Name == "Apple");
        var tabletModel = new Model { ManufacturerId = apple.Id, CategoryId = tabletCategory.Id, Name = "iPad Air" };
        var cableModel = new Model { ManufacturerId = apple.Id, CategoryId = cableCategory.Id, Name = "USB-C Cable" };
        Context.Models.AddRange(tabletModel, cableModel);
        Context.SaveChanges();

        Assert.True((await _service.CreatePhoneAsync(new CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            ModelId = phoneModel.Id,
            IMEI1 = TestDataHelpers.GenerateImei(),
            Price = null,
        })).Succeeded);

        Assert.True((await _service.CreateGlassesAsync(new CreateGlassInputModel
        {
            SellerId = 1,
            GlassManufacturerId = apple.Id,
            CompatibleModelIds = [phoneModel.Id],
            Price = null,
            Count = 1,
        })).Succeeded);

        Assert.True((await _service.CreateCasesAsync(new CreateCaseInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            CompatibleModelIds = [phoneModel.Id],
            Price = null,
            Count = 1,
        })).Succeeded);

        Assert.True((await _service.CreateCameraLensProtectorsAsync(new CreateCameraLensProtectorInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            CompatibleModelIds = [phoneModel.Id],
            Price = null,
            Count = 1,
        })).Succeeded);

        Assert.True((await _service.CreateTabletAsync(new CreateTabletInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            ModelId = tabletModel.Id,
            Price = null,
        })).Succeeded);

        Assert.True((await _service.CreateCablesAsync(new CreateCableInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            ModelId = cableModel.Id,
            Connector1Id = ConnectorTestData.UsbC,
            Connector2Id = ConnectorTestData.UsbC,
            Length = 1m,
            Price = null,
            Count = 1,
        })).Succeeded);

        Assert.True((await _service.CreateAppleIdAsync(new CreateAppleIdInputModel
        {
            SellerId = 1,
            Email = "unpriced@example.com",
            Password = "Password123!",
            Price = null,
        })).Succeeded);

        Assert.Equal(7, await Context.Products.CountAsync());
        Assert.All(await Context.Products.ToListAsync(), product => Assert.Null(product.Price));
        Assert.Equal(7, await Context.Transactions.CountAsync(t => t.Direction == TransactionDirection.Buy));
        Assert.All(await Context.Transactions.ToListAsync(), buy => Assert.Null(buy.FinishedPrice));

        var withProfitPercent = await _service.CreatePhoneAsync(new CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            ModelId = phoneModel.Id,
            IMEI1 = TestDataHelpers.GenerateImei(),
            Price = null,
            ProfitPercent = 10m,
        });
        Assert.False(withProfitPercent.Succeeded);
        Assert.Equal("Enter a paid price when setting profit.", withProfitPercent.Message);
        Assert.Equal(nameof(CreatePhoneInputModel.Price), withProfitPercent.ErrorField);

        var withProfitAmount = await _service.CreateCasesAsync(new CreateCaseInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            CompatibleModelIds = [phoneModel.Id],
            Price = null,
            ProfitAmount = 5_000,
        });
        Assert.False(withProfitAmount.Succeeded);
        Assert.Equal("Enter a paid price when setting profit.", withProfitAmount.Message);
        Assert.Equal(nameof(CreateCaseInputModel.Price), withProfitAmount.ErrorField);
    }

    [Fact]
    public async Task UpdateProductAsync_edits_paid_and_finished_prices_separately_and_enforces_buy_transaction_guard()
    {
        SeedCatalog(out var phoneModel, out _);
        var apple = Context.Manufacturers.Single(m => m.Name == "Apple");
        var created = await _service.CreatePhoneAsync(new CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            ModelId = phoneModel.Id,
            IMEI1 = TestDataHelpers.GenerateImei(),
            Price = 10_000_000,
            ProfitAmount = 2_000_000,
        });
        Assert.True(created.Succeeded);

        var phone = await Context.Phones.AsNoTracking().SingleAsync(p => p.Id == created.EntityId);
        var product = await Context.Products.AsNoTracking().SingleAsync(p => p.Id == phone.ProductId);

        // Edit PaidPrice only -> FinishedPrice remains 12_000_000
        var paidOnly = await _service.UpdateProductAsync(new EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Phone",
            Identifier = product.Barcode,
            IMEI1 = phone.IMEI1,
            PaidPrice = 9_500_000,
            FinishedPrice = 12_000_000,
        });
        Assert.True(paidOnly.Succeeded);
        Assert.True(paidOnly.Changed);

        var afterPaidEdit = await Context.Products.AsNoTracking().Include(p => p.Transactions).SingleAsync(p => p.Id == product.Id);
        Assert.Equal(12_000_000, afterPaidEdit.Price);
        Assert.Equal(9_500_000, afterPaidEdit.Transactions.Single(t => t.Direction == TransactionDirection.Buy).FinishedPrice);

        // Edit FinishedPrice only (even below PaidPrice) -> PaidPrice remains 9_500_000
        var finishedOnly = await _service.UpdateProductAsync(new EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Phone",
            Identifier = product.Barcode,
            IMEI1 = phone.IMEI1,
            PaidPrice = 9_500_000,
            FinishedPrice = 9_000_000,
        });
        Assert.True(finishedOnly.Succeeded);
        Assert.True(finishedOnly.Changed);

        var afterFinishedEdit = await Context.Products.AsNoTracking().Include(p => p.Transactions).SingleAsync(p => p.Id == product.Id);
        Assert.Equal(9_000_000, afterFinishedEdit.Price);
        Assert.Equal(9_500_000, afterFinishedEdit.Transactions.Single(t => t.Direction == TransactionDirection.Buy).FinishedPrice);

        // Clear FinishedPrice to null -> PaidPrice still preserved
        var clearedFinished = await _service.UpdateProductAsync(new EditProductInputModel
        {
            ProductId = product.Id,
            Type = "Phone",
            Identifier = product.Barcode,
            IMEI1 = phone.IMEI1,
            PaidPrice = 9_500_000,
            FinishedPrice = null,
        });
        Assert.True(clearedFinished.Succeeded);
        Assert.True(clearedFinished.Changed);
        var detailsAfterClear = await _service.GetDetailsAsync(product.Id, "phone");
        Assert.Null(detailsAfterClear!.Price);
        Assert.Equal(9_500_000, detailsAfterClear.PaidPrice);

        var inventoryRow = Assert.Single(await _service.GetInventoryRowsAsync("phone"));
        Assert.Null(inventoryRow.SuggestedPrice);

        // Product without a Buy transaction rejects non-null PaidPrice cleanly
        var orphanProduct = TestDataHelpers.CreateProduct(Context);
        Context.Tablets.Add(new Tablet { ProductId = orphanProduct.Id });
        await Context.SaveChangesAsync();

        var rejectedPaid = await _service.UpdateProductAsync(new EditProductInputModel
        {
            ProductId = orphanProduct.Id,
            Type = "Tablet",
            Identifier = orphanProduct.Barcode,
            PaidPrice = 5_000_000,
            FinishedPrice = orphanProduct.Price,
        });
        Assert.False(rejectedPaid.Succeeded);
        Assert.Equal(nameof(EditProductInputModel.PaidPrice), rejectedPaid.ErrorField);
        Assert.Equal("This product has no purchase transaction to attach a paid price to.", rejectedPaid.Message);
    }

    // ── Bulk Edit ─────────────────────────────────────────────

    [Fact]
    public async Task GetProductsForBulkEditAsync_rejects_empty_missing_and_mixed_types()
    {
        SeedCatalog(out var phoneModel, out _);
        var apple = Context.Manufacturers.Single(m => m.Name == "Apple");

        var phoneResult = await _service.CreatePhoneAsync(new CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            ModelId = phoneModel.Id,
            IMEI1 = TestDataHelpers.GenerateImei(),
            Price = 50_000_000,
        });
        Assert.True(phoneResult.Succeeded);
        var phoneProductId = (await Context.Phones.AsNoTracking().SingleAsync(p => p.Id == phoneResult.EntityId)).ProductId;

        var appleIdResult = await _service.CreateAppleIdAsync(new CreateAppleIdInputModel
        {
            SellerId = 1,
            Email = "mixed-check@example.com",
            Password = "Password123!",
            Price = 1_500_000,
        });
        Assert.True(appleIdResult.Succeeded);
        var appleIdProductId = (await Context.AppleIds.AsNoTracking().SingleAsync(a => a.Id == appleIdResult.EntityId)).ProductId;

        var empty = await _service.GetProductsForBulkEditAsync([]);
        Assert.False(empty.Succeeded);

        var missing = await _service.GetProductsForBulkEditAsync([phoneProductId, 999999]);
        Assert.False(missing.Succeeded);

        var mixed = await _service.GetProductsForBulkEditAsync([phoneProductId, appleIdProductId]);
        Assert.False(mixed.Succeeded);
        Assert.Equal("Select products of the same type to edit them in bulk.", mixed.ErrorMessage);
    }

    [Fact]
    public async Task BulkUpdateProductsAsync_phones_same_model_vs_different_models_preserves_unique_fields()
    {
        SeedCatalog(out var iphone16, out _);
        var phoneCategory = Context.Categories.Single(c => c.Name == "Phone");
        var apple = Context.Manufacturers.Single(m => m.Name == "Apple");
        var iphone16Pro = new Model { ManufacturerId = apple.Id, CategoryId = phoneCategory.Id, Name = "iPhone 16 Pro" };
        Context.Models.Add(iphone16Pro);
        var black = new MobileShop.Models.Entities.Color { Name = "Black" };
        var silver = new MobileShop.Models.Entities.Color { Name = "Silver" };
        Context.Colors.AddRange(black, silver);
        await Context.SaveChangesAsync();

        var pn16A = new PartNumber { ModelId = iphone16.Id, Code = "ZAA" };
        var pn16B = new PartNumber { ModelId = iphone16.Id, Code = "LL/A" };
        Context.PartNumbers.AddRange(pn16A, pn16B);
        await Context.SaveChangesAsync();

        var imei1A = "111111111111101";
        var imei2A = "222222222222201";
        var imei1B = "111111111111102";
        var imei1C = "111111111111103";

        var createA = await _service.CreatePhoneAsync(new CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            ModelId = iphone16.Id,
            ColorId = black.Id,
            PartNumberId = pn16A.Id,
            IMEI1 = imei1A,
            IMEI2 = imei2A,
            SupportsDualSim = true,
            SupportsEsim = false,
            Price = 50_000_000,
            ProfitAmount = 5_000_000,
        });
        var createB = await _service.CreatePhoneAsync(new CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            ModelId = iphone16.Id,
            ColorId = silver.Id,
            PartNumberId = pn16A.Id,
            IMEI1 = imei1B,
            SupportsDualSim = false,
            SupportsEsim = true,
            Price = 52_000_000,
            ProfitAmount = 5_000_000,
        });
        var createC = await _service.CreatePhoneAsync(new CreatePhoneInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            ModelId = iphone16Pro.Id,
            ColorId = silver.Id,
            IMEI1 = imei1C,
            Price = 70_000_000,
        });
        Assert.True(createA.Succeeded && createB.Succeeded && createC.Succeeded);

        var phoneA = await Context.Phones.AsNoTracking().Include(p => p.ProductNavigation).SingleAsync(p => p.Id == createA.EntityId);
        var phoneB = await Context.Phones.AsNoTracking().Include(p => p.ProductNavigation).SingleAsync(p => p.Id == createB.EntityId);
        var phoneC = await Context.Phones.AsNoTracking().Include(p => p.ProductNavigation).SingleAsync(p => p.Id == createC.EntityId);
        var origBarcodeA = phoneA.ProductNavigation.Barcode;
        var origBarcodeB = phoneB.ProductNavigation.Barcode;

        // Same-model context detects SharedModelId and mixed vs common states accurately
        var sameContext = await _service.GetProductsForBulkEditAsync([phoneA.ProductId, phoneB.ProductId]);
        Assert.True(sameContext.Succeeded);
        Assert.Equal("Phone", sameContext.Type);
        Assert.Equal(iphone16.Id, sameContext.SharedModelId);
        Assert.True(sameContext.AllHaveBuyTransaction);
        Assert.True(sameContext.ColorId.IsMixed);
        Assert.False(sameContext.PartNumberId.IsMixed);
        Assert.Equal(pn16A.Id, sameContext.PartNumberId.Value);
        Assert.True(sameContext.PaidPrice.IsMixed);
        Assert.True(sameContext.SupportsDualSim.IsMixed);

        // Same-model bulk update edits PartNumber, SIMs, Guarantee, Notes while keeping IMEIs & Barcodes untouched
        var expiry = new DateTime(2028, 6, 15);
        var updateSame = await _service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = [phoneA.ProductId, phoneB.ProductId],
            Type = "Phone",
            UpdatePartNumberId = true,
            PartNumberId = pn16B.Id,
            UpdateSupportsDualSim = true,
            SupportsDualSim = true,
            UpdateSupportsEsim = true,
            SupportsEsim = true,
            UpdateGuarantee = true,
            GuaranteeCorporation = "Shop Care",
            GuaranteeExpiry = expiry,
            GuaranteeNotes = "1 year",
            UpdateNotes = true,
            Notes = "Batch verified",
        });
        Assert.True(updateSame.Succeeded);
        Assert.True(updateSame.Changed);

        // Re-submitting identical state reports no changes
        var noOp = await _service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = [phoneA.ProductId, phoneB.ProductId],
            Type = "Phone",
            UpdatePartNumberId = true,
            PartNumberId = pn16B.Id,
            UpdateSupportsDualSim = true,
            SupportsDualSim = true,
            UpdateSupportsEsim = true,
            SupportsEsim = true,
            UpdateGuarantee = true,
            GuaranteeCorporation = "Shop Care",
            GuaranteeExpiry = expiry,
            GuaranteeNotes = "1 year",
            UpdateNotes = true,
            Notes = "Batch verified",
        });
        Assert.True(noOp.Succeeded);
        Assert.False(noOp.Changed);
        Assert.Equal("No changes were made.", noOp.Message);

        var reloadedA = await Context.Products.AsNoTracking()
            .Include(p => p.PhoneProfile)
            .Include(p => p.GuaranteeProfile)
            .SingleAsync(p => p.Id == phoneA.ProductId);
        var reloadedB = await Context.Products.AsNoTracking()
            .Include(p => p.PhoneProfile)
            .Include(p => p.GuaranteeProfile)
            .SingleAsync(p => p.Id == phoneB.ProductId);

        Assert.Equal(origBarcodeA, reloadedA.Barcode);
        Assert.Equal(origBarcodeB, reloadedB.Barcode);
        Assert.Equal(imei1A, reloadedA.PhoneProfile!.IMEI1);
        Assert.Equal(imei2A, reloadedA.PhoneProfile.IMEI2);
        Assert.Equal(imei1B, reloadedB.PhoneProfile!.IMEI1);
        Assert.Equal(pn16B.Id, reloadedA.PhoneProfile.PartNumberId);
        Assert.Equal(pn16B.Id, reloadedB.PhoneProfile.PartNumberId);
        Assert.True(reloadedA.PhoneProfile.SupportsDualSim);
        Assert.True(reloadedA.PhoneProfile.SupportsEsim);
        Assert.True(reloadedB.PhoneProfile.SupportsDualSim);
        Assert.True(reloadedB.PhoneProfile.SupportsEsim);
        Assert.Equal(black.Id, reloadedA.ColorId);
        Assert.Equal(silver.Id, reloadedB.ColorId);
        Assert.Equal("Shop Care", reloadedA.GuaranteeProfile!.Corporation);
        Assert.Equal("Shop Care", reloadedB.GuaranteeProfile!.Corporation);
        Assert.Equal("Batch verified", reloadedA.PhoneProfile.Notes);
        Assert.Equal("Batch verified", reloadedB.PhoneProfile.Notes);

        // Cross-model phones -> SharedModelId is null and UpdatePartNumberId is rejected atomically
        var crossContext = await _service.GetProductsForBulkEditAsync([phoneA.ProductId, phoneC.ProductId]);
        Assert.True(crossContext.Succeeded);
        Assert.Null(crossContext.SharedModelId);

        var crossPartNumberReject = await _service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = [phoneA.ProductId, phoneC.ProductId],
            Type = "Phone",
            UpdatePartNumberId = true,
            PartNumberId = pn16A.Id,
            UpdateNotes = true,
            Notes = "Should roll back",
        });
        Assert.False(crossPartNumberReject.Succeeded);
        Assert.Equal(nameof(BulkEditProductsInputModel.PartNumberId), crossPartNumberReject.ErrorField);
        Assert.Equal("Batch verified", (await Context.Phones.AsNoTracking().SingleAsync(p => p.Id == phoneA.Id)).Notes);

        // Clear guarantee removes GuaranteeProfile cleanly
        var clearGuarantee = await _service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = [phoneA.ProductId, phoneB.ProductId],
            Type = "Phone",
            ClearGuarantee = true,
        });
        Assert.True(clearGuarantee.Succeeded);
        Assert.True(clearGuarantee.Changed);
        Assert.Null((await Context.Products.AsNoTracking().Include(p => p.GuaranteeProfile).SingleAsync(p => p.Id == phoneA.ProductId)).GuaranteeProfile);
        Assert.Null((await Context.Products.AsNoTracking().Include(p => p.GuaranteeProfile).SingleAsync(p => p.Id == phoneB.ProductId)).GuaranteeProfile);
        Assert.False(await Context.Guarantees.IgnoreQueryFilters().AnyAsync(g => g.ProductId == phoneA.ProductId || g.ProductId == phoneB.ProductId));
    }

    [Fact]
    public async Task BulkUpdateProductsAsync_glasses_updates_fits_and_rebuilds_model_names()
    {
        SeedCatalog(out var phone1, out _);
        var phoneCategory = Context.Categories.Single(c => c.Name == "Phone");
        var apple = Context.Manufacturers.Single(m => m.Name == "Apple");
        var phone2 = new Model { ManufacturerId = apple.Id, CategoryId = phoneCategory.Id, Name = "iPhone 16 Pro" };
        Context.Models.Add(phone2);
        await Context.SaveChangesAsync();

        var created = await _service.CreateGlassesAsync(new CreateGlassInputModel
        {
            SellerId = 1,
            GlassManufacturerId = apple.Id,
            CompatibleModelIds = [phone1.Id],
            Price = 400_000,
            Count = 2,
        });
        Assert.True(created.Succeeded);

        var glassIds = await Context.Products
            .AsNoTracking()
            .Where(p => p.GlassProfile != null)
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .ToListAsync();
        Assert.Equal(2, glassIds.Count);

        var update = await _service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = glassIds,
            Type = "Glass",
            UpdateCompatibleModels = true,
            CompatibleModels = [phone1.Id, phone2.Id],
            UpdateNotes = true,
            Notes = "Matte privacy",
        });
        Assert.True(update.Succeeded);
        Assert.True(update.Changed);

        var updatedGlasses = await Context.Products
            .AsNoTracking()
            .Include(p => p.ModelNavigation)
            .Include(p => p.GlassProfile!).ThenInclude(g => g.ModelFits)
            .Where(p => glassIds.Contains(p.Id))
            .ToListAsync();

        Assert.All(updatedGlasses, glass =>
        {
            Assert.Equal("iPhone 16 / iPhone 16 Pro Glass", glass.ModelNavigation.Name);
            Assert.Equal("Matte privacy", glass.GlassProfile!.Notes);
            var fitModelIds = glass.GlassProfile.ModelFits.Where(f => !f.IsDeleted).Select(f => f.ModelId).OrderBy(id => id).ToArray();
            Assert.Equal(new[] { phone1.Id, phone2.Id }.OrderBy(id => id).ToArray(), fitModelIds);
        });
    }

    [Fact]
    public async Task BulkUpdateProductsAsync_power_banks_updates_ports_and_derives_port_count()
    {
        SeedCatalog(out _, out _);
        var pbCategory = new Category { Name = "PowerBank" };
        Context.Categories.Add(pbCategory);
        await Context.SaveChangesAsync();
        var apple = Context.Manufacturers.Single(m => m.Name == "Apple");
        var pbModel = new Model { ManufacturerId = apple.Id, CategoryId = pbCategory.Id, Name = "Anker 20K" };
        Context.Models.Add(pbModel);
        await Context.SaveChangesAsync();

        var created = await _service.CreatePowerBanksAsync(new CreatePowerBankInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            ModelId = pbModel.Id,
            CapacityMah = 20000,
            MaxWattage = 30,
            Pd = false,
            PortCount = 1,
            PortTypes = [ConnectorTestData.UsbA],
            Price = 2_000_000,
            Count = 2,
        });
        Assert.True(created.Succeeded);

        var pbIds = await Context.Products
            .AsNoTracking()
            .Where(p => p.PowerBankProfile != null)
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .ToListAsync();
        Assert.Equal(2, pbIds.Count);

        var update = await _service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = pbIds,
            Type = "Power Bank",
            UpdateMaxWattage = true,
            MaxWattage = 65,
            UpdatePd = true,
            Pd = true,
            UpdatePortTypes = true,
            PortTypes = [ConnectorTestData.UsbC, ConnectorTestData.UsbC, ConnectorTestData.UsbA],
        });
        Assert.True(update.Succeeded);
        Assert.True(update.Changed);

        var updated = await Context.Products
            .AsNoTracking()
            .Include(p => p.PowerBankProfile!).ThenInclude(pb => pb.Ports)
            .Where(p => pbIds.Contains(p.Id))
            .ToListAsync();

        Assert.All(updated, product =>
        {
            Assert.Equal(20000, product.PowerBankProfile!.CapacityMah);
            Assert.Equal(65, product.PowerBankProfile.MaxWattage);
            Assert.True(product.PowerBankProfile.Pd);
            Assert.Equal(3, product.PowerBankProfile.PortCount);
            var orderedConnectors = product.PowerBankProfile.Ports.OrderBy(pt => pt.PortNumber).Select(pt => pt.ConnectorId).ToArray();
            Assert.Equal([ConnectorTestData.UsbC, ConnectorTestData.UsbC, ConnectorTestData.UsbA], orderedConnectors);
        });
    }

    [Fact]
    public async Task BulkUpdateProductsAsync_accessories_edits_paid_and_finished_separately_and_rolls_back_atomically_on_error()
    {
        SeedCatalog(out _, out _);
        var cableCategory = new Category { Name = "Cable" };
        Context.Categories.Add(cableCategory);
        await Context.SaveChangesAsync();
        var apple = Context.Manufacturers.Single(m => m.Name == "Apple");
        var cableModel = new Model { ManufacturerId = apple.Id, CategoryId = cableCategory.Id, Name = "USB-C Pro Cable" };
        Context.Models.Add(cableModel);
        await Context.SaveChangesAsync();

        var created = await _service.CreateCablesAsync(new CreateCableInputModel
        {
            SellerId = 1,
            ManufacturerId = apple.Id,
            ModelId = cableModel.Id,
            Connector1Id = ConnectorTestData.UsbC,
            Connector2Id = ConnectorTestData.UsbA,
            Length = 1.0m,
            Price = 300_000,
            ProfitAmount = 100_000,
            Count = 2,
        });
        Assert.True(created.Succeeded);

        var cableIds = await Context.Products
            .AsNoTracking()
            .Where(p => p.CableProfile != null)
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .ToListAsync();
        Assert.Equal(2, cableIds.Count);

        // Update PaidPrice only -> FinishedPrice remains 400_000
        var paidUpdate = await _service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = cableIds,
            Type = "Cable",
            UpdatePaidPrice = true,
            PaidPrice = 280_000,
            UpdateCableLength = true,
            CableLength = 2.0m,
        });
        Assert.True(paidUpdate.Succeeded);
        Assert.True(paidUpdate.Changed);

        var afterPaid = await Context.Products.AsNoTracking().Include(p => p.Transactions).Include(p => p.CableProfile)
            .Where(p => cableIds.Contains(p.Id)).ToListAsync();
        Assert.All(afterPaid, item =>
        {
            Assert.Equal(400_000, item.Price);
            Assert.Equal(280_000, item.Transactions.Single(t => t.Direction == TransactionDirection.Buy).FinishedPrice);
            Assert.Equal(2.0m, item.CableProfile!.Length);
        });

        // Clear FinishedPrice to null only -> PaidPrice remains 280_000
        var clearFinished = await _service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = cableIds,
            Type = "Cable",
            UpdateFinishedPrice = true,
            FinishedPrice = null,
        });
        Assert.True(clearFinished.Succeeded);
        Assert.True(clearFinished.Changed);

        var afterClear = await Context.Products.AsNoTracking().Include(p => p.Transactions)
            .Where(p => cableIds.Contains(p.Id)).ToListAsync();
        Assert.All(afterClear, item =>
        {
            Assert.Null(item.Price);
            Assert.Equal(280_000, item.Transactions.Single(t => t.Direction == TransactionDirection.Buy).FinishedPrice);
        });

        // Add an orphan Cable without Buy transaction -> PaidPrice update is rejected atomically (first two keep old PaidPrice & Length)
        var orphanCable = TestDataHelpers.CreateProduct(Context);
        orphanCable.ModelId = cableModel.Id;
        orphanCable.Price = 500_000;
        Context.Cables.Add(new Cable { ProductId = orphanCable.Id, Connector1Id = ConnectorTestData.UsbC, Connector2Id = ConnectorTestData.UsbA, Length = 1.0m });
        await Context.SaveChangesAsync();

        var atomicReject = await _service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = [cableIds[0], orphanCable.Id],
            Type = "Cable",
            UpdatePaidPrice = true,
            PaidPrice = 999_000,
            UpdateFinishedPrice = true,
            FinishedPrice = 1_100_000,
        });
        Assert.False(atomicReject.Succeeded);
        Assert.Equal(nameof(BulkEditProductsInputModel.PaidPrice), atomicReject.ErrorField);

        var untouchedFirst = await Context.Products.AsNoTracking().Include(p => p.Transactions).SingleAsync(p => p.Id == cableIds[0]);
        var untouchedOrphan = await Context.Products.AsNoTracking().SingleAsync(p => p.Id == orphanCable.Id);
        Assert.Null(untouchedFirst.Price);
        Assert.Equal(280_000, untouchedFirst.Transactions.Single(t => t.Direction == TransactionDirection.Buy).FinishedPrice);
        Assert.Equal(500_000, untouchedOrphan.Price);
    }
}
