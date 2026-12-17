namespace MobileShop.Tests.Web.Pages.Products;

public class IndexModelTests
{
    private static (Mock<IProductsDataService> service, MobileShop.Web.Pages.Products.IndexModel model) CreateModel()
    {
        var service = new Mock<IProductsDataService>();
        service.Setup(s => s.GetInventoryRowsAsync(
                It.IsAny<string?>(),
                It.IsAny<int?>(),
                It.IsAny<string?>()))
            .ReturnsAsync(Array.Empty<ProductListItemViewModel>());
        service.Setup(s => s.GetManufacturersAsync())
            .ReturnsAsync(Array.Empty<DropdownOptionViewModel>());
        service.Setup(s => s.GetModelsAsync(It.IsAny<int>(), It.IsAny<string>()))
            .ReturnsAsync(Array.Empty<DropdownOptionViewModel>());

        var model = new MobileShop.Web.Pages.Products.IndexModel(service.Object)
        {
            TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>())
        };
        return (service, model);
    }

    [Fact]
    public async Task OnGetAsync_DefaultsAvailabilityToAllAndPassesNull()
    {
        var (service, model) = CreateModel();

        await model.OnGetAsync();

        Assert.Equal("all", model.Availability);
        service.Verify(s => s.GetInventoryRowsAsync("all", null, null), Times.Once);
    }

    [Theory]
    [InlineData("Sold")]
    [InlineData(" sold ")]
    public async Task OnGetAsync_NormalizesSoldAvailability(string availability)
    {
        var (service, model) = CreateModel();

        await model.OnGetAsync(availability: availability);

        Assert.Equal("sold", model.Availability);
        service.Verify(s => s.GetInventoryRowsAsync("all", null, "sold"), Times.Once);
    }

    [Fact]
    public async Task OnGetAsync_NormalizesAvailableAvailability()
    {
        var (service, model) = CreateModel();

        await model.OnGetAsync(availability: "available");

        Assert.Equal("available", model.Availability);
        service.Verify(s => s.GetInventoryRowsAsync("all", null, "available"), Times.Once);
    }

    [Fact]
    public async Task OnGetAsync_UnknownAvailabilityDefaultsToAllAndPassesNull()
    {
        var (service, model) = CreateModel();

        await model.OnGetAsync(availability: "bogus");

        Assert.Equal("all", model.Availability);
        service.Verify(s => s.GetInventoryRowsAsync("all", null, null), Times.Once);
    }

    [Fact]
    public async Task OnGetAsync_PhonePartNumberAndAvailabilityArePassedTogether()
    {
        var (service, model) = CreateModel();
        service.Setup(s => s.GetInventoryPartNumbersAsync())
            .ReturnsAsync(new[] { new DropdownOptionViewModel(42, "A-42") });

        await model.OnGetAsync(type: "phone", partNumberId: 42, availability: " sold ");

        Assert.Equal("phone", model.Type);
        Assert.Equal(42, model.PartNumberId);
        Assert.Equal("sold", model.Availability);
        service.Verify(s => s.GetInventoryRowsAsync("phone", 42, "sold"), Times.Once);
    }

    [Fact]
    public async Task AppleIdNameColumnIsCustomerAndCanBeSortedInEitherDirection()
    {
        var (service, model) = CreateModel();
        service.Setup(s => s.GetInventoryRowsAsync("appleid", null, null))
            .ReturnsAsync(new[]
            {
                new ProductListItemViewModel(1, 1, "Apple ID", "Zoe Customer", "z@example.com", null, true, false),
                new ProductListItemViewModel(2, 2, "Apple ID", "Amy Customer", "a@example.com", null, true, false),
            });

        await model.OnGetAsync(type: "appleid", sortBy: "name");

        Assert.Equal("Customer", model.NameColumnLabel);
        Assert.Equal(["Amy Customer", "Zoe Customer"], model.Products.Select(product => product.Name));

        await model.OnGetAsync(type: "appleid", sortBy: "name", sortDirection: "desc");

        Assert.Equal(["Zoe Customer", "Amy Customer"], model.Products.Select(product => product.Name));
    }

    [Fact]
    public async Task OnPostDeleteSelectedAsync_CallsServiceSetsSuccessMessageAndPreservesFilters()
    {
        var (service, model) = CreateModel();
        model.SelectedProductIds = [10, 20];
        service.Setup(s => s.SoftDeleteProductsAsync(It.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { 10, 20 }))))
            .ReturnsAsync(new ServiceResult(true, null));

        var result = Assert.IsType<RedirectToPageResult>(await model.OnPostDeleteSelectedAsync(
            type: "Phone",
            partNumberId: 42,
            availability: " Sold ",
            manufacturerId: 5,
            modelId: 12,
            sortBy: "Identifier",
            sortDirection: "desc"));

        Assert.Null(result.PageName);
        Assert.Equal("phone", result.RouteValues?["type"]);
        Assert.Equal(42, result.RouteValues?["partNumberId"]);
        Assert.Equal("sold", result.RouteValues?["availability"]);
        Assert.Equal(5, result.RouteValues?["manufacturerId"]);
        Assert.Equal(12, result.RouteValues?["modelId"]);
        Assert.Equal("identifier", result.RouteValues?["sortBy"]);
        Assert.Equal("desc", result.RouteValues?["sortDirection"]);
        Assert.Equal("2 products removed.", model.SuccessMessage);
        Assert.Null(model.ErrorMessage);
        service.Verify(s => s.SoftDeleteProductsAsync(It.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { 10, 20 }))), Times.Once);
    }

    [Fact]
    public async Task OnPostDeleteSelectedAsync_SingleProductUsesSingularMessage()
    {
        var (service, model) = CreateModel();
        model.SelectedProductIds = [10];
        service.Setup(s => s.SoftDeleteProductsAsync(It.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { 10 }))))
            .ReturnsAsync(new ServiceResult(true, null));

        var result = Assert.IsType<RedirectToPageResult>(await model.OnPostDeleteSelectedAsync(type: "cameralensprotector"));

        Assert.Equal("cameralensprotector", result.RouteValues?["type"]);
        Assert.Equal("1 product removed.", model.SuccessMessage);
        Assert.Null(model.ErrorMessage);
    }

    [Fact]
    public async Task OnPostDeleteSelectedAsync_FailureSetsErrorMessageAndPreservesFilters()
    {
        var (service, model) = CreateModel();
        model.SelectedProductIds = [10, 99];
        service.Setup(s => s.SoftDeleteProductsAsync(It.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { 10, 99 }))))
            .ReturnsAsync(new ServiceResult(false, "One or more selected products could not be found."));

        var result = Assert.IsType<RedirectToPageResult>(await model.OnPostDeleteSelectedAsync(
            type: "glass",
            availability: "available",
            manufacturerId: 3,
            modelId: 7,
            sortBy: "color",
            sortDirection: "asc"));

        Assert.Equal("glass", result.RouteValues?["type"]);
        Assert.Equal("available", result.RouteValues?["availability"]);
        Assert.Equal(3, result.RouteValues?["manufacturerId"]);
        Assert.Equal(7, result.RouteValues?["modelId"]);
        Assert.Equal("color", result.RouteValues?["sortBy"]);
        Assert.Equal("asc", result.RouteValues?["sortDirection"]);
        Assert.Equal("One or more selected products could not be found.", model.ErrorMessage);
        Assert.Null(model.SuccessMessage);
    }

    [Fact]
    public async Task OnPostDeleteSelectedAsync_EmptySelectionReturnsFailureWithoutSuccessMessage()
    {
        var (service, model) = CreateModel();
        model.SelectedProductIds = [];
        service.Setup(s => s.SoftDeleteProductsAsync(It.Is<IReadOnlyCollection<int>>(ids => ids.Count == 0)))
            .ReturnsAsync(new ServiceResult(false, "Select at least one product to remove."));

        var result = Assert.IsType<RedirectToPageResult>(await model.OnPostDeleteSelectedAsync(type: "all"));

        Assert.Equal("all", result.RouteValues?["type"]);
        Assert.Equal("Select at least one product to remove.", model.ErrorMessage);
        Assert.Null(model.SuccessMessage);
        service.Verify(s => s.SoftDeleteProductsAsync(It.Is<IReadOnlyCollection<int>>(ids => ids.Count == 0)), Times.Once);
    }

    [Fact]
    public async Task OnPostEditSelectedAsync_SameTypeRedirectsToBulkEditPreservingFilters()
    {
        var (service, model) = CreateModel();
        model.SelectedProductIds = [10, 20, 10];
        service.Setup(s => s.GetProductsForBulkEditAsync(It.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { 10, 20 }))))
            .ReturnsAsync(new BulkEditProductContextViewModel
            {
                Succeeded = true,
                Type = "Phone",
                ProductIds = [10, 20],
            });

        var result = Assert.IsType<RedirectToPageResult>(await model.OnPostEditSelectedAsync(
            type: "Phone",
            partNumberId: 7,
            availability: "Available",
            manufacturerId: 3,
            modelId: 9,
            sortBy: "Identifier",
            sortDirection: "desc"));

        Assert.Equal("/Products/BulkEdit", result.PageName);
        Assert.Equal(new[] { 10, 20 }, Assert.IsType<int[]>(result.RouteValues?["ids"]));
        Assert.Equal("phone", result.RouteValues?["type"]);
        Assert.Equal(7, result.RouteValues?["partNumberId"]);
        Assert.Equal("available", result.RouteValues?["availability"]);
        Assert.Equal(3, result.RouteValues?["manufacturerId"]);
        Assert.Equal(9, result.RouteValues?["modelId"]);
        Assert.Equal("identifier", result.RouteValues?["sortBy"]);
        Assert.Equal("desc", result.RouteValues?["sortDirection"]);
        Assert.Null(model.ErrorMessage);
    }

    [Fact]
    public async Task OnPostEditSelectedAsync_MixedTypesSetsErrorMessageAndRedirectsToIndex()
    {
        var (service, model) = CreateModel();
        model.SelectedProductIds = [10, 20];
        service.Setup(s => s.GetProductsForBulkEditAsync(It.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { 10, 20 }))))
            .ReturnsAsync(BulkEditProductContextViewModel.Failure("Select products of the same type to edit them in bulk."));

        var result = Assert.IsType<RedirectToPageResult>(await model.OnPostEditSelectedAsync(
            type: "all",
            availability: "sold",
            sortBy: "status",
            sortDirection: "asc"));

        Assert.Null(result.PageName);
        Assert.Equal("all", result.RouteValues?["type"]);
        Assert.Equal("sold", result.RouteValues?["availability"]);
        Assert.Equal("status", result.RouteValues?["sortBy"]);
        Assert.Equal("asc", result.RouteValues?["sortDirection"]);
        Assert.Equal("Select products of the same type to edit them in bulk.", model.ErrorMessage);
    }

    [Fact]
    public async Task OnPostEditSelectedAsync_EmptySelectionSetsErrorMessageWithoutCallingService()
    {
        var (service, model) = CreateModel();
        model.SelectedProductIds = [];

        var result = Assert.IsType<RedirectToPageResult>(await model.OnPostEditSelectedAsync(type: "cable"));

        Assert.Null(result.PageName);
        Assert.Equal("cable", result.RouteValues?["type"]);
        Assert.Equal("Select at least one product to edit in bulk.", model.ErrorMessage);
        service.Verify(s => s.GetProductsForBulkEditAsync(It.IsAny<IReadOnlyCollection<int>>()), Times.Never);
    }
}
