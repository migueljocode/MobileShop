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
}
