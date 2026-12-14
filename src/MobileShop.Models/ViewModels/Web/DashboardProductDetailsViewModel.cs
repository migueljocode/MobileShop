namespace MobileShop.Models.ViewModels.Web;

public sealed record ProductDetailSpecItem(string Label, string Value);

public sealed record DashboardProductTransactionItem(
    string DateJalali,
    string DirectionLabel,
    string FinishedPriceLabel,
    string SellerLabel,
    string CustomerLabel);

public sealed record DashboardProductDetailsViewModel(
    int ProductId,
    string Type,
    string TypeKey,
    string Title,
    string Identifier,
    string PriceLabel,
    string? Color,
    string OwnerLabel,
    bool IsSold,
    bool IsSecondHand,
    string GuaranteeLabel,
    IReadOnlyList<ProductDetailSpecItem> Specs,
    IReadOnlyList<string> CompatibleModels,
    IReadOnlyList<DashboardProductTransactionItem> Transactions);
