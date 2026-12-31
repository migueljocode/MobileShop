# Plan — Fix the audit findings, Stages 1-12

## Requirements, Constraints & Assumptions
- **Source:** the bug audit at commit `51ceb5b` (`git show 51ceb5b:.agents/chat/audit.md`), which describes every MS id; this file stands alone. The owner asked (2026-12-28) for all stages and steps at once.
- **Owner decisions:** profit = sell − buy, counted when sold, and unsold stock shows no loss (MS-004). Sales can be voided or returned (MS-048). A past period's profit is shared only among people employed then (MS-055). The factor gets one empty notes box, filled by pen (MS-049). RAM and internal storage are wanted, both optional for now (MS-045).
- **Not planned:** buying back a phone the shop already sold (MS-040's open question); MS-019 and MS-059 (reasons given in Stages 11 and 10).
- **Constraints:** layering Web -> Services -> Dal -> Models; schema changes only where a step says so; no new packages or test tools; `MobileShop.Api` changes only as stubs for new interface members; UI text stays English, factors stay Persian.
- **Assumptions:** a voided or returned sale is removed from its original period (no negative entry in the return month); today's share percentages apply to past periods (no share history); 500 items per batch is enough; one factor holds one person and one kind of transaction.
- **Paths** are relative to `src/` unless they start with `.`. "Tests" in a Files line means the test files for the listed classes, plus new ones the step asks for.

## How to use this plan
- Follow `TODO.md` order, one step per commit. Keep the later stages in this file when a stage finishes (owner request).
- Line numbers are from commit `d6c3535`; after earlier steps they move, so locate code by symbol name.

## Reviewer Briefing
- **Step 7 (HIGH):** new payout arithmetic; check the per-date eligibility and scaling.
- **Step 11 (HIGH):** a migration voids duplicate sales before adding the unique index.
- **Step 36 (HIGH, MEDIUM confidence):** installer data safety; only shellcheck and `test-install.sh` cover it.
- **Step 37 (LOW confidence):** the schema fingerprint must not reject valid upgraded databases.
- **Step 22 (MEDIUM):** a data migration fills the shop profile so the printed factor looks as before.

# Stage 1 — Wrong item, wrong price and accidental submits (MS-046, MS-050, MS-027)

## [ ] Step 1 — Open the right item from the second-hand list (MS-046)
- Files: inspect: `src/MobileShop.Web/Pages/Products/SecondHand.cshtml`, `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs` (`GetSecondHandRowsAsync`, `GetDetailsAsync` phone branch), `src/MobileShop.Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs` (~385-405), `src/MobileShop.Tests/Dal/BaseClass/TestDataHelpers.cs`; modify: `SecondHand.cshtml`, `ProductsDataServiceTests.cs`; create: none; do not touch: `ProductsDataService.cs`, `Details.cshtml(.cs)`, `Products/Index.cshtml`.
- Symbols: the Details link in `SecondHand.cshtml`, `ProductListItemViewModel.ProductId`, `IProductsDataService.GetSecondHandRowsAsync`, `GetDetailsAsync(int id, string type)`.
- Current -> Desired: the link passes `EntityId` (`Phone.Id`) -> it passes `ProductId`, like `Products/Index`.
- Change: line 41: `asp-route-id="@product.EntityId"` -> `asp-route-id="@product.ProductId"`. Nothing else in the view. Commit: `fix(products): open the right item from the second-hand list`.
- Depends on: none.
- Edge cases: rows with equal ids (tablet, watch, laptop) behave as before.
- Tests: add `[Fact] GetSecondHandRowsAsync_ProductId_opens_the_same_phone_when_ids_differ` after `GetSecondHandRowsAsync_only_returns_second_hand_products`: call `TestDataHelpers.CreateProduct(Context)` once (a product with no phone, so the ids drift), create a second product, add a `SecondHand` (TestPeriodDays 3, UsedDurationDays 1) and a `Phone` (`TestDataHelpers.GenerateImei()`) for it and save. Assert the single row has `EntityId != ProductId` and `(await _service.GetDetailsAsync(row.ProductId, "phone"))!.IMEI1` equals the phone's IMEI.
- Verify: CI green with `Action: #<run_number> — Success`; the view diff is exactly one attribute.
- Done when: the link uses `ProductId` and the new test passes in CI.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 2 — Never build a selling price without a paid price (MS-050)
- Files: inspect: `src/MobileShop.Web/wwwroot/js/create-product-pricing.js`, `src/MobileShop.Web/Pages/Products/BulkEdit.cshtml` (price fields, toggle script), `Edit.cshtml`; modify: `create-product-pricing.js`, `BulkEdit.cshtml`; create: none; do not touch: Create pages, input models, services, `site.js`.
- Symbols: `updateFromAmount()` (separate-pricing branch), `Model.BulkContext.AllHaveBuyTransaction`, `Model.BulkContext.PaidPrice.IsMixed`.
- Current -> Desired: in separate mode an empty paid price counts as 0, so Finished price becomes the profit -> Finished price stays as it is until there is a paid price.
- Change:
  1. `updateFromAmount()`: replace the body of the `if (isSeparateMode)` block with
     ```js
     if (isNaN(amount) || isNaN(price)) {
         percentEl.value = '';
         return;
     }
     percentEl.value = price > 0 ? (amount / price * 100).toFixed(2) : '';
     const finished = Math.max(0, price + amount);
     setFinishedDisplay(finished, true);
     return;
     ```
     The Create-mode code below it is unchanged.
  2. `BulkEdit.cshtml`, inside the Profit amount `col-md-3`, after its input group:
     ```razor
     @if (!Model.BulkContext.AllHaveBuyTransaction || Model.BulkContext.PaidPrice.IsMixed)
     {
         <span class="form-text text-muted">Profit needs one paid price. If paid prices differ, set the finished price directly.</span>
     }
     ```
  Commit: `fix(web): keep the finished price when the paid price is unknown`.
- Depends on: none.
- Edge cases: paid price 0 is a real value (finished = amount, percent blank); after one paid price is typed in bulk, profit works; clearing it afterwards keeps the last finished price; the percent path is unchanged.
- Tests: none (no JS test runner, no server change).
- Verify: CI green; manual (owner, `dotnet run --project src/MobileShop.Web`): (a) bulk edit two items bought at different prices and type 500000 in Profit amount: Finished price does not change, "Apply finished price" stays unticked, the hint shows; (b) then type 1000000 in Paid price and 500000 in Profit amount: Finished price is 1 500 000 and ticked; (c) single Edit of an unpriced item: a profit amount does not change Finished price.
- Done when: an empty paid price never changes Finished price on Edit or Bulk Edit.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 3 — Enter submits only from form fields (MS-027)
- Files: inspect: `src/MobileShop.Web/wwwroot/js/site.js` (`wireComboboxKeys`, global `keydown` ~275-311), `combobox.js` (~178-200), `person-picker.js`, `product-picker.js`, `Pages/Shared/_PersonPicker.cshtml`, `Pages/Account/Logout.cshtml`; modify: `site.js`, `person-picker.js`; create: none; do not touch: `combobox.js`, `product-picker.js`, `jalali-datepicker.js`, `create-glass-fits.js`, any `.cshtml`.
- Symbols: the global Enter `keydown` listener, `window.wireComboboxKeys` Enter branch, the person picker's `modal` and `saveButton`.
- Current -> Desired: Enter on a link, button or dropdown saves the form and Enter in a create-person dialog submits the outer form -> only `input` and `select` fields submit, controls keep their own action, and the dialog creates the person.
- Change:
  1. Global listener: first line `if (event.key !== 'Enter' || event.defaultPrevented) return;`. Replace the textarea and contenteditable checks with
     ```js
     if (!target.matches('input, select')) return;
     if (['button', 'submit', 'reset', 'image', 'file'].includes(target.type)) return;
     ```
     Keep the date-field, `.modal`, form, submit-button and disabled checks and the click. Update the comment: Enter submits only from form fields.
  2. `wireComboboxKeys`, Enter branch: replace `if (activeIndex < 0) return;` with
     ```js
     if (activeIndex < 0) {
         if (isOpen) event.preventDefault();
         return;
     }
     ```
  3. `person-picker.js`, after the `saveButton` click listener:
     ```js
     modal.addEventListener('keydown', function (event) {
         if (event.key !== 'Enter' || event.target.tagName !== 'INPUT') return;
         event.preventDefault();
         if (!saveButton.disabled) saveButton.click();
     });
     ```
  Commit: `fix(web): submit on Enter only from form fields`.
- Depends on: none.
- Edge cases: textareas (including dialog Notes) keep new lines; date fields and other modals behave as before; forms whose submit button is outside them (`form="..."`, Sell and create pages) still submit on Enter in a text field (browser default).
- Tests: none (no JS test runner).
- Verify: CI green; manual (owner): (a) product Edit: Enter on Cancel leaves without saving; (b) Enter on the Color dropdown opens or selects without saving; (c) Enter in a text field still saves; (d) Logout: Enter on Cancel does not log out; (e) Sell: in Create customer, Enter in First name creates or shows a dialog error, and records no sale; (f) Sell: Enter while search results are open records no sale. Then the full stage check: CI green for all stage commits, and the manual results of Steps 2 and 3 written in `act.md`.
- Done when: the six checks behave as described and CI is green.
- Risk: MEDIUM
- Confidence: MEDIUM

# Stage 2 — Profit counted on sale, Jalali periods and employee split (MS-004, MS-005, MS-055, MS-006, MS-018)

## [ ] Step 4 — Count profit when an item is sold (MS-004)
- Files: inspect: `MobileShop.Services/DataServices/Dal/ReportsDataService.cs` (14-156), `MobileShop.Models/ViewModels/Web/ProfitLossRowViewModel.cs`, `MobileShop.Web/Pages/Reports/ProfitLoss.cshtml` (~200-212), `MobileShop.Tests/Services/DataServices/Dal/ReportsDataServiceTests.cs`; modify: all four; create: none; do not touch: `DistributionCalculator.cs`, `IReportsDataService.cs`.
- Symbols: `GetProfitLossRowsAsync`, `GetProfitLossTrendAsync`, new private `GetSaleProfitsAsync(DateTime? from, DateTime? to)`, `ProfitLossRowViewModel`.
- Current -> Desired: an unsold purchase shows as a loss and its cost is charged again in the sale's period; the trend counts purchases when bought -> only sales appear; profit = sale price − purchase cost, counted on the sale date, the same way in table, total and chart.
- Change:
  1. Add `private sealed record SaleProfit(int ProductId, string ProductLabel, DateTime Date, long Price, long Cost, bool CostUnknown);` and `GetSaleProfitsAsync`: load all transactions once (the current projection), group by `ProductId`, order by `Date.Date` then `Direction` (Buy first). One sale: cost = sum of all Buy prices (`?? 0`). Several sales: each sale's cost = Buy prices since the previous sale. No Buy at all: cost = `ProductPrice ?? 0` for glass (as today), else 0. `CostUnknown` = a counted Buy has a null price, or no Buy counted and no glass price. Return the sales whose date is in `[from, to]` (date-only, inclusive).
  2. Rows: group those sales by product: `Bought` = sum of `Cost`, `Sold` = sum of `Price`, `CostUnknown` = any; order by `ProductId`.
  3. Trend: group by `Date.ToJalaliPeriodStart(interval)`, value = sum(`Price - Cost`), order by period. Delete the old cash-basis code.
  4. `ProfitLossRowViewModel`: add `public bool CostUnknown { get; init; }`. In the table's Bought cell add `@if (row.CostUnknown) { <span class="status-chip">Unpriced</span> }`.
  Commit: `fix(reports): count profit when an item is sold`.
- Depends on: none.
- Edge cases: sale dated before its purchase on the same day (date picker vs purchase time) is handled by the date-only ordering; a sale with no purchase shows cost 0 and the Unpriced chip; loss rows stay negative; periods with only purchases disappear (the chart already fills gaps).
- Tests: update `GetProfitLossTotalAsync_sums_sold_minus_bought_in_range` (50 -> 250), `GetProfitLossTrendAsync_groups_transactions_by_day_and_hour` (one point: 09:00, 60; daily 60), `GetProfitLossTrendAsync_groups_all_history_by_year` (one point: 2024-03-20, 130). Add `Unsold_purchase_is_not_a_loss_and_months_add_up`: buy 10 in January, sell 12 in February: January rows empty, February profit 2, both months total 2.
- Verify: CI green (all `ReportsDataServiceTests` pass).
- Done when: no unsold purchase appears in rows, total or trend.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 5 — Jalali periods and dates (MS-005)
- Files: inspect: `MobileShop.Web/Pages/Reports/ProfitLoss.cshtml.cs` (~45-65), `ProfitLoss.cshtml` (1-65), `MobileShop.Web/Pages/Transactions/Index.cshtml.cs` (~109-120), `MobileShop.Models/Extensions/JalaliDateExtensions.cs`, `ProductsDataService.cs` (`GetDetailsAsync`, lines 712-860), `MobileShop.Tests/Web/Pages/Reports/ProfitLossTests.cs`, `MobileShop.Tests/Web/Pages/Transactions/`; modify: the three page files, `ProductsDataService.cs`, affected tests; do not touch: `JalaliDateExtensions.cs`, stored dates.
- Symbols: `StartOfJalaliWeek` (Saturday), `StartOfJalaliMonth`, `StartOfJalaliYear`, `AddJalaliMonths`, `AddJalaliYears`, `JalaliDay`, `GetDateBounds`, `showMonthlyWeeks`, `currentIndex`.
- Current -> Desired: presets use Monday weeks and Gregorian months/years, the monthly chart drops days 29-31, guarantee dates show Gregorian -> all use the Jalali calendar.
- Change:
  1. Presets (both pages): week = `today.StartOfJalaliWeek()`, month = `today.StartOfJalaliMonth()`, year = `today.StartOfJalaliYear()`; `today` and `All` unchanged. Remove the Monday arithmetic.
  2. Chart ranges: Month = `EffectiveFrom.StartOfJalaliMonth()` to `AddJalaliMonths(1)`; Year = `StartOfJalaliYear()` to `AddJalaliYears(1)`; All = start of the first year to the end of the last year (all minus one tick). Week view: 5 buckets `(point.Period.JalaliDay() - 1) / 7` over `point.Period.StartOfJalaliMonth() == chartFrom`; `currentIndex = (DateTime.Now.JalaliDay() - 1) / 7`.
  3. In every `GetDetailsAsync` branch, format guarantee expiry with `ExpirationDate.ToJalaliDateString()` (replace `ToString("d")` and the raw concatenations).
  Commit: `fix: use Jalali periods and dates`.
- Depends on: Step 4.
- Edge cases: Esfand with 29/30 days; 31-day months put days 29-31 in "Week 5"; `All` with no transactions uses today.
- Tests: update preset expectations in `ProfitLossTests` and Transactions Index tests to Jalali starts; add one test that the month preset starts on `DateTime.Today.StartOfJalaliMonth()`.
- Verify: CI green; manual (owner): Month view shows 5 week bars and today's bar highlighted; product details show a Jalali guarantee date.
- Done when: no report or filter preset uses Gregorian or Monday boundaries.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 6 — Record when an employee left (MS-055, MS-018)
- Files: inspect: `MobileShop.Models/Entities/Employee.cs`, `ViewModels/Web/BindModels/EmployeeInputModel.cs`, `ViewModels/Web/EmployeeListItemViewModel.cs`, `ReportsDataService.cs` (217-424), `Pages/Reports/ProfitLoss.cshtml` (employee table ~262-312, edit modal ~466-525), `wwwroot/js/distribution-shares.js` (~55-90); modify: those; create: migration `AddEmployeeEndDate`; also modify: `MobileShop.Tests/Dal/EfStructures/MigrationChainTests.cs` (migration list); do not touch: `DistributionCalculator.cs`.
- Symbols: `Employee.EndDate`, `CreateEmployeeAsync`, `UpdateEmployeeAsync`, `UpdateEmployeeSharesAsync`, `ValidateEmployeeInput`.
- Current -> Desired: no leaving date; share limit checked and saved without a lock -> `EndDate` recorded when an employee becomes inactive; share writes serialized.
- Change:
  1. `Employee`: add `public DateTime? EndDate { get; set; }`. Generate the migration: `dotnet ef migrations add AddEmployeeEndDate --project src/MobileShop.Dal` (EF tools 10.0.x). If no SDK is available, hand-write the migration, Designer and snapshot like the earlier hand-written ones. **Every migration step in this plan** appends its id to `Migrations_are_discovered_in_order` (it asserts the exact list) and keeps `Snapshot_matches_the_current_model` green.
  2. `EmployeeInputModel` and `EmployeeListItemViewModel`: add `DateTime? EndDate`; add it to the `GetEmployeesAsync` projection.
  3. Create: `EndDate = input.IsActive ? null : input.EndDate ?? DateTime.Today`. Update: `EndDate = input.IsActive ? null : input.EndDate ?? employee.EndDate ?? DateTime.Today`; include it in the unchanged check. Validation: `EndDate` not before `HireDate` ("Leaving date cannot be before the hire date.").
  4. `private static readonly SemaphoreSlim ShareLock = new(1, 1);` hold it around the read-check-save in the three methods (release in `finally`).
  5. View: edit modal gets `<input name="employeeInput.EndDate" id="editEmployeeEndDate" data-jalali-date>` labelled "Left on" (prefilled from the posted value on error); edit button gets `data-end-date`; the script fills it; the table shows "Left {date}" for inactive employees. Delete confirm text: "Remove {name}? Removing erases them from every profit split. If they left the shop, edit them and untick Active instead."
  Commit: `feat(reports): record when an employee left`.
- Depends on: none.
- Edge cases: reactivating clears `EndDate` (a rehire after a gap should be a new employee); existing inactive employees keep null `EndDate`.
- Tests: service tests for set/clear/default/validation of `EndDate`.
- Verify: CI green incl. `MigrationChainTests` and `DatabaseMigratorTests`; manual: untick Active, table shows today's leaving date.
- Done when: inactive employees carry a leaving date and share writes can't race.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 7 — Share each sale only among people employed that day (MS-055)
- Files: inspect: `MobileShop.Services/Logging/Settings/DistributionCalculator.cs`, `IReportsDataService.cs`, `ReportsDataService.cs` (159-190), `DataServices/Api/ApiReportsDataService.cs`, `Pages/Reports/ProfitLoss.cshtml(.cs)` (~210-225 and share editor ~322-385), `distribution-shares.js` (~105-200), `MobileShop.Tests/Services/Logging/DistributionCalculatorTests.cs`, `ReportsDataServiceTests.cs`, `MobileShop.Tests/Web/Pages/Reports/ProfitLossTests.cs` (mocks the old signature, lines 18 and 546); modify: those; do not touch: share validation in `UpdateEmployeeSharesAsync`.
- Symbols: `DistributionCalculator.Calculate`, `DistributionRow`, `GetDistributionRowsAsync`, `GetSaleProfitsAsync` (Step 4).
- Current -> Desired: today's active employees split any period's total -> each sale's profit is split among those employed on its date.
- Change:
  1. `Calculate(IReadOnlyList<(DateTime Date, long Profit)> sales, IReadOnlyList<Employee> employees)`. Eligible on date d: `HireDate.Date <= d` and (`EndDate is { } end ? d <= end.Date : IsActive`). Per sale, `divisor = Math.Max(100, sum of eligible shares)`; `raw[e] += (decimal)profit * e.SharePercent / divisor`. Total = sum of profits. If total <= 0 every employee gets 0; else `floor(max(0, raw[e]))`. Shop row = total − employee amounts; its share % stays 100 − active shares. Rows: active employees plus anyone eligible for a sale. Add `long EligibleProfit` to `DistributionRow`. Keep the 0-100 check on every employee and apply `IsActive` only to the active-total check: remove the `activeEmployees` pre-filter from the payout path, or inactive employees lose past shares.
  2. `GetDistributionRowsAsync(DateTime? from, DateTime? to)`: sales from `GetSaleProfitsAsync`, all non-removed employees with `HireDate`, `EndDate`, `IsActive`. Update the interface, the API stub and the page call.
  3. Share editor: put `data-eligible-profit` (from the matching row, else total) on each `[data-share-row]`; in the script use it per row for "was"/"now" (zero when the total is a loss).
  Commit: `fix(reports): split profit by who was employed`.
- Depends on: Steps 4, 6.
- Edge cases: no sales -> all 0; removed (deleted) employees never appear; shares over 100 on an old date (changed percentages) are scaled so the shop never goes negative from payouts.
- Tests: adapt calculator tests (one sale dated inside employment) and service distribution tests (seed a sale instead of passing a total); add: hired after the sale gets 0; left before the sale gets 0; inactive now but employed on the sale date gets their share; scaled over-100 case.
- Verify: CI green; manual: a period before a new hire shows 0 for them.
- Done when: a payout only counts sales from the employee's employment.
- Risk: HIGH
- Confidence: MEDIUM

## [ ] Step 8 — Dashboard counts only unsold stock (MS-006)
- Files: inspect: `MobileShop.Services/DataServices/Dal/HomeDataService.cs` (15-22), `MobileShop.Tests/Services/DataServices/Dal/HomeDataServiceTests.cs`; modify: both; do not touch: `Index.cshtml`.
- Symbols: `GetStockAsync`.
- Current -> Desired: "Phones in stock" and "Apple IDs in stock" count sold items -> only unsold ones.
- Change: `PhonesInStock = phones.CountAsync(p => !p.ProductNavigation.Transactions.Any(t => t.Direction == TransactionDirection.Sell))`; same for `AppleIdsInStock`; keep both second-hand counts. Commit: `fix(home): count only unsold stock`.
- Depends on: none.
- Edge cases: removed products are excluded by the Product filter reached through the navigation.
- Tests: in `GetStockAsync_excludes_sold_second_hand_phone_from_available_count` expect `PhonesInStock` 0; add a removed-product case.
- Verify: CI green; stage check: all Stage 2 commits green.
- Done when: sold items are not counted as stock.
- Risk: LOW
- Confidence: HIGH

# Stage 3 — Void and return sales (MS-048, MS-001)

## [ ] Step 9 — Store cancelled sales and hide them from business data (MS-048)
- Files: inspect: `MobileShop.Models/Entities/Transaction.cs`, `MobileShop.Dal/EfStructures/ModelBuilderExtensions.cs`, `AppDbContext.cs`; modify: those two; create: `MobileShop.Models/Enums/SaleCancelKind.cs` (next to `TransactionDirection`), migration `AddSaleCancellation`; also modify: `MobileShop.Tests/Dal/EfStructures/MigrationChainTests.cs` (migration list); do not touch: other entities.
- Symbols: `Transaction`, `ApplySoftDeleteForEntities`.
- Current -> Desired: a recorded sale can never be reversed -> a sale can be marked voided or returned and then disappears from stock, reports, counts and factors.
- Change: `public enum SaleCancelKind { Void, Return }`; on `Transaction` add `DateTime? CancelledOn`, `SaleCancelKind? CancelKind`, `[StringLength(200)] string? CancelReason`. In `ApplySoftDeleteForEntities`, build the filter for `Transaction` as `!IsDeleted && CancelledOn == null`. Generate the migration (see Step 6 note). Commit: `feat(transactions): store cancelled sales`.
- Depends on: Step 6 (migration workflow).
- Edge cases: because the filter is global, "sold" checks (`Transactions.Any(Sell)`), the Sell picker, P&L, dashboard and people counts all ignore cancelled sales automatically.
- Tests: a cancelled sale is absent from `GetProfitLossRowsAsync` and the product is selectable again via `GetSelectableProductsAsync`.
- Verify: CI green incl. `MigrationChainTests`.
- Done when: a sale with `CancelledOn` behaves as if it never happened in all queries.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 10 — Void or return a sale from the UI (MS-048)
- Files: inspect: `ITransactionsDataService.cs`, `TransactionsDataService.cs` (21-98, 449-520), `DataServices/Api/ApiTransactionsDataService.cs`, `TransactionListItemViewModel.cs`, `Pages/Transactions/Details.cshtml(.cs)`, `Index.cshtml(.cs)`; modify: those; do not touch: `RecordSellAsync`.
- Symbols: new `CancelSaleAsync(int transactionId, SaleCancelKind kind, string? reason)`, `SelectListRowsAsync`, `GenerateListFactorPdfAsync`, `DetailsModel.OnPostCancelAsync`.
- Current -> Desired: no way to reverse a sale -> the sale details page offers "Void sale (mistake)" and "Record return", each with a required reason; the list can show cancelled sales.
- Change:
  1. `CancelSaleAsync`: load tracked from `context.Transactions`; reject not found, `Direction != Sell` ("Only sales can be voided or returned."), empty or >200 reason; set `CancelledOn = DateTime.Now`, kind, reason; save. Add it to the interface and API stub.
  2. Details page (sales only): a form with a reason field and two submit buttons (`asp-page-handler="Cancel"`, hidden kind per button), `onsubmit` confirm; success -> TempData message and redirect to `/Transactions/Index?direction=cancelled`; failure -> redisplay with the error.
  3. List: direction option `cancelled` ("Voided / returned"); for it query `context.Transactions.IgnoreQueryFilters().Where(t => !t.IsDeleted && t.CancelledOn != null).Select(selector)`; add `SaleCancelKind? CancelKind` to the row and show "Sell (voided)/(returned)"; no Details link or factor controls in that view; `GenerateListFactorPdfAsync` rejects `cancelled`.
  Commit: `feat(transactions): void and return sales`.
- Depends on: Step 9.
- Edge cases: second cancel of the same sale -> "not found"; a returned item can be sold again; removed products still show in the cancelled list.
- Tests: service tests for success (product sellable, listed as cancelled with kind), empty reason, buy rejected, second cancel; page test for redirect.
- Verify: CI green; manual: sell, void, sell again; reports show only the second sale.
- Done when: both actions work from the sale details page.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 11 — Allow only one active sale per product (MS-001)
- Files: inspect: `MobileShop.Models/Entities/Configuration/TransactionConfiguration.cs`, `TransactionsDataService.RecordSellAsync` (319-395), `MobileShop.Tests/Dal/EfStructures/LegacyMoneyUpgradeTests.cs` (upgrade-test pattern); modify: configuration and service; create: migration `AddActiveSaleIndex`, a SQLite test; also modify: `MobileShop.Tests/Dal/EfStructures/MigrationChainTests.cs` (migration list); do not touch: the pre-check message.
- Symbols: `TransactionConfiguration.Configure`, `RecordSellAsync`.
- Current -> Desired: two concurrent requests can both sell one item -> the database refuses the second.
- Change:
  1. Configuration: add an explicit `builder.HasIndex(t => t.ProductId);` (there is none today; without it the filtered index would replace the FK index) and add `builder.HasIndex(t => t.ProductId, "IX_Transactions_ActiveSale").IsUnique().HasFilter("Direction = 1 AND IsDeleted = 0 AND CancelledOn IS NULL");` (`Sell` = 1).
  2. In the migration `Up`, before creating the index, void duplicates that already exist: `migrationBuilder.Sql("UPDATE Transactions SET CancelledOn = datetime('now'), CancelKind = 0, CancelReason = 'Duplicate sale voided during upgrade' WHERE Direction = 1 AND IsDeleted = 0 AND CancelledOn IS NULL AND Id NOT IN (SELECT MIN(Id) FROM Transactions WHERE Direction = 1 AND IsDeleted = 0 AND CancelledOn IS NULL GROUP BY ProductId);");`
  3. `RecordSellAsync`: catch `DbUpdateException` around `AddAsync` and return the existing "sale could not be recorded" failure.
  Commit: `fix(transactions): one active sale per product`.
- Depends on: Step 9.
- Edge cases: a voided or returned sale does not block a new one; duplicates voided by the upgrade stay visible in the cancelled list.
- Tests: SQLite test: a second active sale throws, voided + active is allowed; upgrade test: migrate to `AddSaleCancellation`, insert two sales, migrate up, one is voided.
- Verify: CI green; stage check: all Stage 3 commits green.
- Done when: the index exists and duplicates are impossible.
- Risk: HIGH
- Confidence: MEDIUM

# Stage 4 — Removal, re-entry and duplicate checks (MS-040, MS-041, MS-043, MS-002, MS-042, MS-012)

## [ ] Step 12 — Free the IMEI and email of removed products; check both IMEIs (MS-040, MS-043)
- Files: inspect: `MobileShop.Services/DataServices/Dal/ProductsDataService.cs` (`CreatePhoneAsync` ~1159-1170, `CreateAppleIdAsync` ~1385-1392, `UpdateProductAsync` phone branch ~1865-1890), `MobileShop.Dal/Repo/BaseRepo.cs` (`FindAllAsync` is no-tracking, `DeleteRangeAsync` soft-deletes); modify: `ProductsDataService.cs`, its tests; do not touch: product removal methods, entity configurations.
- Symbols: new private `IsImeiInUseAsync(string imei, int? exceptProductId = null)`; `CreatePhoneAsync`, `CreateAppleIdAsync`, `UpdateProductAsync`.
- Current -> Desired: a removed product keeps its IMEI/email blocked forever, IMEI 2 is never checked -> numbers of removed products are released, and IMEI 1/IMEI 2 are unique across both columns.
- Change:
  1. `IsImeiInUseAsync`: `var holders = await phones.FindAllAsync(p => p.IMEI1 == imei || p.IMEI2 == imei);` for each holder other than `exceptProductId`: if `products.CountAsync(x => x.Id == holder.ProductId) == 0` (removed) collect its id, else in use; `phones.DeleteRangeAsync` the collected ids; return in use.
  2. Create phone: reject IMEI 1 or IMEI 2 in use (field error on that input) and IMEI 2 equal to IMEI 1 ("IMEI 2 must differ from IMEI 1.").
  3. Edit phone: same checks for changed values, `exceptProductId = product.Id`.
  4. Apple ID: `appleIds.AnyAsync(x => x.Email.ToLower() == email.ToLower() && !x.ProductNavigation.IsDeleted)`.
  Commit: `fix(products): release removed IMEIs and check both`.
- Depends on: none.
- Edge cases: data removed before this change is released on first reuse; a live phone still blocks; soft-deleting the old phone row satisfies the filtered unique index on IMEI 1.
- Tests: re-create after removal (phone and Apple ID); IMEI 2 duplicate of another IMEI 1; IMEI 2 == IMEI 1; edit keeping own IMEIs passes.
- Verify: CI green.
- Done when: a removed phone/Apple ID can be entered again and no IMEI is shared.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 13 — Keep history of removed customers and sellers (MS-041)
- Files: inspect: `TransactionsDataService.cs` (78-98 list, 101-113 details, 136-160 Apple ID factor), `HomeDataService.cs` (24-48), `MobileShop.Tests/Services/DataServices/Dal/HomeDataServiceTests.cs`; modify: both services, their tests; do not touch: `ReportsDataService.cs` (no person join), people lists and dropdowns, global filters.
- Symbols: new private `IQueryable<Transaction> HistoryTransactions()` in each service; `SelectListRowsAsync`, `GetDetailsAsync`, `GetAppleIdFactorPdfAsync`, `GetRecentTransactionsAsync`.
- Current -> Desired: removing a customer or seller hides their transactions (required navigation + query filter) -> history keeps them with their names.
- Change: `HistoryTransactions() => context.Transactions.IgnoreQueryFilters().AsNoTracking().Where(t => !t.IsDeleted && t.CancelledOn == null && !t.ProductNavigation.IsDeleted)`; use it with the existing selectors in the four queries (`Select(selector).ToListAsync()` / `FirstOrDefaultAsync`). `HomeDataService` gets `AppDbContext` in its constructor. Commit: `fix(transactions): keep history of removed people`.
- Depends on: Step 9 (CancelledOn).
- Edge cases: removed products stay hidden (owner-accepted); cancelled list (Step 10) keeps its own query; removed people still don't appear in pickers or people lists.
- Tests: soft-delete a customer -> list, details and recent cards still show the sale with the name.
- Verify: CI green.
- Done when: removing a person changes no history view.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 14 — Model names unique per category (MS-002)
- Files: inspect: `MobileShop.Models/Entities/Configuration/ModelConfiguration.cs`, `ProductsDataService.cs` (`CreateModelAsync`, `CreateAppleIdAsync` ~1406-1414); modify: configuration; create: migration `ModelNameUniquePerCategory`, tests; also modify: `MobileShop.Tests/Dal/EfStructures/MigrationChainTests.cs` (migration list); do not touch: services.
- Symbols: `ModelConfiguration.Configure`.
- Current -> Desired: index (ManufacturerId, Name) rejects "iPhone" in two categories with a 500 -> index (ManufacturerId, CategoryId, Name).
- Change: `builder.HasIndex(m => new { m.ManufacturerId, m.CategoryId, m.Name }).IsUnique().HasFilter("IsDeleted = 0");` and generate the migration. Commit: `fix(catalog): unique model names per category`.
- Depends on: Step 6 (migration workflow).
- Edge cases: the new index is looser, so existing data always satisfies it.
- Tests: SQLite test: same name in two categories saves; same name in one category still fails.
- Verify: CI green incl. `MigrationChainTests`.
- Done when: an Apple phone model "iPhone" no longer breaks Apple ID creation.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 15 — Case names follow their phones; one glass category set (MS-042, MS-012)
- Files: inspect: `ProductsDataService.cs` (`UpdateProductAsync` case branch ~1976 and `case "Case":` ~1948, bulk case ~2585-2620, glass resolve ~1373, ~1821, ~2430, `ResolveOrCreateDerivedModelAsync` ~2643), `Pages/Products/Edit.cshtml.cs` (~140-165), `BulkEdit.cshtml.cs` (~270-295); modify: those; do not touch: create flows.
- Symbols: `ResolveOrCreateDerivedModelAsync`, `GlassModelNaming.Build(names, " Case")`, `PopulateDropdownsAsync`.
- Current -> Desired: editing a case's phones keeps the old case name; create accepts Phone/Tablet/SmartWatch glass but edit accepts only Phone (and drops other fits) -> the case name is rebuilt; all three accept the same categories.
- Change:
  1. After `SynchronizeCaseModelFits` (single and bulk), build the name and set `ModelId`/`ModelNavigation` via `ResolveOrCreateDerivedModelAsync(manufacturerId, caseCategory.Id, name, cache)`, like glass.
  2. `private static readonly string[] GlassFitCategories = ["Phone", "Tablet", "SmartWatch"];` for Glass only, in create, edit and bulk resolution (message "Every compatible model must be a phone, tablet or watch model."). Case and Camera Lens Protector keep Phone only.
  3. Edit and BulkEdit load glass labels from those three categories so existing fits stay selected; other types stay Phone.
  Commit: `fix(products): rename cases and keep glass fits on edit`.
- Depends on: none.
- Edge cases: an unchanged phone set keeps the name.
- Tests: editing a case's phones renames it; editing the price of a glass with a tablet fit keeps the fit.
- Verify: CI green; stage check: all Stage 4 commits green.
- Done when: names match fits and no fit is lost by editing.
- Risk: MEDIUM
- Confidence: MEDIUM

# Stage 5 — Product edit corrections (MS-047, MS-014, MS-052, MS-053, MS-054)

## [ ] Step 16 — Show guarantee fields; bulk guarantee applies only filled fields (MS-052, MS-053)
- Files: inspect: `MobileShop.Web/Pages/Shared/_ProductEditForm.cshtml` (lines 60, 113, 166, 234), `_ProductBulkEditForm.cshtml` (guarantee card), `ProductsDataService.cs` (bulk guarantee ~2485-2501), `MobileShop.Tests/.../ProductsDataServiceTests.cs`; modify: all four; do not touch: create pages, single-edit service logic.
- Symbols: `BulkUpdateProductsAsync` guarantee block, `data-guarantee-block`.
- Current -> Desired: the edit page hides guarantee fields for phones, tablets, watches and laptops; bulk apply resets blank fields to defaults -> fields are visible; bulk apply changes only what was typed.
- Change:
  1. Remove `style="display:none"` from the four `data-guarantee-block` columns.
  2. In the `UpdateGuarantee` branch: set `Corporation` only if not blank, `ExpirationDate` only if it has a value, `Notes` only if not blank. A product without a guarantee gets defaults "Shop Warranty" and today + 1 year first.
  3. Bulk form hint under the guarantee heading: "Only filled fields are applied."
  Commit: `fix(products): show guarantee and keep unfilled bulk fields`.
- Depends on: none.
- Edge cases: "Clear guarantee" is unchanged.
- Tests: bulk apply of only an expiry keeps each corporation and notes; a product without guarantee gets defaults.
- Verify: CI green; manual: edit page of a phone shows the guarantee fields.
- Done when: both behaviours hold.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 17 — Make optional fields clearable and report duplicate identifiers (MS-014)
- Files: inspect: `ProductsDataService.cs` (`UpdateProductAsync` ~1686-2050, `CaptureEditableState`), `_ProductEditForm.cshtml` (color 9-16, part number 20-27, IMEI2 37-39, guarantee selects), `EditProductInputModel.cs`; modify: service, form, input model, tests; do not touch: bulk edit.
- Symbols: `UpdateProductAsync`, `EditProductInputModel.RemoveGuarantee` (new).
- Current -> Desired: blank color, part number, IMEI 2 and GPU keep the old value and a guarantee can't be removed; a duplicate barcode crashes -> blank clears; a checkbox removes the guarantee; duplicates show a field error.
- Change:
  1. When `colorAndGuaranteeEditable`: `product.ColorId = input.ColorId is > 0 ? input.ColorId : null;` (every color type renders the select).
  2. Phone: `IMEI2 = blank ? null : trimmed`; `PartNumberId = input.PartNumberId`.
  3. Laptop: blank `Gpu` sets `GpuId = null` (`GpuId` is nullable); CPU stays required.
  4. Add `bool RemoveGuarantee` and a "Remove guarantee" checkbox in each guarantee block; if set, `GuaranteeProfile = null` and skip the other guarantee fields.
  5. Before saving: `if (await products.CountAsync(p => p.Barcode == identifier && p.Id != product.Id) > 0)` return field error "Another product already uses this identifier." (IMEI duplicates are covered by Step 12.)
  Commit: `fix(products): clearable fields and duplicate errors`.
- Depends on: Step 12.
- Edge cases: `CaptureEditableState` must include the cleared fields so "No changes were made." stays correct.
- Tests: clear each field; remove guarantee; duplicate barcode returns a field error.
- Verify: CI green.
- Done when: every optional field can be emptied and no duplicate causes a 500.
- Risk: MEDIUM
- Confidence: MEDIUM

## [ ] Step 18 — Edit SIM support, Apple ID email, CPU/GPU and storage capacity (MS-014, MS-054)
- Files: inspect: `_ProductEditForm.cshtml` (CPU/GPU 202-208, Apple ID 259, storage 382-383), `Pages/Products/Edit.cshtml.cs` (`PopulateDropdownsAsync` ~126-140, input mapping), `EditProductInputModel.cs`, `UpdateProductAsync`; modify: those, tests; do not touch: create pages.
- Symbols: `SupportsDualSim`, `SupportsEsim` (`bool?`), `AppleIdEmail` (new, mapped from `AppleIdProfile.Email`), `StorageCapacityId`, `GetCpusAsync`, `GetGpusAsync`, `GetStorageCapacitiesAsync`.
- Current -> Desired: these can't be edited (capacity edits are silently ignored) -> all editable.
- Change:
  1. Phone: the stored flags are `bool?` (null = take it from the part number). Make `SupportsDualSim`/`SupportsEsim` `bool?` in the input model and state capture, prefill with the stored value (not `?? false`), and add a "From part number / Yes / No" select for each.
  2. Apple ID: add `string? AppleIdEmail` input (prefilled), required format; reject an email used by another live Apple ID.
  3. Laptop: `Cpu`/`Gpu` become `<select>` of names from `GetCpusAsync`/`GetGpusAsync` (GPU with "-- None --").
  4. Portable Storage: replace the `StorageCapacityLabel` text box with a `<select asp-for="Product.StorageCapacityId">` from `GetStorageCapacitiesAsync()`; remove the unused label property.
  Commit: `fix(web): edit SIM, email, CPU/GPU and capacity`.
- Depends on: Step 17.
- Edge cases: unchanged values save "No changes were made."; the lists include the current value.
- Tests: service tests for each field; page-model test that capacity options load.
- Verify: CI green; manual: change a drive's capacity and see it on details.
- Done when: the four fields persist.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 19 — Correct a product's model (MS-047)
- Files: inspect: `UpdateProductAsync` (model check ~1708), `Edit.cshtml.cs`, `_ProductEditForm.cshtml`; modify: those, tests; do not touch: glass/case/protector model derivation, Apple ID.
- Symbols: `EditProductInputModel.ModelId`, `GetModelsAsync(manufacturerId, categoryName)`.
- Current -> Desired: the model can never change -> phones, tablets, watches, laptops, cables, chargers, power banks, drives and headphones can pick another model of the same category.
- Change:
  1. Edit page: "Model" select bound to `Product.ModelId`, listing all models of the type's category (`type.Replace(" ", "")`) labelled "Manufacturer Model": loop `GetManufacturersAsync()` and call `GetModelsAsync(m.Id, category)`, as the glass labels do.
  2. Service: if `ModelId` differs, require an existing model of the same category (else field error) and set it; for a phone whose model changes, ignore the posted `PartNumberId` and clear it **before** the belongs-to-model check, which would otherwise reject the save. Keep rejecting changes for Glass, Case, Camera Lens Protector and Apple ID.
  3. Include `ModelId` in the captured state.
  Commit: `feat(products): correct a product's model`.
- Depends on: Step 17.
- Edge cases: a model of another category is rejected; manufacturer changes follow the model.
- Tests: change phone model (part number cleared); wrong category rejected; glass rejected.
- Verify: CI green; stage check: all Stage 5 commits green.
- Done when: a wrongly chosen model can be fixed.
- Risk: MEDIUM
- Confidence: HIGH

# Stage 6 — Factor: sale date, IMEI, guarantee and one note per factor (MS-049, MS-025, MS-022, MS-035, MS-007)

## [ ] Step 20 — Sale date, IMEI and guarantee on every factor line (MS-049, MS-022)
- Files: inspect: `MobileShop.Models/ViewModels/Web/TransactionFactorRowViewModel.cs`, `TransactionFactorViewModel.cs`, `TransactionFactorLineViewModel.cs`, `Extensions/ProductSpecExtensions.cs`, `TransactionsDataService.cs` (`WithSpecsAsync`/`IncludeProductGraph` ~520-600), `PDF/Configuration/QuestPdfGenerator.cs` (`RenderFactorTable` ~224-283); modify: those, tests; do not touch: Apple ID factor.
- Symbols: `TransactionFactorRowViewModel`, `TransactionFactorViewModel.Lines`, `ToSpecKey`, `WithSpecsAsync`.
- Current -> Desired: the only date is the print time; no IMEI or guarantee; items sold on different days merge; the spec key ignores power-bank ports and Apple IDs -> each line shows the sale date, IMEI(s), guarantee expiry and "کارکرده" for second-hand items.
- Change:
  1. Row: add optional `string? Imei = null, DateTime? GuaranteeUntil = null, bool IsSecondHand = false`; `WithSpecsAsync` fills them ("IMEI1 / IMEI2" when both).
  2. Lines: group key adds `Date.Date`, `GuaranteeUntil`, `IsSecondHand`; each line gets the date and all group IMEIs.
  3. Table: new "تاریخ" column (Jalali date); product cell: product text, then "IMEI: …" per IMEI, "گارانتی تا {Jalali date}", "کارکرده".
  4. `IncludeProductGraph`: also `ThenInclude` `PowerBankProfile.Ports` (not loaded today). `ToSpecKey`: add the port connector ids and the Apple ID profile id.
  Commit: `feat(pdf): sale date, IMEI and guarantee on factor lines`.
- Depends on: Step 9 (cancelled sales excluded from rows).
- Edge cases: items without IMEI/guarantee show nothing extra; long IMEI lists wrap inside the cell.
- Tests: lines split by date; IMEIs listed; factor PDF still generates.
- Verify: CI green; manual: print a phone sale and check date, IMEI and guarantee.
- Done when: an old sale reprints with its own date and IMEI.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 21 — Empty notes box on the factor (MS-049)
- Files: inspect: `QuestPdfGenerator.cs` (`RenderFactorContent` ~155-172); modify: it; do not touch: Apple ID factor (it already has توضیحات).
- Symbols: new `RenderFactorNotesBox`.
- Current -> Desired: no place to write notes -> one empty box titled "توضیحات" per factor, filled in by pen after printing (owner decision).
- Change: add a bordered box (title "توضیحات", minimum height 70 pt, empty, `PreventPageBreak`) after the summary and before the terms/signatures. No data, input or storage. Commit: `feat(pdf): empty notes box on the factor`.
- Depends on: none.
- Edge cases: a long factor moves the whole box to the next page.
- Tests: existing factor generation tests still pass.
- Verify: CI green; manual: the box prints once per factor.
- Done when: every sales/purchase factor has one empty notes box.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 22 — Shop details from the profile; wording and totals by direction (MS-025)
- Files: inspect: `QuestPdfGenerator.cs` (lines 14-16, 116-128, 186-205, 406-484), `QuestPdfGenerator.AppleIdFactor.cs`, `MobileShop.Web/appsettings.json` (`Pdf`), `ShopProfileDataService.cs` (`ApplyToPdfSettings`), `TransactionsDataService.GenerateListFactorPdfAsync` (~465-517); modify: generator, appsettings, service, tests; create: migration `FillShopProfileFactorDefaults`; also modify: `MobileShop.Tests/Dal/EfStructures/MigrationChainTests.cs` (migration list); do not touch: the terms wording.
- Symbols: `FactorShopName`, `FactorContactPhone`, `FactorShopAddress`, `RenderFactorTermsSection`, `RenderFactorContactLines`, `GenerateListFactorPdfAsync`.
- Current -> Desired: name, address, phone and Instagram are constants; buyer terms print on purchases; mixed selections add buys and sales -> shop fields come from Shop Profile, terms print only on sales, mixed selections are refused.
- Change:
  1. Use `_settings.ShopName/ShopAddress/ShopPhone/ShopInstagram` (kept in sync with the profile) instead of the constants and "@zonemobile.ir"; print Instagram as `"@" + value.TrimStart('@')`; skip a blank line; drop the header address (the footer shows it).
  2. Set `appsettings.json` `Pdf` to today's printed values and add a data-only migration that updates an existing profile: `Name` 'Mobile Shop' -> 'موبایل زون', empty `Address` -> the current constant address, empty `Instagram` -> 'zonemobile.ir'.
  3. Print the terms only when every row is a sale; print the "گوشی کاملا تست…" sentence only when a row has an IMEI.
  4. List factor: refuse selections that mix sales and purchases or more than one person ("Select transactions of one kind and one person.").
  Commit: `fix(pdf): shop details from the profile and factor wording`.
- Depends on: Step 20 (IMEI), Step 6 (migration workflow).
- Edge cases: an edited profile is never overwritten by the migration (it only replaces defaults/blanks).
- Tests: factor uses profile values; mixed selection fails; migration fills defaults only.
- Verify: CI green; manual: the printed header/footer look as before; change the address in Shop Profile and reprint.
- Done when: no shop detail is hard-coded.
- Risk: MEDIUM
- Confidence: MEDIUM

## [ ] Step 23 — One name for Apple ID sales (MS-035)
- Files: inspect: `TransactionsDataService.cs` (~107), `HomeDataService.cs` (recent cards), `ReportsDataService.cs` (sale projection), `ProductsDataService.cs` (`GetSecondHandRowsAsync` Apple ID rows), `MobileShop.Models/Settings/ShopLabels.cs`; modify: those, tests; do not touch: inventory lists (they show the buyer).
- Symbols: `ShopLabels.AppleIdProduct`.
- Current -> Desired: the same sale prints "AppleId" from the list and "Apple iPhone" from details -> "AppleId" everywhere a transaction or report names it.
- Change: in those projections use `…AppleIdProfile != null ? ShopLabels.AppleIdProduct : manufacturer + " " + model`. Commit: `fix: name Apple ID sales consistently`.
- Depends on: Steps 4, 13.
- Edge cases: other products unchanged.
- Tests: details, recent card and profit row of an Apple ID sale say "AppleId".
- Verify: CI green.
- Done when: one name appears in all four places.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 24 — Second-hand extras keep device specs (MS-007)
- Files: inspect: `TransactionsDataService.GetProductExtras` (~580-610); modify: it, tests; do not touch: factor code.
- Symbols: `GetProductExtras`.
- Current -> Desired: in the (unused) invoice path a second-hand laptop or tablet returns only second-hand lines -> second-hand lines are added to the device lines.
- Change: build a list: add `SecondHandProfile.GetInvoiceExtras()` if present, then the type's extras (remove the early `SecondHandProfile` return). Commit: `fix(invoice): keep specs for second-hand items`.
- Depends on: none.
- Edge cases: phones and Apple IDs also get second-hand lines.
- Tests: second-hand laptop extras include CPU and second-hand lines.
- Verify: CI green; stage check: all Stage 6 commits green.
- Done when: no extras are lost.
- Risk: LOW
- Confidence: HIGH

# Stage 7 — Sale and purchase rules (MS-024, MS-044, MS-056)

## [ ] Step 25 — Validate the buyer and tidy the sale flow (MS-024)
- Files: inspect: `TransactionsDataService.cs` (`GetCustomersAsync` ~170-180, `RecordSellAsync` ~319-395, list factor ~465-517), `DataServices/Shared/ShopPartyResolver.cs`, `PeopleDataService.SearchCustomersAsync`, `Pages/Transactions/Sell.cshtml.cs`, `Index.cshtml.cs` (~84); modify: those (not the resolver), tests; do not touch: price rules.
- Symbols: `ShopPartyResolver.ResolveAsync` (`ShopParty.CustomerId`), `RecordSellAsync`, `OnPostAsync`, direction filter.
- Current -> Desired: any `CustomerId` is accepted (unknown = 500, the shop can buy), a sale page reload re-posts, unknown `direction` values pass, selected ids outside `take` are "missing" -> buyer checked, shop excluded, redirect after sale, `direction` whitelisted, factor loads the selected ids.
- Change:
  1. `RecordSellAsync`: the customer must exist and not equal the shop's `CustomerId` (field error on `CustomerId`).
  2. Exclude the shop customer from `GetCustomersAsync` and `SearchCustomersAsync`.
  3. Sell page: after success always set `SuccessMessage` and `RedirectToPage()`.
  4. List page: accept only `sell`, `buy`, `all`, `cancelled`; anything else = `sell`.
  5. List factor: when ids are selected, load exactly those ids (no `take`).
  Commit: `fix(sales): validate buyer and sale flow`.
- Depends on: Step 10.
- Edge cases: a removed customer is rejected; the empty selection keeps the current message.
- Tests: unknown/shop customer rejected; redirect on success; unknown direction; factor with ids beyond `take`.
- Verify: CI green.
- Done when: each listed case behaves as described.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 26 — Keep the chosen person visible after errors (MS-024)
- Files: inspect: `Pages/Shared/_PersonPicker.cshtml`, `wwwroot/js/person-picker.js` (selection ~35-42, clear ~119); modify: both; do not touch: product picker.
- Symbols: hidden `data-person-value`, search input.
- Current -> Desired: after a validation error the name box is empty although the id is still set -> the name is shown again.
- Change: add `<input type="hidden" name="PickerLabel" data-person-label>`; the script writes it on selection and clears it when it clears the value; the partial fills the search box from `Context.Request.Form["PickerLabel"]` when the request has a form and the id is not 0. Commit: `fix(web): keep the chosen person after errors`.
- Depends on: none.
- Edge cases: GET requests (no form) stay empty; the successful redirect clears it.
- Tests: none for JS; page renders unchanged on GET.
- Verify: CI green; manual: choose a customer, submit a bad price, the name remains.
- Done when: the box always matches the hidden id.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 27 — Optional purchase date; no sale before purchase (MS-056, MS-044)
- Files: inspect: the 13 `Create<Product>InputModel.cs` files, `ProductsDataService.cs` (purchase creation at ~1242, ~1336, ~1440, ~1616, ~1661, ~2944, ~2967), `Pages/Shared/_ProductSellerPicker.cshtml`, `TransactionsDataService.RecordSellAsync`; modify: those, tests; do not touch: `CreateCustomer/Seller` models.
- Symbols: new `DateTime? PurchaseDate`, new private `ResolvePurchaseDate`.
- Current -> Desired: every purchase is dated now; a sale may predate its purchase -> an optional Jalali purchase date on every create form; a sale dated before the purchase is refused.
- Change:
  1. Add `DateTime? PurchaseDate` to the 13 input models.
  2. `_ProductSellerPicker.cshtml`: add `<input name="Input.PurchaseDate" data-jalali-date>` labelled "Purchase date (optional)".
  3. All purchase creations use `input.PurchaseDate?.Date ?? DateTime.Now`; a future date is a field error.
  4. `RecordSellAsync`: if the sale date (date only) is before the latest purchase date (date only), field error on `Date`.
  Commit: `feat(products): purchase date and sale-date check`.
- Depends on: none.
- Edge cases: same-day sale allowed; blank date keeps current behaviour.
- Tests: chosen date stored; future refused; sale before purchase refused.
- Verify: CI green; stage check: all Stage 7 commits green.
- Done when: purchases can be back-dated and order is enforced.
- Risk: MEDIUM
- Confidence: HIGH

# Stage 8 — People: notes, shop record and reuse (MS-051, MS-020, MS-030, MS-058)

## [ ] Step 28 — Show and edit person notes (MS-051)
- Files: inspect: `MobileShop.Models/ViewModels/Web/CustomerDetailsViewModel.cs`, `SellerDetailsViewModel.cs`, `PeopleDataService.cs` (details 57-108, updates 181-260), `Pages/People/CustomerDetails.cshtml`, `SellerDetails.cshtml`, `EditCustomer.cshtml(.cs)`, `EditSeller.cshtml(.cs)`; modify: those, tests; do not touch: create pages.
- Symbols: `Person.Notes`, both details view models, `UpdateCustomerAsync`, `UpdateSellerAsync`.
- Current -> Desired: notes are saved once, never shown, and edits discard them -> shown on details, prefilled and saved on edit.
- Change: add `string? Notes` to both view models and projections; show it on details; prefill `Input.Notes`; updates set `Notes` (blank = null). Commit: `fix(people): show and save notes`.
- Depends on: none.
- Edge cases: add the new view-model fields as `init` properties (the records are positional); long notes wrap; blank clears.
- Tests: details returns notes; update changes and clears them.
- Verify: CI green.
- Done when: notes survive an edit and are visible.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 29 — Protect the shop record, keep name parts, allow no-change saves (MS-020, MS-030)
- Files: inspect: `PeopleDataService.cs` (181-260, 296-350), `ShopLabels.cs`, both details view models, edit page models; modify: service, view models, edit page models, tests; do not touch: delete guards.
- Symbols: `ShopLabels.ZoneMobile`, `UpdateCustomerAsync`, `UpdateSellerAsync`, `CreateCustomerAsync`, `CreateSellerAsync`.
- Current -> Desired: the shop can be renamed (breaking every sale) or duplicated; unchanged saves report failure; edit splits names on the first space -> shop name is locked and reserved; no-change save succeeds; edit uses stored first/last names.
- Change:
  1. Update: if the person is the shop and the new full name differs, fail "Zone Mobile's name cannot be changed."
  2. Create: reject the name "Zone Mobile" (ignore case).
  3. Update: if no value differs, return success without saving.
  4. View models carry `FirstName`/`LastName`; edit pages use them instead of splitting `Name`.
  Commit: `fix(people): protect the shop record and name fields`.
- Depends on: Step 28.
- Edge cases: add the new view-model fields as `init` properties (the records are positional); the shop's phone can still change.
- Tests: rename shop fails; reserved name fails; no-change save succeeds; two-word first name round-trips.
- Verify: CI green.
- Done when: each case holds.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 30 — Reuse an existing person (MS-058)
- Files: inspect: `PeopleDataService.cs` (constructor, create methods), `CustomerConfiguration.cs`/`SellerConfiguration.cs` (one-to-one `PersonId`), `ShopPartyResolver.cs`; modify: `PeopleDataService.cs` (add `AppDbContext`), its tests, and the page tests that construct it (`MobileShop.Tests/Web/Pages/People/CustomersModelTests.cs`, `DetailsAndCreateModelTests.cs`, `SellersModelTests.cs`); do not touch: schema, pages.
- Symbols: `CreateCustomerAsync`, `CreateSellerAsync`, `Person`.
- Current -> Desired: every new customer/seller is a new person -> a person with the same first name, last name and phone is reused.
- Change: before creating, find that person with `context.People.IgnoreQueryFilters()` (trimmed, case-insensitive names, same phone). If found: if they already have the role and it is live, fail "This person is already registered."; if the role row was deleted, restore and update it (`PersonId` is unique, so never insert a second); else attach the new role to the existing person (keep their person notes unless the form has new ones). Undelete the person if needed. Commit: `feat(people): reuse an existing person`.
- Depends on: Step 29.
- Edge cases: same phone but different name creates a new person; the shop name is already reserved; quick-create in the picker gets the existing id.
- Tests: seller becomes customer (one person); duplicate customer refused; deleted customer restored.
- Verify: CI green; stage check: all Stage 8 commits green.
- Done when: one human has one person record.
- Risk: MEDIUM
- Confidence: MEDIUM

# Stage 9 — Input, localization and validation (MS-029, MS-010, MS-011, MS-013, MS-015, MS-034)

## [ ] Step 31 — Accept Persian digits and match ی/ي (MS-029)
- Files: inspect: `wwwroot/js/site.js` (5-25), `jalali-datepicker.js` (20, 478), `MobileShop.Models/Extensions/JalaliDateExtensions.cs` (18-25, 60-150), `PeopleDataService.cs` (search 140-180), `ProductsDataService.cs` (token match ~490), `TransactionsDataService.SearchSelectableProductsAsync` (~280-320, the Sell picker); modify: `site.js`, `JalaliDateExtensions.cs`, the three data services; create: `MobileShop.Models/Extensions/TextNormalizationExtensions.cs`, tests; do not touch: stored data.
- Symbols: `NormalizeDigitsAndLetters(this string)` (new), `TryParseJalali`, `LooksLikeJalaliDate`, `SearchCustomersAsync`, `SearchSellersAsync`, `SearchSelectableProductsAsync`, inventory token match.
- Current -> Desired: money fields delete Persian digits, dates reject them (server throws on them), search misses ي/ی -> digits are converted as typed and on the server; search matches both letter forms.
- Change:
  1. C#: map ۰-۹ and ٠-٩ to 0-9, ي -> ی, ك -> ک.
  2. Jalali parsing normalizes first.
  3. People search: load the rows and filter in memory on normalized text (small lists). Product token match and the Sell picker matcher normalize both sides.
  4. `site.js`: a capture-phase `input` listener on text/search/tel inputs converts the same characters, keeping the caret, before money formatting runs. Skip `type="password"` inputs and inputs whose name contains `Password` or `SecurityAnswer` (Apple ID credentials are text inputs).
  Commit: `fix: accept Persian digits and letter variants`.
- Depends on: none.
- Edge cases: passwords and security answers are never converted; textareas are unchanged.
- Tests: Persian-digit Jalali date parses; search "علي" finds "علی"; product search with Persian IMEI digits.
- Verify: CI green; manual: type a price and date on a Persian keyboard.
- Done when: all three work.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 32 — Fix the product list filters (MS-010)
- Files: inspect: `Pages/Products/Index.cshtml.cs` (120-140, 253-271), `ProductListItemViewModel.cs`, `ProductsDataService.GetInventoryRowsAsync`; modify: those, tests; do not touch: sorting.
- Symbols: `GetCategoryName`, `ManufacturerId`/`ModelId` filtering.
- Current -> Desired: empty model lists (spaces in names), wrong lists for glass and Apple ID, substring matching hides Apple IDs -> real category names and id matching.
- Change: return `SmartWatch`, `PowerBank`, `PortableStorage`, `Glass`, `AppleId`, `CameraLensProtector`; `ProductListItemViewModel` already has `ManufacturerId`/`ModelId`, but only the phone, Apple ID and generic projections in `GetInventoryRowsAsync` set them: set both in every projection (~569-587 too), then filter by id. Commit: `fix(products): filter by category and model id`.
- Depends on: none.
- Edge cases: "All types" shows phone models (current behaviour).
- Tests: each type's model list; filtering a tablet by manufacturer and model; filtering Apple IDs by manufacturer.
- Verify: CI green.
- Done when: every type's filters work.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 33 — Limit batch size and close creation gaps (MS-011, MS-015)
- Files: inspect: the 8 batch `Create*InputModel.cs`, `CreateTablet/SmartWatch/LaptopInputModel.cs`, their pages, `ProductsDataService.cs` (device creation, guarantee check ~1541, ~2944-2970), `CreateCableInputModel.cs`; modify: those, tests; do not touch: phone/headphone colour.
- Symbols: `Count`, `ColorId` (new on device models), guarantee-year check, `Length`.
- Current -> Desired: any count, no colour for tablet/watch/laptop, unchecked CPU/GPU ids and guarantee years, cable length 0 -> limits and checks.
- Change: `[Range(1, 500)]` on `Count` (assumption: 500 per batch is enough) and the same check in the service; add an optional colour select to the three device pages and set `Product.ColorId`; reject unknown CPU/GPU ids; apply the 2000-2100 guarantee check to every create; cable length `[Range(0.1, 100)]`. Commit: `fix(products): limit batches and validate creation`.
- Depends on: none.
- Edge cases: empty colour stays null.
- Tests: count 501 fails; colour saved; bad CPU id fails; year 1999 fails; length 0 fails.
- Verify: CI green.
- Done when: every gap rejects bad input.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 34 — Show notes for every type and guard detail lookups (MS-013)
- Files: inspect: `ProductsDataService.GetDetailsAsync` (~685-870), `Pages/Products/Details.cshtml`, `Pages/Index.cshtml.cs` (~155-230); modify: those, tests; do not touch: price fields.
- Symbols: detail projections, dashboard "Phone" rows.
- Current -> Desired: phone notes never shown; five types lack a notes row on details; a wrong `type` can error -> notes everywhere; mismatches return 404.
- Change: load phone notes; add a Notes row for Cable, Charger, Power Bank, Portable Storage and Case (and Phone); add `product.<Type>Profile != null` to every branch's predicate; add Notes to the dashboard phone rows. Commit: `fix(products): show notes and guard details`.
- Depends on: Step 23.
- Edge cases: empty notes show "N/A".
- Tests: phone notes on details; tablet type on a phone returns null.
- Verify: CI green.
- Done when: every type shows its notes.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 35 — Case-insensitive lookups, no orphan rows, friendlier duplicates (MS-034)
- Files: inspect: `ProductsDataService.cs` (`CreateManufacturerAsync` ~990, `CreateColorAsync` ~1054, `CreateCasesAsync` ~1599, `CreateAppleIdAsync` ~1387-1420, `CreatePhoneAsync` save), `CreateCustomerInputModel.cs`, `CreateAppleIdInputModel.cs`; modify: those, tests; do not touch: `TryResolvePurchasePrices` (negative values can't come from the pages).
- Symbols: the named methods.
- Current -> Desired: "apple" and "Apple" both allowed; a failed Apple ID create leaves a manufacturer/model; a concurrent IMEI save crashes; unbounded fields -> case-insensitive checks, one save, a field error, bounded input.
- Change: compare names with `OrdinalIgnoreCase`; in Apple ID creation, look up case-insensitively and add missing lookups in the same save as the product; catch `DbUpdateException` when saving a phone and return the IMEI field error; `NationalId` `[RegularExpression("^[0-9]{10}$")]`, `Email` `[StringLength(256)]`. Commit: `fix(catalog): dedupe lookups and validate input`.
- Depends on: Step 31 (digits), Step 12.
- Edge cases: the shop's placeholder national id still passes; the rule also applies on edit, so an old non-matching record must be corrected on its next edit.
- Tests: duplicate case variants refused; failed Apple ID leaves no lookup rows.
- Verify: CI green; stage check: all Stage 9 commits green.
- Done when: each case holds.
- Risk: MEDIUM
- Confidence: MEDIUM

# Stage 10 — Data safety, installer and hardening (MS-057, MS-033, MS-038, MS-016, MS-059, MS-008, MS-028, MS-021, MS-009)

## [ ] Step 36 — Safer installer: keep data on rollback, verify downloads (MS-057, MS-033)
- Files: inspect: `MobileShop.Scripts/Bash/install.sh` (stdin self-update ~1445-1462, `restore_backup_file` ~1511-1521, archive checks ~1690-1706, upgrade launcher ~1846-1877, `cmd_rollback` 1983-2036, adopt ~2130-2145), `MobileShop.Scripts/tests/test-install.sh` (T8), `.github/workflows/dotnet.yml`; modify: `install.sh`, `test-install.sh`; do not touch: PowerShell scripts.
- Symbols: `cmd_rollback`, `restore_backup_file`, `lookup_checksum`, launcher install.
- Current -> Desired: rollback overwrites the live database; a missing checksum entry skips verification; `--archive` installs unverified; `-journal` is ignored; rollback keeps the new launcher -> the live database is saved first, verification is required, journals handled, launcher restored.
- Change:
  1. Rollback, after stopping the service and before restoring: run the current version's `--backup-database`; if that fails, copy `MobileShop.db` (and `-wal`/`-journal`) to `pre-rollback-<UTC>.db`; print the path; abort if both fail. Do not assign it to `INST_LAST_BACKUP`, so rollback still restores the pre-upgrade backup.
  2. Downloaded `install.sh`: die when the checksums file or its entry is missing.
  3. `--archive` without `--sha256` or a listed checksum dies unless `--allow-unverified` is given (add it to usage).
  4. Restore removes `-journal` too; adopt refuses a non-empty `-journal`.
  5. Keep `launcher.prev` before replacing the launcher; rollback restores it.
  Commit: `fix(installer): protect data and verify downloads`.
- Depends on: none.
- Edge cases: `shellcheck` must stay clean; no launcher copy (first install) is fine.
- Tests: extend T8 to assert the pre-rollback copy exists; add an unverified-archive case.
- Verify: CI green (shellcheck + `test-install.sh`); release smoke unchanged.
- Done when: rollback never loses the newer database.
- Risk: HIGH
- Confidence: MEDIUM

## [ ] Step 37 — Refuse the lossy down-migration; compare constraints at startup (MS-038, MS-016)
- Files: inspect: `MobileShop.Dal/Migrations/20261216185328_MakeProductAndBuyPricesNullable.cs`, `MobileShop.Dal/Initialization/DatabaseMigrator.cs` (~253-315), their tests; modify: both, tests; do not touch: `Up` methods.
- Symbols: `Down`, schema fingerprint query.
- Current -> Desired: `Down` turns unpriced values into 0; the fingerprint ignores foreign keys and index columns/uniqueness -> `Down` refuses when NULL prices exist; fingerprint includes them.
- Change: first statement of `Down`: `migrationBuilder.Sql("CREATE TEMP TABLE _down_guard(x INTEGER CHECK (x = 0)); INSERT INTO _down_guard SELECT COUNT(*) FROM Products WHERE Price IS NULL; INSERT INTO _down_guard SELECT COUNT(*) FROM Transactions WHERE FinishedPrice IS NULL; DROP TABLE _down_guard;");` then keep the existing operations. Add `pragma_foreign_key_list`, `pragma_index_list` (unique flag) and `pragma_index_info` to the fingerprint. Commit: `fix(db): safer down-migration and schema check`.
- Depends on: Steps 6, 9, 11, 14, 22 (fingerprint must accept their schema).
- Edge cases: a freshly migrated database and an upgraded one must produce equal fingerprints (test both); if they differ only in index order, sort.
- Tests: `Down` with NULL prices throws; fingerprint detects a dropped unique index.
- Verify: CI green incl. `DatabaseMigratorTests`.
- Done when: both gaps are closed.
- Risk: MEDIUM
- Confidence: LOW

## [ ] Step 38 — Production error page, no-store and quieter logs (MS-008, MS-028)
- Files: inspect: `MobileShop.Web/Extensions/WebApplicationBuilderExtensions.cs` (~20-25, 114-140), `Pages/Error.cshtml(.cs)`, `appsettings.json`; modify: those, tests; do not touch: authentication rules otherwise.
- Symbols: `ConfigureApp`, `AllowAnonymousToPage`, `Logging:LogLevel:Default`, `AllowedHosts`.
- Current -> Desired: blank 500 pages, credential pages cacheable, Debug logs, any host header -> friendly error page, no-store on credential pages, Information logs, localhost hosts only.
- Change: outside Development use `app.UseExceptionHandler("/Error")` and allow anonymous `/Error`; add `Cache-Control: no-store` for Apple ID details and factor downloads and `/Account/*`; set log default `Information` and `AllowedHosts` `localhost;127.0.0.1;[::1]`. Commit: `fix(web): error page, no-store and config`.
- Depends on: none.
- Edge cases: the installer health check uses 127.0.0.1 or localhost, still allowed.
- Tests: error page renders anonymously; headers present on those responses.
- Verify: CI green incl. release smoke scripts' host usage.
- Done when: each item holds.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 39 — Dev seeding cleanup and stale smoke script (MS-021, MS-009)
- Files: inspect: `MobileShop.Dal/Initialization/SampleDataInitializer.cs` (`ClearData`), `EfStructures/AppDbContext.cs`, `.github/scripts/production-smoke.sh`; modify: initializer, tests; delete: `production-smoke.sh`; do not touch: the other smoke scripts.
- Symbols: `ClearData`.
- Current -> Desired: cleanup leaves some tables and id counters; an unused, outdated smoke script remains -> all tables cleared; script removed.
- Change: add `ClearSet` for `AppleInfo`, `PowerBankPort`, `Connector`, `Cpu`, `Gpu`, `ShopProfile` in dependency order and `DELETE FROM sqlite_sequence` for them; delete the script (no workflow calls it). Commit: `chore: fix dev cleanup and drop stale smoke script`.
- Depends on: none.
- Edge cases: development only.
- Tests: re-seed twice gives the same row counts.
- Verify: CI green; stage check: all Stage 10 commits green.
- Done when: both done.
- Risk: LOW
- Confidence: HIGH

**MS-059 (no step):** not planned. A real stale-edit check needs a new token on every save and a version field round-tripped through every edit form; with one operator the risk is small, and the double-sale race is closed by Step 11. Revisit if several people edit at once.

# Stage 11 — Cleanup and polish (MS-003, MS-017, MS-019, MS-023, MS-026, MS-031, MS-032, MS-036, MS-037, MS-039)

## [ ] Step 40 — Name money as Toman and cap it (MS-003)
- Files: inspect: `MobileShop.Models/Extensions/MoneyExtensions.cs`, `Settings/MoneyLimit.cs`, `README.md` (~170), `.agents/project.md` (line 19), every file found by `ToIrr|MaxRials` (about 50); modify: those; do not touch: migration names, stored values.
- Symbols: `ToIrr`, `ToIrrOrPlaceholder`, `MoneyLimits.MaxRials`.
- Current -> Desired: Toman values carry Rial names; the limit is `long.MaxValue` (sums can wrap) -> Toman names and a 1,000,000,000,000 limit.
- Change: rename `ToIrr` -> `ToToman` (merge with the existing `ToToman`), `ToIrrOrPlaceholder` -> `ToTomanOrPlaceholder`, `MaxRials` -> `MaxToman = 1_000_000_000_000`; fix the docs and `project.md`'s money line. Commit: `refactor: name money in Toman`.
- Depends on: all earlier stages (avoids merge churn).
- Edge cases: tests that send `long.MaxValue` amounts must use the new limit.
- Tests: update the affected tests; add one over-limit rejection.
- Verify: CI green; `grep -rn "Irr\|Rial" src --include=*.cs --include=*.cshtml` shows only migration history.
- Done when: no Rial naming is left outside migrations.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 41 — Filter the port index and soft-delete only the flag (MS-017)
- Files: inspect: `PowerBankPortConfiguration.cs`, `MobileShop.Dal/Repo/BaseRepo.cs` (69-74, 170-175); modify: both, tests; create: migration `FilterPowerBankPortIndex`; also modify: `MobileShop.Tests/Dal/EfStructures/MigrationChainTests.cs` (migration list).
- Symbols: `PowerBankPortConfiguration.Configure`, `BaseRepo.Delete`/`DeleteAsync`.
- Current -> Desired: soft-deleted ports still block the unique index; deleting marks the whole loaded graph modified -> filtered index; only `IsDeleted` marked.
- Change: add `.HasFilter("IsDeleted = 0")`; in `Delete`/`DeleteAsync` set `IsDeleted` and mark only that property (`Context.Entry(entity).Property(x => x.IsDeleted).IsModified = true` after attaching if needed). Commit: `fix(db): filtered port index and narrow soft delete`.
- Depends on: Step 6 (migration workflow).
- Edge cases: untracked entities are attached first.
- Tests: re-add a port number after soft delete; deleting with includes updates one row.
- Verify: CI green.
- Done when: both hold.
- Risk: MEDIUM
- Confidence: MEDIUM

## [ ] Step 42 — Account service tidy-up (MS-023)
- Files: inspect: `AccountDataService.cs`, `IAccountDataService.cs`, API stub; modify: those, tests.
- Symbols: `ValidateCredentialsAsync`, `ChangeCredentialsAsync`, `GetAdminUsernameAsync`.
- Current -> Desired: username not trimmed at login, password length only checked in the page, raw usernames logged, an unused method -> trimmed, checked in the service, CR/LF stripped, method removed.
- Change: exactly the four items; minimum length equals the page's current rule. Commit: `fix(account): trim, validate and sanitize`.
- Depends on: none.
- Edge cases: existing passwords are unaffected.
- Tests: login with spaces around the name; short password refused by the service.
- Verify: CI green.
- Done when: all four done.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 43 — Delete the unused quick-create modal (MS-026)
- Files: delete: `Pages/Shared/ProductCreateRegistry.cs`, the 11 `Pages/Shared/_ProductCreate*Form.cshtml`, `wwwroot/js/product-create-modal.js`; modify: `wwwroot/js/product-picker.js` (remove the `product-created` listener ~184); do not touch: `_ProductCreateSuccess.cshtml`, `_ProductSellerPicker.cshtml`.
- Symbols: `ProductCreateRegistry`, `product-created`.
- Current -> Desired: dead code -> removed.
- Change: delete; search for leftover references. Commit: `chore(web): remove the unused quick-create modal`.
- Depends on: none.
- Edge cases: the partials with similar names stay.
- Tests: none.
- Verify: CI green (build proves no references remain).
- Done when: files gone.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 44 — UI text fixes (MS-031)
- Files: inspect/modify: `Pages/Products/Details.cshtml.cs` (~24-28), `Pages/Index.cshtml` (~160), `Index.cshtml.cs` (~185), `Pages/Products/Index.cshtml.cs` (~153-163), `ProductsDataService.SoftDeleteProductsAsync`; tests.
- Symbols: `SuccessMessage`, `ErrorMessage` (new TempData), `ToGroupedDigits`.
- Current -> Desired: failures shown as success, "Toman … Toman", cable length without "m", delete count guessed -> correct.
- Change: add an `ErrorMessage` alert for failures; use `ToGroupedDigits()` after the "(Toman)" label; append " m"; put the deleted count in the `ServiceResult.Message` returned by `SoftDeleteProductsAsync` and show that message (no signature change). Commit: `fix(web): messages and units`.
- Depends on: Step 40.
- Edge cases: deleting nothing shows the error.
- Tests: page-model tests for both messages.
- Verify: CI green.
- Done when: all four fixed.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 45 — JavaScript edge cases (MS-032)
- Files: inspect/modify: `wwwroot/js/profit-loss-chart.js` (60, 158), `create-product-pricing.js`, `create-glass-fits.js` (122, 250), `person-picker.js` (~172), `jalali-datepicker.js` (~201), `combobox.js` (18, 184-189); do not touch: `site.js`.
- Symbols: the lines named in the audit item.
- Current -> Desired: debug logs, no explanation when profit fields blank on a loss, floating-point floor, JSON parse errors on error pages with `alert`, unclamped year, unescaped selector, Home/End on disabled options -> fixed.
- Change: remove `console.log`; keep the profit fields blank on a loss (the server rejects negative profit) but show "Below the paid price" under them; floor on integer math; check `response.ok` before `json()` and show the existing inline error; clamp years to the picker range; `CSS.escape`; skip disabled options. Commit: `fix(web): client edge cases`.
- Depends on: Step 2.
- Edge cases: Create mode pricing rules stay the same.
- Tests: none (no JS runner).
- Verify: CI green; manual spot check of each.
- Done when: each item handled.
- Risk: MEDIUM
- Confidence: MEDIUM

## [ ] Step 46 — Cheap performance fixes (MS-036)
- Files: inspect/modify: `Pages/Reports/ProfitLoss.cshtml.cs` (~209-213), `HomeDataService.cs` (recent transactions); tests.
- Symbols: `LoadAsync`, `GetRecentTransactionsAsync`.
- Current -> Desired: the report runs twice; recent cards load every transaction -> total from the rows; take 20 in the query.
- Change: `TotalProfit = Rows.Sum(r => r.Profit)`; order and `Take(20)` in the database query. Commit: `perf: avoid repeated and unbounded loads`.
- Depends on: Steps 4, 13.
- Edge cases: order stays newest first.
- Tests: existing tests pass.
- Verify: CI green. Larger paging work is out of scope until data grows.
- Done when: both done.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 47 — Small structure fixes (MS-037)
- Files: inspect/modify: move `MobileShop.Services/Logging/Settings/DistributionCalculator.cs` (it also declares `DistributionRow`) to `MobileShop.Services/Reports/`; add `global using MobileShop.Services.Reports;` to the `GlobalUsings.cs` of `MobileShop.Services`, `MobileShop.Web` and `MobileShop.Tests`; `Logging/Configuration/LoggingsConfiguration.cs`; do not touch: the `Logging.Settings` usings (`AppLoggingSettings` stays there).
- Symbols: `DistributionCalculator` namespace, Serilog registration.
- Current -> Desired: calculator lives under logging; the logger is never flushed -> moved; host-managed Serilog.
- Change: move the file and namespace to `MobileShop.Services.Reports`; change `builder.Logging.AddSerilog(logger)` to `builder.Logging.AddSerilog(logger, dispose: true)` (line 44). Keep the suppressed migration warning. Commit: `refactor: move calculator and dispose logger`.
- Depends on: Step 7.
- Edge cases: log output unchanged.
- Tests: existing tests pass.
- Verify: CI green.
- Done when: both done.
- Risk: LOW
- Confidence: MEDIUM

## [ ] Step 48 — Login casing and URL encoding (MS-039)
- Files: inspect/modify: `IAccountDataService.cs`, `AccountDataService.cs`, `DataServices/Api/ApiAccountDataService.cs`, `Pages/Account/Login.cshtml.cs` (~38), `MobileShop.Tests/Services/DataServices/Dal/AccountDataServiceTests.cs`, `Pages/Products/CreatePhone.cshtml` (~388, ~411).
- Symbols: `ValidateCredentialsAsync`, the cookie claims, the fetch query strings.
- Current -> Desired: claims keep the typed casing; ids are put in URLs raw -> stored username in claims; `encodeURIComponent`.
- Change: `ValidateCredentialsAsync` returns `Task<string?>` (the stored username, or null when invalid); the Login page uses it for the claims; wrap both ids in `encodeURIComponent`. Commit: `fix(web): canonical username and encoded ids`.
- Depends on: Step 42.
- Edge cases: none.
- Tests: login claim uses stored casing.
- Verify: CI green; stage check: all Stage 11 commits green.
- Done when: both done.
- Risk: LOW
- Confidence: HIGH

**MS-019 (no step):** no change; the settings assignments are atomic strings and there is one operator.

# Stage 12 — Device RAM and internal storage, optional (MS-045)

## [ ] Step 49 — Make RAM and storage optional in the model (MS-045)
- Files: inspect: `MobileShop.Models/Entities/DeviceSpec.cs`, `Configuration/DeviceSpecConfiguration.cs`, `Extensions/ProductSpecExtensions.cs` (~39-70), `MobileShop.Dal/Initialization/SampleDataInitializer.cs`; modify: entity, extensions; create: migration `MakeDeviceSpecOptional`, tests; also modify: `MobileShop.Tests/Dal/EfStructures/MigrationChainTests.cs` (migration list); do not touch: `ChargeSpeed`, sample data.
- Symbols: `DeviceSpec.Ram`, `DeviceSpec.StorageCapacityId`, `StorageCapacityNavigation`, `DeviceSpecSegments`, `ToSpecLabel`.
- Current -> Desired: both values are required -> both may be empty.
- Change: `int? Ram` (keep `[Range]`), `int? StorageCapacityId`, `StorageCapacity? StorageCapacityNavigation`; adjust the spec key/label to skip nulls; generate the migration (see Step 6). Commit: `feat(products): optional RAM and storage`.
- Depends on: Step 6.
- Edge cases: existing rows keep their values; SQLite rebuilds the table.
- Tests: a spec with null values saves and labels without storage.
- Verify: CI green incl. `MigrationChainTests` (new id added).
- Done when: null RAM and storage are valid.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 50 — Enter RAM and storage when creating and editing devices (MS-045)
- Files: inspect: `CreatePhoneInputModel.cs`, `CreateTabletInputModel.cs`, `CreateSmartWatchInputModel.cs`, `CreateLaptopInputModel.cs`, their `Pages/Products/Create*.cshtml`, `ProductsDataService.cs` (`CreatePhoneAsync`, `CreateDeviceAsync` ~2951, `CreateStorageCapacityAsync` ~1068, `UpdateProductAsync` includes ~20-70), `EditProductInputModel.cs`, `Edit.cshtml.cs`, `_ProductEditForm.cshtml` (phone, tablet, watch, laptop sections); modify: those, tests; do not touch: portable storage, AppleInfo.
- Symbols: new `int? RamGb`, `int? StorageGb`; `DeviceSpec`; `CreateStorageCapacityAsync`.
- Current -> Desired: never captured -> two optional number fields, "RAM (GB)" and "Internal storage (GB)", on create and edit for the four device types.
- Change:
  1. Inputs: `[Range(1, 1024)] int? RamGb`, `[Range(1, 8192)] int? StorageGb` on the four create models and the edit model.
  2. Creation: resolve `StorageGb` to a capacity with `CreateStorageCapacityAsync` **before** adding the product (it saves immediately); add a `DeviceSpec` only if either value is set.
  3. Edit: include `DeviceSpecProfile.StorageCapacityNavigation` in the tracked query; update the existing row (set nulls, don't delete it) or add one; add both values to the captured state.
  Commit: `feat(products): capture RAM and storage`.
- Depends on: Steps 17 and 49.
- Edge cases: both empty -> no row on create; clearing both keeps an empty row; "No changes were made." stays correct.
- Tests: create with and without values; edit sets, changes and clears them.
- Verify: CI green; manual: create a phone with 8/256 and edit it.
- Done when: values round-trip.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 51 — Show RAM and storage on details (MS-045)
- Files: inspect: `ProductsDataService.GetDetailsAsync` (device branches), `ProductDetailsViewModel.cs`, `Pages/Products/Details.cshtml`, `Pages/Index.cshtml.cs` (dashboard rows); modify: those, tests; do not touch: factor (it already prints storage).
- Symbols: new `RamLabel`, `StorageLabel`.
- Current -> Desired: not shown -> shown for the four device types as "8 GB" / "256 GB" or "N/A".
- Change: project both, add two rows to each device section and to the dashboard popup. Commit: `feat(products): show RAM and storage`.
- Depends on: Step 50.
- Edge cases: missing spec shows "N/A".
- Tests: details include the labels.
- Verify: CI green; stage check: all Stage 12 commits green.
- Done when: values are visible.
- Risk: LOW
- Confidence: HIGH

## Global Definition of Done
- Every step: one Conventional Commit (no `Co-authored-by`), green CI (`Action: #<run_number> — Success`), only the listed files changed plus this file's heading and `act.md`.
- Manual checks marked "owner" passed, or recorded as pending in `act.md`.
- Every migration step updates the chain test list and keeps the snapshot test green.
- A stage is done when its steps are verified, its MS ids no longer reproduce and no HIGH/CRITICAL issue is open.
