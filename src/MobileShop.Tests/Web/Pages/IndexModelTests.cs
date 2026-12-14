namespace MobileShop.Tests.Web.Pages;

public class IndexModelTests
{
    private static MobileShop.Web.Pages.IndexModel CreateModel(
        Mock<IHomeDataService> homeMock,
        Mock<IProductsDataService> productsMock)
    {
        homeMock.Setup(s => s.GetStockAsync())
            .ReturnsAsync(new DashboardStockSummary(10, 3, 2, 5));
        homeMock.Setup(s => s.GetRecentTransactionsAsync())
            .ReturnsAsync([]);

        return new MobileShop.Web.Pages.IndexModel(homeMock.Object, productsMock.Object);
    }

    [Fact]
    public async Task OnGetAsync_skips_inventory_search_when_query_and_filters_are_empty()
    {
        var homeMock = new Mock<IHomeDataService>();
        var productsMock = new Mock<IProductsDataService>();
        var model = CreateModel(homeMock, productsMock);
        model.Q = "   ";
        model.Type = "unknown";
        model.Availability = "invalid";

        await model.OnGetAsync();

        Assert.False(model.HasSearched);
        Assert.Equal("all", model.Type);
        Assert.Equal("all", model.Availability);
        Assert.Empty(model.SearchResults);
        Assert.Equal(0, model.TotalSearchMatches);
        Assert.Equal(10, model.Stock.PhonesInStock);
        productsMock.Verify(
            s => s.SearchInventoryAsync(
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<int>()),
            Times.Never);
    }

    [Fact]
    public async Task OnGetAsync_runs_inventory_search_when_query_or_filter_is_present()
    {
        var homeMock = new Mock<IHomeDataService>();
        var productsMock = new Mock<IProductsDataService>();
        var expectedItem = new ProductListItemViewModel(
            EntityId: 12,
            ProductId: 55,
            Type: "Phone",
            Name: "Apple iPhone 15",
            Identifier: "IMEI1: 111222333444555",
            Color: "Blue",
            IsSold: false,
            IsSecondHand: false)
        {
            PartNumberLabel = "CH/A",
            SuggestedPrice = 62_000_000L,
        };

        productsMock.Setup(s => s.SearchInventoryAsync("15", "phone", "available", 20))
            .ReturnsAsync(new InventorySearchResult([expectedItem], TotalCount: 3));

        var model = CreateModel(homeMock, productsMock);
        model.Q = "15";
        model.Type = "Phone";
        model.Availability = "AVAILABLE";

        await model.OnGetAsync();

        Assert.True(model.HasSearched);
        Assert.Equal("phone", model.Type);
        Assert.Equal("available", model.Availability);
        Assert.Equal(3, model.TotalSearchMatches);
        var item = Assert.Single(model.SearchResults);
        Assert.Equal(55, item.ProductId);
        Assert.Equal("Apple iPhone 15", item.Name);
        productsMock.Verify(
            s => s.SearchInventoryAsync("15", "phone", "available", 20),
            Times.Once);
    }

    [Fact]
    public async Task OnGetSearchInventoryAsync_returns_formatted_json_items_and_total_count()
    {
        var homeMock = new Mock<IHomeDataService>();
        var productsMock = new Mock<IProductsDataService>();
        var item = new ProductListItemViewModel(
            EntityId: 8,
            ProductId: 42,
            Type: "Power Bank",
            Name: "Anker 20K",
            Identifier: "PB-042",
            Color: null,
            IsSold: false,
            IsSecondHand: true)
        {
            PartNumberLabel = "N/A",
            SuggestedPrice = 3_500_000L,
        };

        productsMock.Setup(s => s.SearchInventoryAsync("anker", "powerbank", "available", 20))
            .ReturnsAsync(new InventorySearchResult([item], TotalCount: 9));

        var model = CreateModel(homeMock, productsMock);

        var result = Assert.IsType<JsonResult>(
            await model.OnGetSearchInventoryAsync("anker", "powerbank", "available"));

        var json = System.Text.Json.JsonSerializer.SerializeToElement(result.Value);
        Assert.Equal(9, json.GetProperty("totalCount").GetInt32());

        var items = json.GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());

        var first = items[0];
        Assert.Equal(42, first.GetProperty("productId").GetInt32());
        Assert.Equal("Power Bank", first.GetProperty("type").GetString());
        Assert.Equal("powerbank", first.GetProperty("typeKey").GetString());
        Assert.Equal("Anker 20K", first.GetProperty("name").GetString());
        Assert.Equal("PB-042", first.GetProperty("identifier").GetString());
        Assert.Equal("N/A", first.GetProperty("partNumberLabel").GetString());
        Assert.Equal("N/A", first.GetProperty("color").GetString());
        Assert.Equal("3 500 000 Toman", first.GetProperty("priceLabel").GetString());
        Assert.False(first.GetProperty("isSold").GetBoolean());
        Assert.True(first.GetProperty("isSecondHand").GetBoolean());
    }

    [Fact]
    public async Task OnGetProductDetailsAsync_returns_not_found_when_product_missing()
    {
        var homeMock = new Mock<IHomeDataService>();
        var productsMock = new Mock<IProductsDataService>();
        productsMock.Setup(s => s.GetDetailsAsync(999, "phone"))
            .ReturnsAsync((ProductDetailsViewModel?)null);

        var model = CreateModel(homeMock, productsMock);

        var result = await model.OnGetProductDetailsAsync(999, "phone");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task OnGetProductDetailsAsync_returns_formatted_specs_jalali_dates_and_toman_prices()
    {
        var homeMock = new Mock<IHomeDataService>();
        var productsMock = new Mock<IProductsDataService>();
        var txDate = new DateTime(2025, 3, 21, 10, 0, 0, DateTimeKind.Utc);

        var details = new ProductDetailsViewModel(
            Type: "Phone",
            ProductId: 7,
            Manufacturer: "Apple",
            Model: "iPhone 15 Pro",
            Identifier: "IMEI1: 111111111111111 / IMEI2: 222222222222222",
            Color: "Natural Titanium",
            OwnerLabel: "Not sold",
            GuaranteeLabel: "AppleCare until 2026-12-01",
            IsSecondHand: false)
        {
            Price = 75_000_000L,
            PartNumberLabel = "ZA/A",
            DualSimLabel = "Yes",
            EsimLabel = "No",
            Transactions =
            [
                new ProductTransactionViewModel(
                    Date: txDate,
                    Direction: TransactionDirection.Buy,
                    FinishedPrice: 70_000_000L,
                    SellerLabel: "Ali Supplier",
                    CustomerLabel: "Zone Mobile")
            ],
        };

        productsMock.Setup(s => s.GetDetailsAsync(7, "phone"))
            .ReturnsAsync(details);

        var model = CreateModel(homeMock, productsMock);

        var result = Assert.IsType<JsonResult>(await model.OnGetProductDetailsAsync(7, "phone"));
        var dto = Assert.IsType<DashboardProductDetailsViewModel>(result.Value);

        Assert.Equal(7, dto.ProductId);
        Assert.Equal("Phone", dto.Type);
        Assert.Equal("phone", dto.TypeKey);
        Assert.Equal("Apple iPhone 15 Pro", dto.Title);
        Assert.Equal("75 000 000 Toman", dto.PriceLabel);
        Assert.Equal("Natural Titanium", dto.Color);
        Assert.Equal("Not sold", dto.OwnerLabel);
        Assert.False(dto.IsSold);
        Assert.False(dto.IsSecondHand);
        Assert.Contains(dto.Specs, s => s.Label == "Part number" && s.Value == "ZA/A");
        Assert.Contains(dto.Specs, s => s.Label == "Dual SIM" && s.Value == "Yes");
        Assert.Contains(dto.Specs, s => s.Label == "eSIM" && s.Value == "No");

        var tx = Assert.Single(dto.Transactions);
        Assert.Equal(txDate.ToJalaliDateString(), tx.DateJalali);
        Assert.Equal("Buy", tx.DirectionLabel);
        Assert.Equal("70 000 000 Toman", tx.FinishedPriceLabel);
        Assert.Equal("Ali Supplier", tx.SellerLabel);
        Assert.Equal("Zone Mobile", tx.CustomerLabel);
    }
}
