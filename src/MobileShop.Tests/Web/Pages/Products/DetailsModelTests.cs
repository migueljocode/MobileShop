namespace MobileShop.Tests.Web.Pages.Products;

public class DetailsModelTests
{
    [Fact]
    public async Task OnPostDeleteAsync_maps_camera_lens_protector_to_cameralensprotector_index_type()
    {
        var service = new Mock<IProductsDataService>();
        service.Setup(s => s.SoftDeleteProductAsync(42))
            .ReturnsAsync(new ServiceResult(true, null, null, 42));

        var page = new MobileShop.Web.Pages.Products.DetailsModel(service.Object)
        {
            TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>())
        };

        var result = Assert.IsType<RedirectToPageResult>(await page.OnPostDeleteAsync(42, "Camera Lens Protector"));

        Assert.Equal("/Products/Index", result.PageName);
        Assert.Equal("cameralensprotector", result.RouteValues?["type"]);
        Assert.Equal("Product removed.", page.SuccessMessage);
        service.Verify(s => s.SoftDeleteProductAsync(42), Times.Once);
    }
}
