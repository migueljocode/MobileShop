namespace MobileShop.Tests.Services.DataServices.Dal;

public class ProductsDataServiceSqliteTests : SqliteRepoTestBase
{
    private ProductsDataService CreateService()
        => new(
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

    [Fact]
    public async Task SearchInventoryAsync_translates_on_sqlite_for_every_type_key()
    {
        var service = CreateService();
        string[] typeKeys =
        [
            "",
            "all",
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
            "cameralensprotector",
        ];

        foreach (var key in typeKeys)
        {
            var result = await service.SearchInventoryAsync("a", key);
            Assert.Equal(0, result.TotalCount);
        }

        var soldOnly = await service.SearchInventoryAsync(null, null, "sold");
        Assert.Equal(0, soldOnly.TotalCount);
    }

    [Fact]
    public async Task Bulk_clear_then_re_add_guarantee_and_second_hand_succeeds_on_sqlite()
    {
        TestDataHelpers.SeedShopSentinels(Context);

        var supplierPerson = new Person { FirstName = "Ali", LastName = "Supplier", PhoneNumber = "09120001001" };
        Context.People.Add(supplierPerson);
        await Context.SaveChangesAsync();

        var supplier = new Seller { PersonId = supplierPerson.Id, EntityType = SellerEntityType.Real };
        var phoneCategory = new Category { Name = "Phone" };
        var samsung = new Manufacturer { Name = "Samsung" };
        Context.Sellers.Add(supplier);
        Context.Categories.Add(phoneCategory);
        Context.Manufacturers.Add(samsung);
        await Context.SaveChangesAsync();

        var phoneModel = new Model { ManufacturerId = samsung.Id, CategoryId = phoneCategory.Id, Name = "Galaxy A55" };
        Context.Models.Add(phoneModel);
        await Context.SaveChangesAsync();

        var service = CreateService();
        var createA = await service.CreatePhoneAsync(new CreatePhoneInputModel
        {
            SellerId = supplier.Id,
            ManufacturerId = samsung.Id,
            ModelId = phoneModel.Id,
            IMEI1 = "356938035643809",
        });
        Assert.True(createA.Succeeded, createA.Message);

        var createB = await service.CreatePhoneAsync(new CreatePhoneInputModel
        {
            SellerId = supplier.Id,
            ManufacturerId = samsung.Id,
            ModelId = phoneModel.Id,
            IMEI1 = "490154203237518",
        });
        Assert.True(createB.Succeeded, createB.Message);

        Context.ChangeTracker.Clear();
        var productIds = await Context.Phones.AsNoTracking()
            .Where(p => p.Id == createA.EntityId || p.Id == createB.EntityId)
            .Select(p => p.ProductId)
            .ToListAsync();
        Assert.Equal(2, productIds.Count);

        // Guarantee: set -> clear -> set again. Counts ignore the soft-delete filter so a soft-deleted row would be seen.
        var guaranteeOn = await service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = productIds,
            Type = "Phone",
            UpdateGuarantee = true,
            GuaranteeCorporation = "Shop Warranty",
            GuaranteeExpiry = DateTime.Today.AddYears(1),
        });
        Assert.True(guaranteeOn.Succeeded, guaranteeOn.Message);
        Assert.Equal(2, await CountGuaranteesAsync(productIds));

        var guaranteeOff = await service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = productIds,
            Type = "Phone",
            ClearGuarantee = true,
        });
        Assert.True(guaranteeOff.Succeeded, guaranteeOff.Message);
        Assert.Equal(0, await CountGuaranteesAsync(productIds));

        var guaranteeAgain = await service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = productIds,
            Type = "Phone",
            UpdateGuarantee = true,
            GuaranteeCorporation = "Shop Warranty",
            GuaranteeExpiry = DateTime.Today.AddYears(1),
        });
        Assert.True(guaranteeAgain.Succeeded, guaranteeAgain.Message);
        Assert.Equal(2, await CountGuaranteesAsync(productIds));

        // Second-hand: set -> clear -> set again, same counting rules.
        var secondHandOn = await service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = productIds,
            Type = "Phone",
            UpdateIsSecondHand = true,
            IsSecondHand = true,
        });
        Assert.True(secondHandOn.Succeeded, secondHandOn.Message);
        Assert.Equal(2, await CountSecondHandsAsync(productIds));

        var secondHandOff = await service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = productIds,
            Type = "Phone",
            UpdateIsSecondHand = true,
            IsSecondHand = false,
        });
        Assert.True(secondHandOff.Succeeded, secondHandOff.Message);
        Assert.Equal(0, await CountSecondHandsAsync(productIds));

        var secondHandAgain = await service.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = productIds,
            Type = "Phone",
            UpdateIsSecondHand = true,
            IsSecondHand = true,
        });
        Assert.True(secondHandAgain.Succeeded, secondHandAgain.Message);
        Assert.Equal(2, await CountSecondHandsAsync(productIds));
    }

    private async Task<int> CountGuaranteesAsync(List<int> productIds)
    {
        Context.ChangeTracker.Clear();
        return await Context.Guarantees.IgnoreQueryFilters().CountAsync(g => productIds.Contains(g.ProductId));
    }

    private async Task<int> CountSecondHandsAsync(List<int> productIds)
    {
        Context.ChangeTracker.Clear();
        return await Context.SecondHands.IgnoreQueryFilters().CountAsync(s => productIds.Contains(s.ProductId));
    }

    [Fact]
    public async Task Unpriced_to_sold_lifecycle_succeeds_on_sqlite_with_separate_paid_and_finished_prices_and_bulk_edit()
    {
        TestDataHelpers.SeedShopSentinels(Context);

        var supplierPerson = new Person { FirstName = "Ali", LastName = "Supplier", PhoneNumber = "09120001001" };
        var buyerPerson = new Person { FirstName = "Sara", LastName = "Buyer", PhoneNumber = "09120001002" };
        Context.People.AddRange(supplierPerson, buyerPerson);
        await Context.SaveChangesAsync();

        var supplier = new Seller { PersonId = supplierPerson.Id, EntityType = SellerEntityType.Real };
        var buyer = new Customer { PersonId = buyerPerson.Id, NationalId = "1234567890" };
        Context.Sellers.Add(supplier);
        Context.Customers.Add(buyer);

        var phoneCategory = new Category { Name = "Phone" };
        var chargerCategory = new Category { Name = "Charger" };
        var samsung = new Manufacturer { Name = "Samsung" };
        Context.Categories.AddRange(phoneCategory, chargerCategory);
        Context.Manufacturers.Add(samsung);
        await Context.SaveChangesAsync();

        var phoneModel = new Model { ManufacturerId = samsung.Id, CategoryId = phoneCategory.Id, Name = "Galaxy A55" };
        var chargerModel = new Model { ManufacturerId = samsung.Id, CategoryId = chargerCategory.Id, Name = "25W Adapter" };
        Context.Models.AddRange(phoneModel, chargerModel);
        await Context.SaveChangesAsync();

        var productsService = CreateService();
        var transactionsService = new TransactionsDataService(
            new BaseRepo<Transaction>(Context),
            new BaseRepo<Seller>(Context),
            new BaseRepo<Customer>(Context),
            new BaseRepo<Person>(Context),
            new BaseRepo<Phone>(Context),
            new BaseRepo<AppleId>(Context),
            new BaseRepo<Product>(Context),
            Context,
            Mock.Of<IPdfGenerator>(),
            NullLogger<TransactionsDataService>.Instance);
        var reportsService = new ReportsDataService(
            new BaseRepo<Transaction>(Context),
            new BaseRepo<Employee>(Context),
            NullLogger<ReportsDataService>.Instance);

        var createPhone = await productsService.CreatePhoneAsync(new CreatePhoneInputModel
        {
            SellerId = supplier.Id,
            ManufacturerId = samsung.Id,
            ModelId = phoneModel.Id,
            IMEI1 = "356938035643809",
            Price = null,
        });
        Assert.True(createPhone.Succeeded, createPhone.Message);

        var createChargers = await productsService.CreateChargersAsync(new CreateChargerInputModel
        {
            SellerId = supplier.Id,
            ManufacturerId = samsung.Id,
            ModelId = chargerModel.Id,
            Count = 2,
            Wattage = 25,
            Pd = true,
            PortCount = 1,
            Price = null,
        });
        Assert.True(createChargers.Succeeded, createChargers.Message);

        Context.ChangeTracker.Clear();

        var phoneProduct = await Context.Products
            .AsNoTracking()
            .Include(p => p.PhoneProfile)
            .Include(p => p.Transactions)
            .SingleAsync(p => p.PhoneProfile != null);
        Assert.Null(phoneProduct.Price);
        Assert.Null(phoneProduct.Transactions.Single(t => t.Direction == TransactionDirection.Buy).FinishedPrice);

        var chargerProducts = await Context.Products
            .AsNoTracking()
            .Include(p => p.ChargerProfile)
            .Include(p => p.Transactions)
            .Where(p => p.ChargerProfile != null)
            .OrderBy(p => p.Id)
            .ToListAsync();
        Assert.Equal(2, chargerProducts.Count);
        Assert.All(chargerProducts, charger =>
        {
            Assert.Null(charger.Price);
            Assert.Null(charger.Transactions.Single(t => t.Direction == TransactionDirection.Buy).FinishedPrice);
        });

        var sellCandidatesWhileUnpriced = await transactionsService.GetSelectableProductsAsync(TransactionDirection.Sell);
        Assert.DoesNotContain(sellCandidatesWhileUnpriced, item => item.ProductId == phoneProduct.Id);
        Assert.DoesNotContain(sellCandidatesWhileUnpriced, item => chargerProducts.Select(c => c.Id).Contains(item.ProductId));

        var rejectedSell = await transactionsService.RecordSellAsync(new SellInputModel
        {
            ProductId = phoneProduct.Id,
            CustomerId = buyer.Id,
            Price = 21_500_000,
        });
        Assert.False(rejectedSell.Succeeded);

        var nullReportRows = await reportsService.GetProfitLossRowsAsync(null, null);
        var nullTrend = await reportsService.GetProfitLossTrendAsync(null, null, ProfitLossInterval.Month);
        var nullTotal = await reportsService.GetProfitLossTotalAsync(null, null);
        Assert.Equal(3, nullReportRows.Count);
        Assert.All(nullReportRows, row =>
        {
            Assert.Equal(0, row.Bought);
            Assert.Equal(0, row.Sold);
            Assert.Equal(0, row.Profit);
        });
        Assert.NotEmpty(nullTrend);
        Assert.Equal(0, nullTotal);

        Context.ChangeTracker.Clear();

        var paidOnlyUpdate = await productsService.UpdateProductAsync(new EditProductInputModel
        {
            ProductId = phoneProduct.Id,
            Type = "Phone",
            Identifier = phoneProduct.Barcode,
            IMEI1 = phoneProduct.PhoneProfile!.IMEI1,
            PaidPrice = 18_000_000,
            FinishedPrice = null,
            HasBuyTransaction = true,
        });
        Assert.True(paidOnlyUpdate.Succeeded, paidOnlyUpdate.Message);

        Context.ChangeTracker.Clear();
        var afterPaidOnly = await Context.Products.AsNoTracking().Include(p => p.Transactions).SingleAsync(p => p.Id == phoneProduct.Id);
        Assert.Equal(18_000_000, afterPaidOnly.Transactions.Single(t => t.Direction == TransactionDirection.Buy).FinishedPrice);
        Assert.Null(afterPaidOnly.Price);

        var finishedPriceUpdate = await productsService.UpdateProductAsync(new EditProductInputModel
        {
            ProductId = phoneProduct.Id,
            Type = "Phone",
            Identifier = phoneProduct.Barcode,
            IMEI1 = phoneProduct.PhoneProfile.IMEI1,
            PaidPrice = 18_000_000,
            FinishedPrice = 21_500_000,
            HasBuyTransaction = true,
        });
        Assert.True(finishedPriceUpdate.Succeeded, finishedPriceUpdate.Message);

        Context.ChangeTracker.Clear();
        var chargerIds = chargerProducts.Select(c => c.Id).ToList();
        var bulkEditChargers = await productsService.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = chargerIds,
            Type = "Charger",
            UpdatePaidPrice = true,
            PaidPrice = 700_000,
            UpdateFinishedPrice = true,
            FinishedPrice = 950_000,
            UpdateWattage = true,
            Wattage = 45,
            UpdateNotes = true,
            Notes = "Bulk SQLite",
        });
        Assert.True(bulkEditChargers.Succeeded, bulkEditChargers.Message);

        Context.ChangeTracker.Clear();
        var bulkPaidOnly = await productsService.BulkUpdateProductsAsync(new BulkEditProductsInputModel
        {
            ProductIds = chargerIds,
            Type = "Charger",
            UpdatePaidPrice = true,
            PaidPrice = 720_000,
            UpdateFinishedPrice = false,
            FinishedPrice = 1_500_000,
        });
        Assert.True(bulkPaidOnly.Succeeded, bulkPaidOnly.Message);

        Context.ChangeTracker.Clear();
        var updatedChargers = await Context.Products
            .AsNoTracking()
            .Include(p => p.ChargerProfile)
            .Include(p => p.Transactions)
            .Where(p => chargerIds.Contains(p.Id))
            .OrderBy(p => p.Id)
            .ToListAsync();
        for (var i = 0; i < updatedChargers.Count; i++)
        {
            Assert.Equal(chargerProducts[i].Barcode, updatedChargers[i].Barcode);
            Assert.Equal(720_000, updatedChargers[i].Transactions.Single(t => t.Direction == TransactionDirection.Buy).FinishedPrice);
            Assert.Equal(950_000, updatedChargers[i].Price);
            Assert.Equal(45, updatedChargers[i].ChargerProfile!.Wattage);
            Assert.Equal("Bulk SQLite", updatedChargers[i].ChargerProfile?.Notes);
        }

        var sellCandidatesWhenPriced = await transactionsService.GetSelectableProductsAsync(TransactionDirection.Sell);
        var selectablePhone = Assert.Single(sellCandidatesWhenPriced, item => item.ProductId == phoneProduct.Id);
        Assert.Equal(21_500_000, selectablePhone.SuggestedPrice);
        Assert.Equal(2, sellCandidatesWhenPriced.Count(item => chargerIds.Contains(item.ProductId)));

        var completedSell = await transactionsService.RecordSellAsync(new SellInputModel
        {
            ProductId = phoneProduct.Id,
            CustomerId = buyer.Id,
            Price = 21_500_000,
        });
        Assert.True(completedSell.Succeeded, completedSell.Message);

        var finalRows = await reportsService.GetProfitLossRowsAsync(null, null);
        var phoneRow = Assert.Single(finalRows, row => row.ProductId == phoneProduct.Id);
        Assert.Equal(18_000_000, phoneRow.Bought);
        Assert.Equal(21_500_000, phoneRow.Sold);
        Assert.Equal(3_500_000, phoneRow.Profit);
    }
}
