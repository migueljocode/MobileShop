namespace MobileShop.Web.Pages.Products;

/// <summary>Shared confirmation and warning copy for removing products.</summary>
public static class ProductRemovalMessages
{
    /// <summary>Warns the user about the transaction and report effects of soft-deleting a sold product.</summary>
    public const string SoldWarning =
        "Removing a sold product also hides its transactions: they disappear from the Transactions list (so its factor can no longer be opened), from the home page's recent transactions and from the Profit/Loss report, which changes the totals and the profit shares, and the product vanishes from its customer's and seller's product lists. Nothing is erased from the database, but the app has no way to bring the product back. Make sure before you continue.";
}
