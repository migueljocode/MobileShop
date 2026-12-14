namespace MobileShop.Models.ViewModels.Web;

/// <summary>Represents a capped inventory search result along with the total number of matching items.</summary>
public sealed record InventorySearchResult(
    IReadOnlyList<ProductListItemViewModel> Items,
    int TotalCount);
