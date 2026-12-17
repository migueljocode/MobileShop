# Plan — Editable Paid & Finished Prices, Same-Type Bulk Edit, and Optional Buy Pricing

## Requirements, Constraints & Assumptions
- **Requirements**:
  1. Paid price (`Transaction.FinishedPrice` on `Buy` rows) and finished price (`Product.Price`) must both be editable **separately** without editing one overwriting the other on save or in client JS.
  2. Users must be able to **bulk edit** multiple selected products of the **same type**, editing their **similar/shared properties** plus separate paid price and finished price atomically.
  3. On the **record buy** flow (`Products/Create*` pages — there is no `Transactions/Buy` page in this codebase), the pricing box is **optional** and may be left empty.
  4. On the **record sell** page (`Transactions/Sell`), the pricing box is **mandatory**.
  5. If a product's price was left empty when recorded/bought, it **must be edited first** before becoming available to sell on the record sell page (excluded from Sell picker options and rejected server-side if submitted).
- **Constraints (`.agents/project.md`)**:
  - Apple ID inventory passwords stay plaintext.
  - Do not touch `src/MobileShop.Api` except required `ApiProductsDataService` `NotImplementedException` stubs when adding methods to `IProductsDataService`.
  - Follow `GlobalUsings.cs` discipline (keep new/edited production `.cs` files free of redundant `using` statements).
  - Keep money stored as whole IRR `long`/`long?` bounded by `MoneyLimits.MaxRials` and preserve SQLite `INTEGER` types plus `CK_Products_Price_NonNegative` and `CK_Transactions_FinishedPrice_NonNegative`.
- **Assumptions & Open Decisions**:
  - **A1 — Nullable `long?` for unpriced items instead of `0`**: `Product.Price` and `Transaction.FinishedPrice` become `long?`. Using `0` as "unpriced" would conflict with an intentional `0`-Toman gift/promo item. `NULL` unambiguously represents empty/unpriced.
  - **A2 — Canonical "Record Buy" pages**: The repo has only `Transactions/Index`, `Transactions/Details`, and `Transactions/Sell`. Purchases are recorded across the 13 `Products/Create*` pages (`CreatePhone`, `CreateAppleId`, `CreateGlass`, `CreateTablet`, `CreateSmartWatch`, `CreateLaptop`, `CreateCable`, `CreateCharger`, `CreatePowerBank`, `CreatePortableStorage`, `CreateHeadphone`, `CreateCase`, `CreateCameraLensProtector`). Leaving `Input.Price` blank stores `Product.Price = null` and `Buy` `Transaction.FinishedPrice = null`.
  - **A3 — Unpriced Sell gate**: A product is sellable only when `Product.Price.HasValue` (including `0`). Setting `FinishedPrice` via `Edit` or `BulkEdit` unlocks it on `Transactions/Sell`; clearing `FinishedPrice` to `null` blocks selling it again.
  - **A4 — Explicit "Apply change" toggles in Bulk Edit**: Because an empty input in Bulk Edit could otherwise mean either "leave existing mixed values untouched" or "clear value to null", each editable field/group carries an explicit `Update<Field>` checkbox (auto-checked by JS on input/change; toggleable manually to clear nullable fields). Unchecked fields never modify selected products.
  - **A5 — Same-type & unique-field boundaries in Bulk Edit**: Only products sharing one canonical `Type` can be bulk-edited together. Unit-unique fields (`Barcode`/`Identifier`, `IMEI1`, `IMEI2`, `AppleId.Email`, `AppleId.Password`, `SecurityAnswer1..3`) are excluded. `Phone.PartNumberId` is editable in Bulk Edit only when all selected phones share the same `ModelId`.

## Reviewer Briefing
- **Step 1 (HIGH risk, MEDIUM confidence)**: Making `Product.Price` and `Transaction.FinishedPrice` nullable spans entity config, a forward-only EF Core migration, SQLite check constraints (`MigrationChainTests`, `LegacyMoneyUpgradeTests`), `ReportsDataService`, `QuestPdfGenerator`, and reporting/PDF tests.
- **Step 2 (HIGH risk, HIGH confidence)**: Replacing `EditProductInputModel.Price` with `PaidPrice`/`FinishedPrice` and unifying all 13 `Create*` purchase paths requires updating existing callers (`ProductsDataServiceTests`, `EditModelTests`), soft-delete filtering on `Buy` rows, and loading `Product` in `RecordSellAsync` before accepting a sale.
- **Step 3 (MEDIUM risk, HIGH confidence)**: `create-product-pricing.js` is shared between `Create*` (readonly computed preview) and `Edit`/`BulkEdit` (independent writable inputs), and `site.js` / `controls.css` also target `[data-finished-price]`.
- **Step 5 (HIGH risk, MEDIUM confidence)**: `BulkUpdateProductsAsync` validates all 13 product types, `ModelId`-scoped phone `PartNumberId`, `Glass`/`CameraLensProtector` model name rebuilding, guarantee updates/clearing, and mixed `Buy`-transaction presence atomically before mutating any entity.

---

## Stage 1 — Schema, Service & DAL Contracts

## ~~[x] Step 1 — Make Product.Price and Transaction.FinishedPrice nullable with migration and consumer null safety~~
- Files:
  - inspect: `src/MobileShop.Models/Entities/Product.cs`, `src/MobileShop.Models/Entities/Transaction.cs`, `src/MobileShop.Dal/Migrations/*`, `src/MobileShop.Services/DataServices/Dal/HomeDataService.cs`, `src/MobileShop.Services/DataServices/Dal/TransactionsDataService.cs`, `src/MobileShop.Services/DataServices/Dal/ReportsDataService.cs`, `src/MobileShop.Services/PDF/Configuration/QuestPdfGenerator.cs`
  - modify:
    - `src/MobileShop.Models/Entities/Product.cs`, `src/MobileShop.Models/Entities/Transaction.cs`
    - `src/MobileShop.Models/Entities/Configuration/ProductConfiguration.cs`, `src/MobileShop.Models/Entities/Configuration/TransactionConfiguration.cs`
    - `src/MobileShop.Models/Extensions/MoneyExtensions.cs`
    - `src/MobileShop.Models/ViewModels/Web/ProductDetailsViewModel.cs`, `ProductTransactionViewModel.cs`, `TransactionListItemViewModel.cs`, `TransactionDetailsViewModel.cs`, `TransactionCardViewModel.cs`, `TransactionFactorViewModel.cs`, `InvoiceViewModel.cs`
    - `src/MobileShop.Dal/Migrations/AppDbContextModelSnapshot.cs`
    - `src/MobileShop.Services/DataServices/Dal/ReportsDataService.cs`, `TransactionsDataService.cs`, `HomeDataService.cs`
    - `src/MobileShop.Services/PDF/Configuration/QuestPdfGenerator.cs`
    - `src/MobileShop.Tests/Dal/EfStructures/MigrationChainTests.cs`, `LegacyMoneyUpgradeTests.cs`, `ReportsDataServiceTests.cs`, `QuestPdfGeneratorTests.cs`, `TransactionFactorViewModelTests.cs`, `TransactionFactorExtensionsTests.cs`
  - create: `src/MobileShop.Dal/Migrations/<Timestamp>_MakeProductAndBuyPricesNullable.cs` (plus `.Designer.cs`)
  - do not touch: `src/MobileShop.Api/*`, `src/MobileShop.Dal/Initialization/sample-data.json`
- Symbols:
  - `Product.Price` (`long?`), `Transaction.FinishedPrice` (`long?`)
  - `ProductConfiguration.Configure` (`CK_Products_Price_NonNegative`), `TransactionConfiguration.Configure` (`CK_Transactions_FinishedPrice_NonNegative`)
  - `ProductDetailsViewModel.Price` (`long?`), `ProductDetailsViewModel.PaidPrice` (`long?`)
  - `MoneyExtensions.ToIrrOrPlaceholder`, `MoneyExtensions.ToTomanOrPlaceholder`, `MoneyExtensions.ToGroupedDigitsOrPlaceholder`
  - `ReportsDataService.GetProfitLossRowsAsync`, `GetProfitLossTrendAsync`, `GetProfitLossTotalAsync`
  - `TransactionFactorViewModel.TotalPrice`, `QuestPdfGenerator.RenderProductInfo`, `QuestPdfGenerator.RenderProductInfoPersian`
- Current -> Desired:
  - Currently `Product.Price` and `Transaction.FinishedPrice` are non-nullable `long`, making empty/unpriced purchases impossible.
  - Desired: Both columns are nullable `long?` backed by an EF Core migration (`AlterColumn<long>(nullable: true)`), keeping SQLite `INTEGER` storage and preserving check constraint names `CK_Products_Price_NonNegative` (`"Price IS NULL OR Price >= 0"`) and `CK_Transactions_FinishedPrice_NonNegative` (`"FinishedPrice IS NULL OR FinishedPrice >= 0"`). All nullable money ViewModels propagate `long?`, reports coalesce null cost/price as `0L`, factor totals sum `FinishedPrice ?? 0L`, and PDF invoices/factors render `"Not priced"` (`"تعیین نشده"` in Persian) when `FinishedPrice` is `null`.
- Change:
  - Make `Product.Price`, `Transaction.FinishedPrice`, and matching ViewModel properties (`ProductDetailsViewModel.Price`, `ProductTransactionViewModel.FinishedPrice`, `TransactionListItemViewModel.FinishedPrice`, `TransactionDetailsViewModel.FinishedPrice`, `TransactionCardViewModel.FinishedPrice`, `TransactionFactorRowViewModel.FinishedPrice`, `InvoiceViewModel.FinishedPrice`) nullable `long?`, and add `long? PaidPrice { get; init; }` to `ProductDetailsViewModel`.
  - Generate EF migration altering `Products.Price` and `Transactions.FinishedPrice` to `nullable: true`, update `AppDbContextModelSnapshot.cs`, and register the new migration in `MigrationChainTests.Migrations_are_discovered_in_order`.
  - Add placeholder formatting helpers (`ToIrrOrPlaceholder`, `ToTomanOrPlaceholder`) on `MoneyExtensions` defaulting to `"Not priced"` when null.
  - Update `ReportsDataService` sums/projections to coalesce `?? 0L`.
  - Update `QuestPdfGenerator` invoice/factor renderers (`RenderProductInfo`, `RenderProductInfoPersian`, and factor table cells) to handle `FinishedPrice == null`.
- Depends on: none
- Edge cases / error handling:
  - Preserve `pragma_table_info` `type == "INTEGER"` and exact constraint names on empty and legacy upgraded SQLite DBs (`MigrationChainTests`, `LegacyMoneyUpgradeTests`).
  - Ensure `ReportsDataService` does not throw or subtract `null` when summing nullable `FinishedPrice` or `ProductPrice`.
- Tests:
  - Migration tests inserting `NULL` `Price` and `NULL` `FinishedPrice` in SQLite (allowed) and `-1` (rejected by check constraint).
  - `ReportsDataServiceTests` verifying unpriced Buy transaction evaluates cleanly at 0 cost.
  - `QuestPdfGeneratorTests` verifying null `FinishedPrice` Purchase invoice & factor PDF generation succeeds.
- Verify: `dotnet build src/MobileShop.slnx --nologo && dotnet test src/MobileShop.slnx --nologo --no-build` passes for Models/Dal/PDF/Report tests.
- Done when: Solution builds cleanly with nullable `Price`/`FinishedPrice`, migration applies cleanly to empty and legacy DBs, and all unit tests pass.
- Risk: HIGH
- Confidence: MEDIUM

## ~~[x] Step 2 — Allow optional Buy pricing, separate Edit Paid/Finished prices, and gate unpriced Sell in Services~~
- Files:
  - inspect: `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs`, `src/MobileShop.Services/DataServices/Dal/TransactionsDataService.cs`, `src/MobileShop.Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs`, `src/MobileShop.Tests/Services/DataServices/Dal/TransactionsDataServiceTests.cs`
  - modify:
    - All 13 `Create*InputModel.cs` files in `src/MobileShop.Models/ViewModels/Web/BindModels/` (`Price` -> `long?`)
    - `src/MobileShop.Models/ViewModels/Web/BindModels/EditProductInputModel.cs`
    - `src/MobileShop.Models/ViewModels/Web/BindModels/SellInputModel.cs`
    - `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs`
    - `src/MobileShop.Services/DataServices/Dal/TransactionsDataService.cs`
    - `src/MobileShop.Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs`, `TransactionsDataServiceTests.cs`, `src/MobileShop.Tests/Dal/EfStructures/MoneyBoundaryTests.cs`
- Symbols:
  - All 13 `Create*InputModel.Price` (`long?`)
  - `EditProductInputModel.PaidPrice` (`long?`), `EditProductInputModel.FinishedPrice` (`long?`), `EditProductInputModel.HasBuyTransaction` (`bool`)
  - `SellInputModel.Price` (`[Required]` `long?`)
  - `ProductsDataService.TryResolvePurchasePrices`, `CreatePhoneAsync`, `CreateGlassesAsync`, `CreateAppleIdAsync`, `CreateCasesAsync`, `CreateCameraLensProtectorsAsync`, `CreateDeviceAsync`, `CreateAccessoryBatchAsync`, `UpdateProductAsync`, `CaptureEditableState`, `GetInventoryRowsAsync`, `GetDetailsAsync`
  - `TransactionsDataService.GetSelectableProductsAsync`, `RecordSellAsync`
- Current -> Desired:
  - Currently each create path requires `long Price` and rejects/computes directly; `EditProductInputModel` overloads `Price` as `PaidPrice` and `UpdateProductAsync` never modifies the `Buy` transaction; `RecordSellAsync` never loads `Product` to verify it is priced.
  - Desired:
    1. Route ALL purchase creation paths (`CreatePhoneAsync`, `CreateGlassesAsync`, `CreateAppleIdAsync`, `CreateCasesAsync`, `CreateCameraLensProtectorsAsync`, `CreateDeviceAsync`, `CreateAccessoryBatchAsync`) through one private helper `TryResolvePurchasePrices(long? paidPrice, decimal? profitPercent, long? profitAmount, out long? finishedPrice, out ServiceResult? failure, string errorField)`:
       - When `paidPrice is null`: if `profitPercent.HasValue || profitAmount.HasValue`, fail on `errorField` (`"Enter a paid price when setting profit."`); otherwise succeed with `finishedPrice = null` and store `Product.Price = null` + `Buy` `Transaction.FinishedPrice = null`.
       - When `paidPrice.HasValue`: validate `0..MoneyLimits.MaxRials` and compute `finishedPrice` via `TryComputeFinishedPrice`.
    2. Replace `EditProductInputModel.Price` with nullable `PaidPrice` and `FinishedPrice` (`[Range(0, MoneyLimits.MaxRials)]`) plus `HasBuyTransaction`. `UpdateProductAsync` writes `product.Price = input.FinishedPrice` directly (never running `TryComputeFinishedPrice`), finds the latest non-deleted `Buy` row (`product.Transactions.Where(t => !t.IsDeleted && t.Direction == TransactionDirection.Buy).OrderByDescending(t => t.Date).ThenByDescending(t => t.Id).FirstOrDefault()`), updates `latestBuy.FinishedPrice = input.PaidPrice` when present, or fails on `nameof(input.PaidPrice)` (`"This product has no purchase transaction to attach a paid price to."`) if absent and `input.PaidPrice.HasValue`. `CaptureEditableState` tracks both `product.Price` and `latestBuy?.FinishedPrice` so paid-only edits report `Changed = true`.
    3. `GetInventoryRowsAsync` populates `SuggestedPrice = product.Price` across all 13 product type queries. `GetDetailsAsync` populates `PaidPrice` from the latest non-deleted `Buy` row in `details.Transactions` alongside `Price = product.Price`.
    4. `TransactionsDataService.GetSelectableProductsAsync(TransactionDirection.Sell)` requires `Price != null` across all 13 product type queries. `RecordSellAsync` rejects `input.Price is null` (`"Finished price is required."`, `nameof(SellInputModel.Price)`), validates `0..MoneyLimits.MaxRials`, loads `await products.FindAsync(input.ProductId)`, and rejects missing products or `product.Price is null` (`"This product has no price yet. Edit the product to set a finished price before selling."`, `nameof(SellInputModel.ProductId)`).
- Change: Update input models, service methods, and existing `EditProductInputModel` service test calls.
- Depends on: Step 1
- Edge cases / error handling:
  - Editing a legacy/test fixture product without a `Buy` transaction succeeds when `PaidPrice is null`.
  - Setting `FinishedPrice = 0` makes the product sellable; clearing `FinishedPrice = null` blocks selling again.
  - `GetSelectableProductsAsync(TransactionDirection.Buy)` behavior remains unchanged for existing tests.
- Tests:
  - `ProductsDataServiceTests`: create Phone, Glass, Case, Camera Lens Protector, Device, and Accessory with `Price = null`; reject `Price = null` with `ProfitAmount`/`ProfitPercent`; edit `PaidPrice` only; edit `FinishedPrice` only; clear `FinishedPrice` to `null`; reject `PaidPrice` when product lacks a Buy transaction.
  - `TransactionsDataServiceTests`: verify unpriced products across types are excluded from `GetSelectableProductsAsync(Sell)`, rejected by `RecordSellAsync`, unlocked once `UpdateProductAsync` sets `FinishedPrice`, and verify `RecordSellAsync` rejects `Price = null`.
- Verify: `dotnet build src/MobileShop.slnx --nologo && dotnet test src/MobileShop.slnx --nologo --no-build`.
- Done when: All create/edit/sell pricing rules and unpriced-sell guards pass service tests.
- Risk: HIGH
- Confidence: HIGH

---

## Stage 2 — Record Buy, Product Edit, and Record Sell UI

## ~~[x] Step 3 — Wire optional Buy pricing on Create pages, separate Paid/Finished UI on Edit/Details, and update pricing JS/CSS~~
- Files:
  - inspect: `src/MobileShop.Web/Pages/Products/Create*.cshtml`, `src/MobileShop.Web/Pages/Shared/_ProductCreate*Form.cshtml`, `src/MobileShop.Web/Pages/Products/Edit.cshtml`, `src/MobileShop.Web/Pages/Products/Edit.cshtml.cs`, `src/MobileShop.Web/Pages/Products/Details.cshtml`, `src/MobileShop.Web/Pages/Index.cshtml.cs`, `src/MobileShop.Web/Pages/Transactions/Index.cshtml`, `src/MobileShop.Web/Pages/Transactions/Details.cshtml`, `src/MobileShop.Web/wwwroot/js/create-product-pricing.js`, `src/MobileShop.Web/wwwroot/js/site.js`, `src/MobileShop.Web/wwwroot/css/controls.css`, `src/MobileShop.Tests/Web/Pages/Products/EditModelTests.cs`
  - modify:
    - `src/MobileShop.Web/wwwroot/js/create-product-pricing.js`
    - `src/MobileShop.Web/wwwroot/js/site.js`
    - `src/MobileShop.Web/wwwroot/css/controls.css`
    - `src/MobileShop.Web/Pages/Products/Edit.cshtml`, `src/MobileShop.Web/Pages/Products/Edit.cshtml.cs`
    - `src/MobileShop.Web/Pages/Products/Details.cshtml`, `src/MobileShop.Web/Pages/Index.cshtml.cs`, `src/MobileShop.Web/Pages/Transactions/Index.cshtml`, `src/MobileShop.Web/Pages/Transactions/Details.cshtml`
    - `src/MobileShop.Web/Pages/Products/Create*.cshtml` (verify/add optional helper text and ensure no `required` attribute on `Input.Price`), plus verify `_ProductCreate*Form.cshtml` compiles against `long? Price`
    - `src/MobileShop.Tests/Web/Pages/Products/EditModelTests.cs` (+ add Create PageModel optional pricing tests)
- Symbols:
  - `EditModel.MapToEditModel`, `EditModel.OnPostAsync`
  - `create-product-pricing.js` (`updateFinished`, `onPaidPriceInput`, separate-pricing mode)
  - `site.js` (`moneyInputSelector`), `controls.css` (`.form-control[data-finished-price][readonly]`)
- Current -> Desired:
  - Currently `create-product-pricing.js` writes `0` into `#finished-price` when Paid price is blank and overwrites `#finished-price` on `PaidPrice` input; `Edit.cshtml` renders one editable `Product.Price` and a `readonly` `#finished-price`; `controls.css` darkens all `[data-finished-price]`; `Products/Details.cshtml` shows neither Paid nor Finished price; `EditModel.MapToEditModel` queries transactions without `!IsDeleted` and falls back `paidPrice = product.Price`.
  - Desired:
    1. In `create-product-pricing.js`: in Create mode, blank Paid price + blank Profit inputs keep `#finished-price` empty (`""`). When form/container carries `data-separate-pricing` (or `[data-finished-price]` lacks `readonly`), editing `PaidPrice` or `FinishedPrice` directly ONLY recalculates the `ProfitAmount` / `ProfitPercent` readout (if both prices exist and `PaidPrice > 0`, non-negative profit) and NEVER mutates the other price field; editing `ProfitPercent` or `ProfitAmount` calculates `FinishedPrice = PaidPrice + profit` (and triggers `change`/`input` or marks `UpdateFinishedPrice` in BulkEdit) without touching `PaidPrice`.
    2. In `controls.css`: scope darkened background strictly to `.form-control[data-finished-price][readonly]`.
    3. In `site.js`: ensure `moneyInputSelector` matches writable `[data-finished-price]:not([readonly])` so jQuery validation normalizer strips space separators before validation alongside `[name*="Price"]`.
    4. In `Edit.cshtml` & `Edit.cshtml.cs`: bind `Product.PaidPrice` (`[data-price]`) and `Product.FinishedPrice` (`[data-finished-price]`, writable `<input>` without `readonly`), set `<form id="productEditForm" ... data-separate-pricing>`, pre-fill `PaidPrice = latestBuy?.FinishedPrice` (`!t.IsDeleted && t.Direction == TransactionDirection.Buy`, ordered by `Date` desc, `Id` desc — NO fallback to `product.Price`), `FinishedPrice = product.Price`, and `HasBuyTransaction = latestBuy is not null`. Disable `Product.PaidPrice` input with helper text when `!HasBuyTransaction`, and show an `"Unpriced — set Finished price to make available for sale."` alert when `Product.FinishedPrice is null`.
    5. In `Products/Details.cshtml`, `Pages/Index.cshtml.cs`, `Transactions/Index.cshtml`, `Transactions/Details.cshtml`: format null prices via `ToIrrOrPlaceholder()` / `ToTomanOrPlaceholder()` (`"Not priced"`), and add **Paid price** and **Finished price** rows to `Products/Details.cshtml`.
    6. Ensure all 13 `Create*.cshtml` pages leave `Input.Price` optional without HTML `required`.
- Depends on: Step 2
- Edge cases / error handling:
  - `PaidPrice > FinishedPrice` (selling at a loss) is valid and saves cleanly; JS clears `ProfitPercent`/`ProfitAmount` helper readouts cleanly instead of producing negative validation errors.
  - Validation round-trips preserve user-entered `PaidPrice` and `FinishedPrice` independently.
- Tests:
  - Migrate existing `EditModelTests.cs` usages of `Price` to `FinishedPrice`/`PaidPrice` and add tests for independent edits, clearing prices to `null`, soft-deleted Buy ignored, and missing Buy transaction guard.
  - Add Create PageModel tests verifying empty `Input.Price` saves cleanly on `CreatePhoneModel`, `CreateGlassModel`, and `CreateCableModel`.
- Verify: `dotnet build src/MobileShop.slnx --nologo && dotnet test src/MobileShop.slnx --nologo --no-build`.
- Done when: Create pages accept empty price, Edit & Details handle Paid and Finished prices separately, and all PageModel tests pass.
- Risk: MEDIUM
- Confidence: HIGH

## ~~[x] Step 4 — Enforce mandatory Sell price and unpriced blocking in Transactions/Sell UI and PageModel tests~~
- Files:
  - inspect: `src/MobileShop.Web/Pages/Transactions/Sell.cshtml`, `src/MobileShop.Web/Pages/Transactions/Sell.cshtml.cs`, `src/MobileShop.Web/wwwroot/js/product-picker.js`, `src/MobileShop.Tests/Web/Pages/Transactions/RecordModelTests.cs`
  - modify: `src/MobileShop.Web/Pages/Transactions/Sell.cshtml`, `src/MobileShop.Web/Pages/Transactions/Sell.cshtml.cs`, `src/MobileShop.Web/wwwroot/js/product-picker.js`, `src/MobileShop.Tests/Web/Pages/Transactions/RecordModelTests.cs`
- Symbols:
  - `SellModel.OnGetAsync`, `SellModel.OnPostAsync`, `SellInputModel.Price`
  - `product-picker.js` (`setSelection`, `clearSuggestedPrice`)
- Current -> Desired:
  - Currently `SellInputModel.Price` defaults to `0`, `<input asp-for="Input.Price" ... />` lacks `required`, and `SellModel.OnPostAsync` attaches every service failure to `string.Empty` (ignoring `result.ErrorField`).
  - Desired: `SellInputModel.Price` is `[Required] long?`, `Sell.cshtml` renders `<input asp-for="Input.Price" ... required />` initially empty, `product-picker.js` autofills `SuggestedPrice` cleanly (including `"0"` when price is literally `0`) and resets to `""` on clear, and `SellModel.OnPostAsync` maps non-null `result.ErrorField` to `$"Input.{result.ErrorField}"` (falling back to `string.Empty`).
- Depends on: Step 2
- Edge cases / error handling:
  - Submitting empty `Input.Price` fails both HTML5 `required` + DataAnnotations `[Required]` + service guard.
  - Tampered POST targeting an unpriced `ProductId` returns a clear error telling the user to edit the product price first.
- Tests:
  - `RecordModelTests`: verify null `Input.Price` rejected, unpriced product rejected with error, priced product sells cleanly, and `SuggestedPrice == 0` stays supported.
- Verify: `dotnet build src/MobileShop.slnx --nologo && dotnet test src/MobileShop.slnx --nologo --no-build`.
- Done when: `Transactions/Sell` requires a price, hides unpriced stock, rejects unpriced submissions, and PageModel tests pass.
- Risk: LOW
- Confidence: HIGH

---

## Stage 3 — Same-Type Bulk Edit for Shared Properties & Pricing

## ~~[x] Step 5 — Implement same-type Bulk Edit data contracts and atomic service operations~~
- Files:
  - inspect: `src/MobileShop.Services/DataServices/Interfaces/IProductsDataService.cs`, `src/MobileShop.Services/DataServices/Api/ApiProductsDataService.cs`, `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs`
  - create: `src/MobileShop.Models/ViewModels/Web/BulkEditProductContextViewModel.cs`, `src/MobileShop.Models/ViewModels/Web/BindModels/BulkEditProductsInputModel.cs`
  - modify: `src/MobileShop.Services/DataServices/Interfaces/IProductsDataService.cs`, `src/MobileShop.Services/DataServices/Api/ApiProductsDataService.cs`, `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs`, `src/MobileShop.Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs`
- Symbols:
  - `IProductsDataService.GetProductsForBulkEditAsync(IReadOnlyCollection<int> productIds)`
  - `IProductsDataService.BulkUpdateProductsAsync(BulkEditProductsInputModel input)`
  - `ApiProductsDataService` stubs throwing `NotImplementedException` for both new interface methods
  - `BulkEditProductContextViewModel` (`Type`, `SharedModelId`, `AllHaveBuyTransaction`, `AnyHasBuyTransaction`, selected product summaries, per-field common value + `IsMixed` metadata)
  - `BulkEditProductsInputModel` (`ProductIds`, `Type`, `UpdatePaidPrice`, `PaidPrice`, `UpdateFinishedPrice`, `FinishedPrice`, `UpdateNotes`, `Notes`, `UpdateColorId`, `ColorId`, `UpdateIsSecondHand`, `IsSecondHand`, `UpdateGuarantee`, `ClearGuarantee`, `GuaranteeCorporation`, `GuaranteeExpiry`, `GuaranteeNotes`, `UpdatePartNumberId`, `PartNumberId`, `UpdateSupportsDualSim`, `SupportsDualSim`, `UpdateSupportsEsim`, `SupportsEsim`, `UpdateCpu`, `Cpu`, `UpdateGpu`, `Gpu`, `UpdateDisplaySize`, `DisplaySize`, `UpdateConnector1Id`, `Connector1Id`, `UpdateConnector2Id`, `Connector2Id`, `UpdateCableLength`, `CableLength`, `UpdateWattage`, `Wattage`, `UpdatePd`, `Pd`, `UpdatePortCount`, `PortCount` [Charger only], `UpdateCapacityMah`, `CapacityMah`, `UpdateMaxWattage`, `MaxWattage`, `UpdatePortTypes`, `PortTypes` [Power Bank; derives `PortCount`], `UpdateStorageKind`, `StorageKind`, `UpdateStorageCapacityId`, `StorageCapacityId`, `UpdateSpeed`, `Speed`, `UpdateHeadphoneKind`, `HeadphoneKind`, `UpdateHeadphoneConnection`, `HeadphoneConnection`, `UpdateHeadphoneNoiseCancelling`, `HeadphoneNoiseCancelling`, `UpdateHeadphoneConnectorId`, `HeadphoneConnectorId`, `UpdateHeadphoneHasMicrophone`, `HeadphoneHasMicrophone`, `UpdateCompatibleModels`, `CompatibleModels`)
- Current -> Desired:
  - Currently only single-item edit (`UpdateProductAsync`) and multi-select delete (`SoftDeleteProductsAsync`) exist.
  - Desired:
    1. `GetProductsForBulkEditAsync(ids)`: deduplicates positive IDs, loads tracked/untracked products via `EditIncludes`, rejects missing IDs or mixed canonical types (`"Select products of the same type to edit them in bulk."`), computes `SharedModelId` (non-null only when every item shares one `ModelId`), `AllHaveBuyTransaction`/`AnyHasBuyTransaction`, selected item summaries, and common-vs-mixed state for every bulk-editable shared property of that `Type`.
    2. `BulkUpdateProductsAsync(input)`: validates ALL selected items (existence, single matching `Type`, money bounds `0..MoneyLimits.MaxRials`, Buy-transaction presence on every item when `UpdatePaidPrice && PaidPrice.HasValue`, FK checks for `ColorId`/`PartNumberId`/`Cpu`/`Gpu`/`Connectors`/`StorageCapacityId`/`CompatibleModels`, `Glass`/`CameraLensProtector` non-empty fits) BEFORE mutating any entity. Applies only flags marked `true` atomically in a single `SaveChangesAsync()` call:
       - `UpdateFinishedPrice`: sets `product.Price = input.FinishedPrice` (independently of `PaidPrice`).
       - `UpdatePaidPrice`: sets latest non-deleted `Buy` `Transaction.FinishedPrice = input.PaidPrice` on each product.
       - `UpdateGuarantee` / `ClearGuarantee`: updates/creates guarantee fields when `UpdateGuarantee` (and `!ClearGuarantee`), or removes `GuaranteeProfile` when `ClearGuarantee`.
       - `Phone`: writes `PartNumberId` (only when all selected phones share `ModelId`), `SupportsDualSim`, `SupportsEsim` explicitly when toggled.
       - `PowerBank`: updates `CapacityMah`, `MaxWattage`, `Pd`, and `Ports` + derived `PortCount` from `PortTypes`.
       - `PortableStorage`: updates `StorageKind`, `StorageCapacityId`, `Speed`.
       - `Glass` / `CameraLensProtector`: synchronizes fits and rebuilds `Model` names via `GlassModelNaming.Build` per manufacturer when `UpdateCompatibleModels`.
       - Unique fields (`Barcode`, `IMEI1`, `IMEI2`, `AppleId.Email`, `AppleId.Password`, `SecurityAnswer1..3`) are strictly untouched.
- Depends on: Step 2
- Edge cases / error handling:
  - Mixed product types -> validation failure with zero mutations.
  - Cross-model phones -> `UpdatePartNumberId = true` rejected cleanly.
  - `UpdateGuarantee` + `ClearGuarantee` both true -> `ClearGuarantee` clears or rejects ambiguous flag combination cleanly (`ClearGuarantee` takes precedence or fails validation; standardize in implementation: reject both simultaneously).
  - Unchanged submission (`Changed = false`) skips `SaveChangesAsync()` and returns `"No changes were made."`.
- Tests:
  - Same-type bulk edit across 2 Phones (same model vs different models, verifying `IMEI1`/`IMEI2`/`Barcode` untouched), 2 Glasses (`CompatibleModels` + model name rebuild), 2 PowerBanks (ports + derived `PortCount`), 2 Accessories (`PaidPrice` and `FinishedPrice` edited separately + clearing `FinishedPrice` to `null`); mixed-type rejection; atomic rollback on validation error (zero partial writes).
- Verify: `dotnet build src/MobileShop.slnx --nologo && dotnet test src/MobileShop.slnx --nologo --no-build`.
- Done when: Bulk Edit service methods handle all 13 types atomically with full unit test coverage.
- Risk: HIGH
- Confidence: MEDIUM

## ~~[x] Step 6 — Add Bulk Edit UI on Products/Index and Products/BulkEdit page with PageModel tests~~
- Files:
  - inspect: `src/MobileShop.Web/Pages/Products/Index.cshtml`, `src/MobileShop.Web/Pages/Products/Index.cshtml.cs`, `src/MobileShop.Web/wwwroot/js/products-bulk-select.js`, `src/MobileShop.Web/wwwroot/css/surfaces.css`, `src/MobileShop.Web/Pages/Products/Edit.cshtml`, `src/MobileShop.Web/Pages/Shared/_ProductEditForm.cshtml`
  - create: `src/MobileShop.Web/Pages/Products/BulkEdit.cshtml`, `src/MobileShop.Web/Pages/Products/BulkEdit.cshtml.cs`, `src/MobileShop.Web/Pages/Shared/_ProductBulkEditForm.cshtml`, `src/MobileShop.Tests/Web/Pages/Products/BulkEditModelTests.cs` (and extend `IndexModelTests.cs`)
  - modify: `src/MobileShop.Web/Pages/Products/Index.cshtml`, `src/MobileShop.Web/Pages/Products/Index.cshtml.cs`, `src/MobileShop.Web/wwwroot/js/products-bulk-select.js`, `src/MobileShop.Web/wwwroot/css/surfaces.css`
- Symbols:
  - `IndexModel.OnPostEditSelectedAsync`
  - `BulkEditModel.OnGetAsync`, `BulkEditModel.OnPostAsync`, `BulkEditModel.OnPostCreateManufacturerAsync`, `BulkEditModel.OnPostCreateModelAsync`, `BulkEditModel.OnGetModelsAsync`
  - `products-bulk-select.js` (`#bulkEditProductsBtn`, `#mixedTypesHint`, submitter-aware confirm)
  - `surfaces.css` (`.status-chip--unpriced`)
- Current -> Desired:
  - Currently `.bulk-actions-bar` on `Products/Index` only has `"Remove selected"` and no `"Unpriced"` chip appears in inventory rows.
  - Desired:
    1. On `Products/Index.cshtml`: add `data-product-type="@p.Type"` on `.js-product-select`, render `<span class="status-chip status-chip--unpriced">Unpriced</span>` when `!p.SuggestedPrice.HasValue`, style `.status-chip--unpriced` in `surfaces.css` for light/dark themes, add `#bulkEditProductsBtn` (`asp-page-handler="EditSelected"`) in `.bulk-actions-bar`, and add `<div id="mixedTypesHint" class="alert alert-warning" role="alert" hidden>Select products of the same type to edit them in bulk.</div>`.
    2. In `products-bulk-select.js`: track distinct checked `data-product-type` values; enable `#bulkEditProductsBtn` ONLY when `count >= 1 && distinctTypes.size === 1`; show `#mixedTypesHint` when `distinctTypes.size > 1`; run delete `window.confirm(...)` ONLY when `event.submitter === deleteButton` so clicking `"Edit selected"` submits directly without a delete confirmation prompt.
    3. `IndexModel.OnPostEditSelectedAsync`: validates selected IDs via `GetProductsForBulkEditAsync` and redirects to `/Products/BulkEdit?ids=...` preserving return query filters (`type`, `availability`, etc.), or redirects back with `ErrorMessage` if empty/mixed.
    4. `BulkEdit.cshtml(.cs)` & `_ProductBulkEditForm.cshtml`: displays a summary table of selected items (title, identifier, current Paid price, current Finished price), independent editable `PaidPrice` (`[data-price]`) and `FinishedPrice` (`[data-finished-price]`) with optional Profit calculator under `[data-separate-pricing]` and explicit `UpdatePaidPrice` / `UpdateFinishedPrice` toggles, shared type-specific controls (showing `"Mixed values — unchanged unless applied"` hints where items differ, excluding all unit-unique fields, disabling `PartNumberId` with explanation when `SharedModelId == null`, using `GetStorageCapacitiesAsync()` dropdown for `PortableStorage`), and minimal inline JS auto-checking `Update<Field>` whenever a control changes while preserving explicit toggle state to allow clearing nullable values.
- Depends on: Step 3, Step 5
- Edge cases / error handling:
  - Direct GET to `/Products/BulkEdit` with missing, empty, or mixed-type `ids` renders a clear alert and back link to `/Products/Index` instead of throwing.
  - Inline Manufacturer/Model modal works for `Glass` and `Camera Lens Protector` compatible-phone lists without element ID collisions.
- Tests:
  - `IndexModelTests`: `OnPostEditSelectedAsync` redirects for same-type IDs and sets `ErrorMessage` for mixed types / empty selection.
  - `BulkEditModelTests`: `OnGetAsync` rejects mixed types / missing IDs and accurately flags common vs mixed fields; `OnPostAsync` bulk-updates shared properties and separate `PaidPrice`/`FinishedPrice`, preserves unique fields, and preserves mixed-unchecked fields.
- Verify: `dotnet build src/MobileShop.slnx --nologo && dotnet test src/MobileShop.slnx --nologo --no-build`.
- Done when: Same-type Bulk Edit UI and PageModel tests work cleanly end-to-end.
- Risk: HIGH
- Confidence: HIGH

---

## Stage 4 — End-to-End SQLite Verification & Quality Gate

## ~~[x] Step 7 — Add end-to-end SQLite & upgrade integration tests covering unpriced-to-sold lifecycle~~
- Files:
  - inspect: `src/MobileShop.Tests/Services/DataServices/Dal/ProductsDataServiceSqliteTests.cs`, `src/MobileShop.Tests/Dal/Initialization/DatabaseMigratorTests.cs`
  - modify: `src/MobileShop.Tests/Services/DataServices/Dal/ProductsDataServiceSqliteTests.cs`, `src/MobileShop.Tests/Dal/Initialization/DatabaseMigratorTests.cs`
- Symbols: `ProductsDataServiceSqliteTests`, `DatabaseMigratorTests`
- Current -> Desired:
  - Desired: Real SQLite integration tests cover the full workflow end-to-end against real relational SQLite constraints and migrations:
    1. Create products with blank `Price` -> `Product.Price == null`, `Buy` `Transaction.FinishedPrice == null`.
    2. Unpriced product is excluded from `TransactionsDataService.GetSelectableProductsAsync(TransactionDirection.Sell)` and rejected by `RecordSellAsync`.
    3. `ReportsDataService` evaluates null buy costs cleanly with zero exceptions.
    4. Single `Edit` (`UpdateProductAsync`) and `BulkEdit` (`BulkUpdateProductsAsync`) update `PaidPrice` and `FinishedPrice` separately without overwriting each other.
    5. Priced product appears in `GetSelectableProductsAsync(TransactionDirection.Sell)` with `SuggestedPrice` and completes `RecordSellAsync`.
    6. `DatabaseMigrator` upgrades seeded legacy SQLite databases cleanly with the new nullable migration.
- Depends on: Step 1–6
- Edge cases / error handling: Ensure temp SQLite DB files (`-wal`/`-shm`) are cleaned up in `Dispose`/`finally`.
- Tests: As above in `ProductsDataServiceSqliteTests.cs` and `DatabaseMigratorTests.cs`.
- Verify: `dotnet build src/MobileShop.slnx --nologo && dotnet test src/MobileShop.slnx --nologo --no-build`.
- Done when: All real SQLite lifecycle and upgrade tests pass.
- Risk: MEDIUM
- Confidence: HIGH

## ~~[x] Step 8 — Full validation, GlobalUsings & CSS/JS audit, and graphify update~~
- Files:
  - inspect: all files modified or created across Stages 1–3
  - modify: `graphify-out/*` (via `graphify update .`), minor cleanup if any redundant `using` or UI/a11y defect is spotted
- Symbols: Solution-wide (`src/MobileShop.slnx`)
- Current -> Desired: Clean solution build & full test pass, zero redundant `using` directives violating `.agents/project.md`, zero `src/MobileShop.Api` regressions, updated AST knowledge graph.
- Change:
  - Run `dotnet build src/MobileShop.slnx --nologo && dotnet test src/MobileShop.slnx --nologo --no-build`.
  - Verify all new/modified `.cs` files obey `GlobalUsings.cs` rules, Apple ID passwords remain plaintext, and light/dark CSS themes render `.status-chip--unpriced` cleanly.
  - Run `graphify update .` from the repo root.
- Depends on: Step 1–7
- Edge cases / error handling: Confirm no leftover temp DB files or stray build artifacts remain tracked/untracked in git.
- Tests: Full `dotnet test src/MobileShop.slnx` suite passes 100%.
- Verify: Record exact CI run number (`Action: #<run_number> — Success`) and final test counts.
- Done when: Global Definition of Done is satisfied and ready for Reviewer Job B & Stage sign-off.
- Risk: LOW
- Confidence: HIGH

## Global Definition of Done
- `Product.Price` (`FinishedPrice`) and `Transaction.FinishedPrice` (`PaidPrice` on `Buy` rows) are nullable (`long?`) via a forward-only EF Core migration preserving existing check constraint names and SQLite column types.
- `Products/Edit` and `ProductsDataService.UpdateProductAsync` edit `PaidPrice` and `FinishedPrice` independently without overwriting either value.
- `Products/Index` + `Products/BulkEdit` allow multi-selecting products of the exact same type and atomically editing their shared non-unique properties plus independent `PaidPrice` and `FinishedPrice`; mixed-type bulk selection is rejected in both UI and service.
- All 13 `Products/Create*` pages allow leaving `Price` empty; `Transactions/Sell` requires `Price` and excludes/rejects unpriced products until edited with a `FinishedPrice`.
- Solution builds cleanly and the full automated test suite (Models, Dal, Services, Web PageModels, SQLite migrations & upgrades) is green on CI (`Action: #<run_number> — Success`).
