# MobileShop Repository Bug Audit

- **Repository**: `https://github.com/migueljocode/MobileShop`
- **Commit**: `5c85088` (`src/` and `.github/` identical to `8af737a`)
- **Date**: 2026-12-27
- **Method**: code review by one agent. No .NET code was built or run (`.agents/chatbot.md`). `site.js`, `combobox.js`, `create-product-pricing.js` and the bulk-edit inline script were also run in a headless DOM (jsdom); results from those runs are marked **Executed**. Everything else comes from reading the code. `~` marks approximate line numbers.
- **CI evidence**: `5c85088`: `Action: unavailable` (docs-only commit). `8af737a`: .NET CI `Action: #847 — Success`.
- **Verdict**: no Critical findings. Fix the High findings first, starting with MS-046.

## 1. Summary

| Severity | Count | IDs |
| --- | ---: | --- |
| Critical | 0 | |
| High | 9 | MS-004, MS-005, MS-040, MS-041, MS-046, MS-047, MS-048, MS-049, MS-050 |
| Medium | 23 | MS-001, MS-002, MS-006, MS-010, MS-011, MS-013, MS-014, MS-020, MS-024, MS-025, MS-027, MS-029, MS-042, MS-043, MS-044, MS-045, MS-051, MS-052, MS-053, MS-054, MS-055, MS-056, MS-057 |
| Low | 27 | MS-003, MS-007, MS-008, MS-009, MS-012, MS-015, MS-016, MS-017, MS-018, MS-019, MS-021, MS-022, MS-023, MS-026, MS-028, MS-030, MS-031, MS-032, MS-033, MS-034, MS-035, MS-036, MS-037, MS-038, MS-039, MS-058, MS-059 |

**Total 59**: the 45 earlier findings, reviewed again, plus 14 new (MS-046 to MS-059).

**Start with these**
1. MS-046: the Second-hand list opens the wrong phone, where Edit and Remove act on it.
2. MS-050: bulk edit can set many selling prices to just the profit.
3. MS-047 with MS-040: a phone entered with the wrong model can never be fixed.
4. MS-048: a wrong sale can't be corrected.
5. MS-004: cost is counted twice across periodic profit reports.

**What changed from the previous audit**
- Severity lowered: MS-007 High → Low (unused code path), MS-002 High → Medium, MS-012 and MS-015 Medium → Low.
- Claims corrected: MS-012 (reach), MS-013 (removed case fits), MS-014 (IMEI regex), MS-015 (edit range checks), MS-016 (empty directory), MS-026 (unused code), MS-029 (reach), MS-032 (capped catalog).
- Not re-checked: MS-021, MS-039. A few sub-items are marked "carried over".

**Money unit**: Toman (owner, 2026-12-22). Owner decisions and open questions are in section 8.

**Intentional, not flagged** (`.agents/project.md`, README, code comments): plaintext Apple ID passwords; destructive development DB initialization; default credentials and non-hardened auth; API stubs throwing `NotImplementedException`; hiding a removed *sold* product's transactions (the UI warns); employees getting 0 in a loss period.

## 2. High Severity

### MS-004 — Profit & Loss Calculation & Trend Inconsistencies
- **Verification**: Re-confirmed (code).
- **Category**: Business Logic / Financial
- **Location**: `src/MobileShop.Services/DataServices/Dal/ReportsDataService.cs` (`GetProfitLossRowsAsync`, `GetProfitLossTrendAsync` ~91-131); `ProfitLossRowViewModel.cs:9`
- **Root Cause**:
  1. A product bought in month 1 and sold in month 2 shows `-cost` in the month-1 report (it has no sale in range, so "bought" is the buys in range) and `sale - all buy history` in the month-2 report. **The cost is charged twice across periodic reports.**
  2. The trend chart is cash-basis, so a bucket's value changes with the selected range.
  3. An unpriced buy (`FinishedPrice ?? 0L`) counts as zero cost.
  4. There is a dead glass branch and a stale soft-delete comment in `GetEarliestTransactionDateAsync`.
- **Impact**: Monthly profit does not add up to the profit for the whole period, so employee distribution based on it is wrong.
- **Owner decision** (2026-12-27): profit is sell − buy, counted when the item is sold. Unsold stock shows no loss.
- **Fix**: Charge cost only in the period of the sale, in both the table and the chart. Unsold purchases may be listed separately, not as a loss. Flag unpriced rows.
- **Also**: a month with new stock shows less profit, so employees get less (or nothing) for that month.

### MS-005 — Gregorian vs. Jalali Calendar Mismatch & Monthly Chart Drops Days 29–31
- **Verification**: Re-confirmed. Days 29-31 are dropped and `currentIndex` can reach 4; the presets use Monday weeks and Gregorian month/year.
- **Category**: Calendar / Financial Reporting
- **Location**:
  - `src/MobileShop.Web/Pages/Reports/ProfitLoss.cshtml.cs:51-60`
  - `src/MobileShop.Web/Pages/Reports/ProfitLoss.cshtml:19-30, 44-52, 63-65`
  - `src/MobileShop.Web/Pages/Transactions/Index.cshtml.cs:109-120`
- **Root Cause**:
  1. `Automatic` presets compute `"week"` from Monday (`((int)today.DayOfWeek + 6) % 7` instead of Saturday / `StartOfJalaliWeek`), `"month"` from Gregorian day 1 (instead of `StartOfJalaliMonth`), and `"year"` from Gregorian Jan 1 (instead of `StartOfJalaliYear`), contradicting the Shamsi trend chart, date pickers, and PDFs.
  2. In `ProfitLoss.cshtml:46-52`, `showMonthlyWeeks` groups points into only `Enumerable.Range(0, 4)` (`(point.Period.Day - 1) / 7 == week` for `week` 0–3, i.e., days **1–28**). **Days 29, 30, and 31 are completely dropped from the monthly chart.**
  3. Line 64 sets `currentIndex = (DateTime.Now.Day - 1) / 7`, yielding `4` (out of range for the 4-element array) on days 29–31.
- **Impact**: Financial filters cut off the wrong dates for Iranian business periods, and profits/losses recorded on the 29th–31st of any month vanish from the monthly chart.
- **Fix**: Use `StartOfJalaliWeek`, `StartOfJalaliMonth`, and `StartOfJalaliYear` consistently across filters and chart bounds, and group the monthly chart into 5 buckets (or real Jalali weeks covering the full month length).
- **Also**: Details shows guarantee expiry in Gregorian, formatted by the server's culture (Glass and Apple ID include a time), while the forms use Jalali.

### MS-040 — Removing a Product Permanently Blocks Its IMEI or Apple ID Email
- **Verification**: Re-confirmed (code).
- **Location**: `ProductsDataService.cs` (`SoftDeleteProductAsync`/`SoftDeleteProductsAsync` ~640-683, `CreatePhoneAsync` ~1165); `PhoneConfiguration.cs`
- **Root Cause**: Removal soft-deletes only `Product`. The `Phone`/`AppleId` row stays live, so the duplicate check (`phones.AnyAsync(p => p.IMEI1 == imei1)`), the filtered unique index (on `Phone.IsDeleted`) and the Apple ID email check still match it.
- **Impact**: A phone removed by mistake, or removed and later received again, can never be re-entered. There is no restore.
- **Fix**: Soft-delete the profile rows with the product, or make the checks ignore profiles of removed products.
- **Related owner question**: buying back a *sold* phone also has no path. Should it?

### MS-041 — Removing a Customer or Seller Hides Their Transactions but Not Their Money
- **Verification**: Re-confirmed from EF Core semantics; not executed.
- **Location**: `PeopleDataService.cs` (`SoftDeleteCustomerAsync`/`SoftDeleteSellerAsync`); transaction queries in `TransactionsDataService.cs`; `ReportsDataService.cs`
- **Root Cause**: The only guard is the "Zone Mobile" name. Transaction queries reach the person through required navigations, and the global soft-delete filter turns those into inner joins. Profit & Loss does not join the person.
- **Impact**: Their transactions vanish from the list and dashboard and their details page returns 404, while the amounts stay in Profit & Loss. The prompt only says "Remove this customer?", with no warning. Derived from EF Core semantics; not executed.
- **Fix**: Block removal when transactions exist, or load history with `IgnoreQueryFilters` and label the person as removed.

### MS-046 — Second-Hand List "Details" Opens the Wrong Phone
- **Verification**: New. Confirmed by code and the seeded ids.
- **Category**: Navigation / Data Integrity
- **Location**: `src/MobileShop.Web/Pages/Products/SecondHand.cshtml:41`; `ProductsDataService.cs` (`GetSecondHandRowsAsync` ~600, `GetDetailsAsync` phone branch ~835)
- **Root Cause**: The link passes `EntityId`, which for phones (and Apple IDs) is `Phone.Id` (`AppleId.Id`). `/Products/Details` looks a phone up by **product** id (`phone.ProductId == id`). `Products/Index` correctly passes `ProductId`.
- **Impact**: A second-hand phone opens a different phone, or a 404. Edit and Remove on that page act on the wrong item. Seeded data hides it because both ids match for the two seeded second-hand phones. If seeded phone 7 (product 17) were second-hand, its link would open product 7, another phone.
- **Fix**: Pass `@product.ProductId`. Add a test where the two ids differ.

### MS-047 — A Product's Manufacturer and Model Can Never Be Corrected
- **Verification**: New. Confirmed by code.
- **Category**: Product Editing
- **Location**: `ProductsDataService.cs:1708-1709`; `_ProductEditForm.cshtml`, `_ProductBulkEditForm.cshtml` (no model field)
- **Root Cause**: Single edit rejects a model change ("The product model cannot be changed from this form"), and no other form offers one.
- **Impact**: A wrong pick at creation is permanent. For a phone, removing and re-adding doesn't work either, because the IMEI stays blocked (MS-040).
- **Fix**: Allow the change in single edit (clear or re-check the part number), or fix MS-040 so remove-and-re-add works.

### MS-048 — Sales and Purchases Can't Be Corrected, Cancelled or Returned
- **Verification**: New. Confirmed: transactions have no update, void or return method or page.
- **Category**: Workflow / Financial
- **Location**: `ITransactionsDataService.cs`, `TransactionsDataService.cs`, `src/MobileShop.Web/Pages/Transactions/`
- **Root Cause**: Transactions are write-once. Only the buy price can be changed, through product edit.
- **Impact**: A wrong sale price, customer or product stays in history and in profit. A returned item can't be sold again. The only "undo" is removing the product, which hides all of its history.
- **Owner decision** (2026-12-27): recorded sales must be reversible, both for returns and for mistakes.
- **Fix**: Add a void (mistake) and a return (goods brought back), each with a reason. Both make the product sellable again and correct the profit reports.

### MS-049 — The Factor Shows the Print Time Instead of the Sale Date, Has No IMEI and No Notes
- **Verification**: New. Confirmed by code.
- **Category**: Invoicing
- **Location**: `TransactionsDataService.cs:129, 514` (`new TransactionFactorViewModel(rows, DateTime.Now)`); `QuestPdfGenerator.cs:150`; `ProductSpecExtensions.cs:39-51` (`ToSpecLabel`)
- **Root Cause**: The only date on the factor is its generation time, and the table has no date column. The product text is manufacturer, model, colour and storage: no IMEI, barcode, guarantee or second-hand note.
- **Impact**: Reprinting an old sale gives it today's date, and the paper can't identify which phone was sold (disputes, guarantee, registry).
- **Owner request** (2026-12-27): the factor page needs a notes section too. The Apple ID factor already has one (توضیحات); the sales factor has none, and a sale has no note to print (`Transaction` has no notes field and the Sell form has no input).
- **Fix**: Print each line's transaction date, the IMEIs (all of them on a grouped line), the guarantee expiry and a notes section. Planning must settle whether the note is typed per sale or taken from the product.

### MS-050 — Bulk Edit Turns a Profit Amount Into the Selling Price When Paid Prices Differ
- **Verification**: New. **Executed** (headless DOM).
- **Category**: UI / Financial
- **Location**: `wwwroot/js/create-product-pricing.js:88-100`; `Pages/Products/BulkEdit.cshtml:148-164, 213-226`
- **Root Cause**: With different paid prices the Paid price box is empty. `updateFromAmount` treats an empty price as 0, writes `0 + amount` into Finished price and fires `change`, which ticks "Apply".
- **Reproduce**: Bulk edit two items bought at different prices and type 500000 in Profit amount. Finished price becomes 500 000 and is marked to be applied to both.
- **Impact**: Many items can be re-priced at just the margin and sold far below cost.
- **Fix**: When the paid price is empty, leave Finished price alone and say why, or compute `paid + profit` per item on the server.

## 3. Medium Severity

### MS-001 — Non-Atomic Double-Sell Race (TOCTOU) & Missing DB Uniqueness Constraint
- **Verification**: Re-confirmed (code).
- **Category**: Concurrency / Data Integrity
- **Location**:
  - `src/MobileShop.Services/DataServices/Dal/TransactionsDataService.cs:354-382`
  - `src/MobileShop.Models/Entities/Configuration/TransactionConfiguration.cs:6-25`
- **Root Cause**: `RecordSellAsync` reads existing transactions for `input.ProductId`, checks `.Any(t => t.Direction == TransactionDirection.Sell)` in memory, and then inserts a new `Transaction` without a database transaction or unique constraint. `TransactionConfiguration` has no partial unique index on `ProductId` where `Direction = Sell AND IsDeleted = 0`.
- **Impact**: Two concurrent sell requests (e.g., double-click or two open tabs) can both pass the check and sell the same device twice, corrupting inventory status, invoices, and Profit & Loss totals.
- **Fix**: Add a SQLite partial unique index on `Transactions(ProductId)` with filter `"Direction = 1 AND IsDeleted = 0"` (matching the enum backing value of `Sell`) via a new migration, and catch `DbUpdateException` in `RecordSellAsync` to return a clean validation failure.

### MS-002 — `Model` Unique Index Omits `CategoryId`
- **Verification**: Re-confirmed (code), including `CreateAppleIdAsync`. `BaseRepo.AddAsync` doesn't catch it, so the result is a 500.
- **Category**: Schema / Data Integrity
- **Location**:
  - `src/MobileShop.Models/Entities/Configuration/ModelConfiguration.cs:8-10`
  - `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs:1030-1035`
- **Root Cause**: `ModelConfiguration` enforces `HasIndex(m => new { m.ManufacturerId, m.Name }).IsUnique().HasFilter("IsDeleted = 0")`, omitting `CategoryId`. However, `CreateModelAsync` checks uniqueness on `ManufacturerId && CategoryId && Name`.
- **Impact**: Creating two models with the same manufacturer and name in different categories (e.g., a phone and a tablet/accessory sharing a name) passes the app check and crashes with a SQLite `UNIQUE constraint failed` error.
- **Fix**: Include `CategoryId` in the unique index: `new { m.ManufacturerId, m.CategoryId, m.Name }` with `.HasFilter("IsDeleted = 0")`.
- **Severity note**: lowered from High: the save fails but nothing is damaged, and another name works. Apple ID creation can't choose another name ("iPhone" is fixed).

### MS-006 — Dashboard "In Stock" Counts Include Already-Sold Phones & Apple IDs
- **Verification**: Re-confirmed (code).
- **Category**: Business Logic / Inventory
- **Location**:
  - `src/MobileShop.Services/DataServices/Dal/HomeDataService.cs:15-22`
  - `src/MobileShop.Web/Pages/Index.cshtml:22, 34`
- **Root Cause**: `GetStockAsync()` calls `await phones.CountAsync()` and `await appleIds.CountAsync()` with no check for existing `Sell` transactions — unlike `PhonesSecondHandAvailable` immediately beside them (lines 19–21). Yet the dashboard labels them `"Phones in stock"` and `"Apple IDs in stock"`.
- **Impact**: Dashboard stock counts permanently overstate available inventory by counting every sold phone and Apple ID.
- **Fix**: Filter both counts with `!p.ProductNavigation.Transactions.Any(t => t.Direction == TransactionDirection.Sell)` (or rename the cards if total historical count is intended).

### MS-010 — Empty Model Filter Dropdowns & Substring Name Filtering on Products Index
- **Verification**: Re-confirmed. `glass` and `appleid` also map to category `Phone`, so their model filter lists the wrong models.
- **Category**: Business Logic / Filtering
- **Location**: `src/MobileShop.Web/Pages/Products/Index.cshtml.cs:134-138, 255-271`
- **Root Cause**:
  1. `GetCategoryName` returns `"Smart Watch"` (line 261), `"Power Bank"` (line 265), and `"Portable Storage"` (line 266) **with spaces**, whereas `ProductsDataService` creates those categories as `"SmartWatch"`, `"PowerBank"`, and `"PortableStorage"` (no spaces).
  2. Lines 134–138 filter Manufacturer and Model by `row.Name.StartsWith(manufacturerName)` and `row.Name.Contains(modelName)` instead of matching `ManufacturerId` / `ModelId`.
- **Impact**: The Model filter dropdown is **always empty** for Smart Watches, Power Banks, and Portable Storage. Substring filtering produces false matches (e.g., `"Mi"` matches `"Microsoft"`, `"15"` matches `"15 Pro Max"`) and fails for Apple IDs where `row.Name` is the customer's name.
- **Fix**: Return exact DB category names (`"SmartWatch"`, `"PowerBank"`, `"PortableStorage"`) and filter rows by `ManufacturerId` and `ModelId` (shared via constants).

### MS-011 — Unbounded Batch Creation `Count` Enables Memory Exhaustion
- **Verification**: Re-confirmed (code).
- **Category**: Validation / DoS
- **Location**:
  - `src/MobileShop.Models/ViewModels/Web/BindModels/CreateCaseInputModel.cs`
  - `CreateChargerInputModel.cs`, `CreateGlassInputModel.cs`, `CreateHeadphoneInputModel.cs`, `CreatePortableStorageInputModel.cs`, `CreatePowerBankInputModel.cs`, `CreateCableInputModel.cs`, `CreateCameraLensProtectorInputModel.cs`
  - `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs:1581-1615`
- **Root Cause**: All 8 batch-creation models use `[Range(1, int.MaxValue)] public int Count { get; set; } = 1;` and services allocate `new List<Product>(input.Count)` with no upper bound.
- **Impact**: Submitting an extreme `Count` (e.g., `10_000_000`) crashes the web host with `OutOfMemoryException` or stalls SQLite.
- **Fix**: Cap `Count` at a realistic ceiling (e.g., `[Range(1, 500)]`) in both BindModels and service methods.

### MS-013 — Details Hide Notes for Several Product Types; Missing Profile Guards
- **Verification**: Partly re-confirmed. The earlier claim that removed case fits are shown is **wrong** (the global query filter covers navigations).
- **Location**: `Pages/Products/Details.cshtml`; `Pages/Index.cshtml.cs` (~155-230); `ProductsDataService.cs` (`GetDetailsAsync` ~685-870)
- **Root Cause**:
  1. Phone notes are never loaded, so only the edit form shows them.
  2. The Details page has no Notes row for Cable, Charger, Power Bank, Portable Storage or Case (the dashboard popup does).
  3. Several branches lack a `product.<Type>Profile != null` check; only a hand-edited `type` in the URL reaches them.
- **Fix**: Load and show notes for every type; return 404 on a type mismatch.

### MS-014 — Single Edit Can't Clear or Change Some Fields, and Duplicates Crash It
- **Verification**: Partly re-confirmed. The earlier IMEI-regex claim is **wrong** (the service re-validates).
- **Location**: `ProductsDataService.cs` (`UpdateProductAsync` ~1686-2050); `Edit.cshtml.cs`; `_ProductEditForm.cshtml`
- **Root Cause**:
  1. IMEI2, part number, colour, GPU and guarantee can't be cleared (blank means "keep").
  2. Dual SIM, eSIM and the Apple ID email can't be edited.
  3. Laptop CPU and GPU are free-text boxes that must exactly match an existing name.
  4. IMEI1 and Identifier (barcode) aren't checked for duplicates; the unique index throws and the page returns 500.
- **Fix**: Explicit clear controls, dropdowns for CPU/GPU, and field errors for duplicates.

### MS-020 — Fragile Magic-Name Coupling to `"Zone Mobile"` Across People & Shop Services
- **Verification**: Re-confirmed. Item 4 is the one users hit: saving a customer or seller without changes reports "could not be updated".
- **Category**: Business Logic / Data Integrity
- **Location**:
  - `src/MobileShop.Services/DataServices/Dal/PeopleDataService.cs:181-243, 255-256, 280-281`
  - `src/MobileShop.Services/DataServices/Dal/ShopProfileDataService.cs:17-21`
  - `src/MobileShop.Services/DataServices/Dal/ShopPartyDataService.cs:28-29, 47-51`
- **Root Cause**:
  1. `UpdateCustomerAsync`/`UpdateSellerAsync` permit renaming `"Zone Mobile"`, breaking `ShopPartyResolver` for all future purchases/sales.
  2. `CreateCustomerAsync`/`CreateSellerAsync` allow creating duplicate `"Zone Mobile"` records and lack service-layer blank/length validation.
  3. `SoftDeleteCustomerAsync`/`SoftDeleteSellerAsync` guard `"Zone Mobile"` with `Ordinal` without `.Trim()`.
  4. `UpdateCustomerAsync`/`UpdateSellerAsync` treat `SaveChangesAsync() <= 0` (no-op save) as failure (`"could not be updated"`).
  5. `ShopPartyDataService` overwrites the phone number on any matching `"Zone Mobile"` person; `ShopProfileDataService.EnsureAsync` calls `profiles.FindAsync(_ => true)` without deterministic ordering.
- **Fix**: Track the shop party with an explicit FK/flag (e.g., `ShopProfile.PersonId` or `IsSystemShopParty`) instead of matching the full name string, order `ShopProfile` lookup by `Id`, and avoid failing on no-op updates.

### MS-024 — Sale Validation, Buyer List, Picker and Factor Selection
- **Verification**: Re-confirmed; items 2 and 3 are new. The earlier null-guard item is in the unused invoice path and is dropped.
- **Location**: `TransactionsDataService.cs` (`RecordSellAsync` ~319-395, list factor ~486-510); `Sell.cshtml.cs`; `Transactions/Index.cshtml.cs:84`; `_PersonPicker.cshtml`, `person-picker.js`
- **Root Cause**:
  1. `CustomerId` isn't checked; an unknown id is a 500.
  2. The shop itself ("Zone Mobile") is offered and accepted as a buyer.
  3. After a validation error the customer (or seller) box looks empty although the hidden id is still set.
  4. No redirect after a sale, and the sold product stays in the page's preloaded list.
  5. `direction` isn't whitelisted.
  6. A selected transaction that has dropped out of the `take` window by download time is reported as "no longer exists".
- **Fix**: Validate the customer and reject the shop, restore the picker's label, redirect after post, load selected ids directly.

### MS-025 — Factor Template: Hard-Coded Shop Details, Sale Wording on Purchases, Mixed Totals
- **Verification**: Re-confirmed; items 2 and 3 extended.
- **Location**: `QuestPdfGenerator.cs:14-16, 116-128, 171, 405-484`; `TransactionFactorViewModel.cs:14`
- **Root Cause**:
  1. Shop name, footer address, phone and Instagram are constants. Editing Shop Profile changes only the header address, so two addresses can print.
  2. Buyer terms ("خریدار محترم …", "گوشی کاملا تست …") print on every factor, including purchases and accessories.
  3. The total adds purchases and sales together when both are selected, and all their customers share one buyer box.
  4. Line 479 reads as if a word is missing.
- **Fix**: Read every shop field from Shop Profile, choose wording by direction and type, and total the directions separately.

### MS-027 — Enter Submits the Form From Cancel Links and Dropdowns
- **Verification**: Re-confirmed and extended. **Executed** for the Cancel link and the dropdown.
- **Category**: UI / JavaScript
- **Location**: `wwwroot/js/site.js:275-312`; `combobox.js:191-194`
- **Root Cause**: The global handler clicks the form's first submit button on every Enter outside textareas, date fields and modals. It ignores `defaultPrevented`, links and `type="button"`.
- **Impact**: On product edit, bulk edit and customer/seller forms, Enter on Cancel saves; on Logout it logs out. Enter to open or pick a dropdown saves the form. In a create-customer/seller dialog, Enter submits the outer form (by code).
- **Also**: money parsing drops a minus sign, so negative input turns positive.
- **Fix**: Return when `event.defaultPrevented` or the target is a link or button, and handle Enter inside dialogs.

### MS-029 — Persian Digits Are Deleted, Rejected or Not Matched
- **Verification**: Extended. Money fields **Executed**; the rest by code.
- **Category**: Localization
- **Location**: `wwwroot/js/site.js:5-25`; `jalali-datepicker.js:20, ~478-540`; `JalaliDateExtensions.cs:18-25, 106, 146`; people and product search
- **Root Cause**:
  1. Money formatting strips `\D`, which in JavaScript includes Persian digits, so they vanish while typing.
  2. The date picker accepts ASCII digits only and blocks submit with "Enter a Shamsi date".
  3. The server's `\d` does match them and `int.Parse` then throws: a 500, reachable only by a hand-typed URL.
  4. Search doesn't normalise Persian digits or Arabic/Persian ي/ی and ك/ک.
- **Impact**: With a Persian keyboard, price fields look broken and dates are refused.
- **Fix**: Normalise digits (and ی/ک) in the browser and on the server.
- **Also (carried over)**: unguarded `AddJalaliMonths`/`Years` bounds, hour labels without a date, no `From > To` check. No request culture is set, so decimal text boxes are parsed with the server's locale (not executed).

### MS-042 — Editing a Case's Compatible Phones Does Not Update Its Derived Model Name
- **Verification**: Re-confirmed (code).
- **Location**: `ProductsDataService.cs` (create ~1598; single edit `case "Case"` ~1948; bulk edit ~2588)
- **Root Cause**: Create names the model from the compatible phones plus " Case". Both edit paths only sync the fits. Glass and Camera Lens Protector also move to a renamed model.
- **Impact**: After an edit, the case's name lists the old phones.
- **Fix**: Apply the same `ResolveOrCreateDerivedModelAsync` step to cases.

### MS-043 — IMEI2 Is Never Checked for Uniqueness
- **Verification**: Re-confirmed (code).
- **Location**: `ProductsDataService.cs` (`CreatePhoneAsync` ~1165-1228, `UpdateProductAsync` ~1874)
- **Root Cause**: Only `IMEI1` is checked. `IMEI2` may equal `IMEI1`, or another phone's `IMEI1` or `IMEI2`.
- **Impact**: Two devices can carry one IMEI, so lookups and invoices become ambiguous.
- **Fix**: Check both fields against both columns.

### MS-044 — A Sale Can Be Dated Before the Purchase
- **Verification**: Re-confirmed (code).
- **Location**: `TransactionsDataService.RecordSellAsync` (~319-392)
- **Root Cause**: Only future dates are rejected.
- **Impact**: Impossible history, and a profit can land in a period before its cost.
- **Fix**: Reject a sale date earlier than the product's latest buy date.

### MS-045 — The App Has No Way to Record a Device's RAM or Internal Storage
- **Verification**: Re-confirmed (code).
- **Location**: `Entities/DeviceSpec.cs`; written only by `SampleDataInitializer`
- **Root Cause**: No create or edit service writes `DeviceSpec`, and the phone, tablet and laptop create models have no RAM field. Invoices and spec keys read it.
- **Impact**: Devices entered in the app never show RAM or storage, only seeded sample data does.
- **Fix**: **Owner decision** first: if this is a planned feature, record it in `TODO.md` instead of treating it as a bug.
- **Also**: `AppleInfo` (battery health, charge cycles) has no create or edit path either.

### MS-051 — Customer and Seller Notes Are Write-Only
- **Verification**: New. Confirmed by code.
- **Category**: Data Loss / UI
- **Location**: `Pages/People/EditCustomer.cshtml(.cs)`, `EditSeller.cshtml(.cs)`; `PeopleDataService.cs` (update ~181-243, create ~296-345)
- **Root Cause**: Notes are saved at creation, but no view shows them. The edit pages render a Notes box that is never filled, and both update methods ignore it.
- **Impact**: Notes typed on edit are thrown away (or the save reports "could not be updated" if nothing else changed). Saved notes are invisible.
- **Fix**: Load, show and update Notes.

### MS-052 — Edit Page Hides the Guarantee Fields for Phones, Tablets, Watches and Laptops
- **Verification**: New. Confirmed by code.
- **Category**: UI
- **Location**: `Pages/Shared/_ProductEditForm.cshtml:60, 113, 166, 234`
- **Root Cause**: The whole guarantee column (corporation, expiry, notes) has `style="display:none"`, and unlike the create pages the edit page has nothing that shows it. Headphones are not affected.
- **Impact**: A guarantee can't be seen or changed from single edit for the main products. Bulk edit still can (see MS-053).
- **Fix**: Remove the inline `display:none`.

### MS-053 — Bulk "Apply Guarantee Details" Resets the Fields Left Blank
- **Verification**: New. Confirmed by code.
- **Category**: Data Loss
- **Location**: `ProductsDataService.cs:2491-2501`; `_ProductBulkEditForm.cshtml`
- **Root Cause**: Applying writes all three fields. A blank corporation becomes "Shop Warranty", a blank expiry becomes today + 1 year and blank notes are cleared. Fields that differ across the selection start blank.
- **Impact**: Changing only the expiry (or only the corporation) of different items overwrites the rest.
- **Fix**: Apply only the fields that were filled in, or require all of them.

### MS-054 — Editing Portable Storage Capacity Does Nothing
- **Verification**: New. Confirmed by code.
- **Category**: Product Editing
- **Location**: `_ProductEditForm.cshtml:383`; `ProductsDataService.cs:1935`
- **Root Cause**: The form binds a text box to `Product.StorageCapacityLabel`. The service reads `StorageCapacityId`, which the form never posts, so the old value is kept.
- **Impact**: A capacity correction is ignored (alone, it reports "No changes were made.").
- **Fix**: Post `StorageCapacityId` from a dropdown, as create does.

### MS-055 — The Profit Split Uses Today's Team for Every Period
- **Verification**: New. Confirmed by code.
- **Category**: Business Logic / Financial
- **Location**: `ReportsDataService.cs:159-192`; `DistributionCalculator.cs`
- **Root Cause**: Only currently active employees and their current shares are used; `HireDate` never is.
- **Impact**: A new hire gets a share of months before joining, someone deactivated disappears from past reports, and changing a share changes past splits.
- **Owner decision** (2026-12-27): a past period's profit is shared only among people employed then.
- **Fix**: Store each employee's leaving date (only `HireDate` exists) and include only people employed in the period. Planning must settle partial periods and whether old periods keep their old share percentages.

### MS-056 — Purchases Are Always Dated "Now"
- **Verification**: New. Confirmed by code.
- **Category**: Workflow / Financial
- **Location**: `ProductsDataService.cs:1242, 1336, 1440, 1616, 1661, 2944, 2967`
- **Root Cause**: No create form has a purchase date; every Buy uses `DateTime.Now`, while a sale date can be chosen.
- **Impact**: Stock entered later puts its cost in the wrong period, and a back-dated sale then precedes its purchase (MS-044).
- **Fix**: Add an optional purchase date on create (not in the future).

### MS-057 — Installer Rollback Overwrites the Database Without Keeping a Copy
- **Verification**: New. Confirmed by reading the script.
- **Category**: Operations / Data Loss
- **Location**: `src/MobileShop.Scripts/Bash/install.sh:1511-1520` (`restore_backup_file`), `1983-2036` (`cmd_rollback`)
- **Root Cause**: `rollback` copies the pre-upgrade backup over the live database without backing the live one up first.
- **Impact**: Everything entered since the upgrade is lost for good. The command warns and asks for "yes" (`--yes` skips it).
- **Fix**: Save the current database under a timestamped name before restoring, and print the path.

## 4. Low Severity

### MS-003 — Toman Amounts Carry Rial Names; `long` Sums Can Overflow
- **Verification**: Re-confirmed (code). Owner answered (2026-12-22): all prices are in Toman, so there is no 10x error.
- **Location**: `MoneyExtensions.cs` (`ToIrr`, XML docs); `MoneyLimit.cs` (`MaxRials`); `README.md:170`; `.agents/project.md:19`; migration `20261002060000_UseIntegerRialMoney`
- **Root Cause**: Names and docs say Rials for Toman values. `MaxRials` is `long.MaxValue`, so adding large valid amounts can wrap negative.
- **Impact**: A future contributor may add a 10x conversion. Overflow needs unrealistic input.
- **Fix**: Rename `ToIrr`/`MaxRials` and correct the docs to Toman (leave the applied migration's name), and set a realistic maximum.

### MS-007 — Second-Hand Flag Strips Specs, but Only in an Unused Invoice Path
- **Verification**: Code order re-confirmed. **Lowered from High**: `GetInvoiceAsync`/`GenerateInvoicePdfAsync` are called only by tests. The UI prints the factor (MS-049).
- **Location**: `TransactionsDataService.cs` (`GetProductExtras` ~580-611)
- **Root Cause**: The `SecondHandProfile` check returns before the device-type extras.
- **Fix**: Delete the unused invoice path, or fix the early return before wiring it up.

### MS-008 — Missing Security Middleware, Cookie Policy, & Sensitive Cache Headers
- **Verification**: Re-confirmed (code). Production returns a blank 500, so no error detail leaks. HSTS and cookie policy are optional hardening; `no-store` on credential responses is still worth adding.
- **Category**: Security / Hardening
- **Location**:
  - `src/MobileShop.Web/Extensions/WebApplicationBuilderExtensions.cs:18-37, 131-136`
  - `src/MobileShop.Web/Pages/Transactions/Details.cshtml.cs:29-36`
  - `src/MobileShop.Web/Pages/Transactions/Index.cshtml.cs:67-74`
  - `src/MobileShop.Web/Pages/Index.cshtml.cs:112-147`
- **Root Cause**:
  1. `ConfigureApp` never registers `UseExceptionHandler("/Error")`, `UseStatusCodePages`, or `UseHsts()` (even though `Pages/Error.cshtml` exists).
  2. `options.Conventions.AuthorizeFolder("/")` only allows anonymous access to `/Account/Login`, redirecting unauthenticated users hitting `/Error` or `/Privacy` to the login page.
  3. `AddCookie` omits `Cookie.SecurePolicy` (defaults to `SameAsRequest`, allowing plaintext cookies over HTTP).
  4. Endpoints returning plaintext Apple ID passwords and security answers (Apple ID factor PDF downloads and dashboard product details JSON) do not set `Cache-Control: no-store`.
- **Impact**: Unhandled exceptions give a blank page in production; auth cookies may traverse HTTP when deployed behind a reverse proxy without forwarded-proto/secure cookie config; browsers/proxies may cache plaintext Apple ID credentials.
- **Fix**: Add `UseExceptionHandler("/Error")`, `UseHsts()` (when behind HTTPS), `AllowAnonymousToPage("/Error")`/`"/Privacy"`, `Cookie.SecurePolicy` (configurable for TLS termination vs. localhost), and `[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]` on credential-bearing endpoints.

### MS-009 — Broken Production Smoke Test Assertions
- **Verification**: Re-confirmed: no workflow or script calls `production-smoke.sh`, and its assertions are stale. Fix or delete it.
- **Category**: CI / Release Verification
- **Location**: `.github/scripts/production-smoke.sh:185-201`
- **Root Cause**: The script still checks for legacy UI strings that no longer exist in `src/MobileShop.Web/Pages/` (verified 0 grep hits):
  - Line 186 greps for `"IRR"` (UI now displays `"Toman"`).
  - Lines 190–191 and 197–198 grep for `text-bg-secondary">Sold` and `text-bg-success">Available` (UI now uses `status-chip--sold` / `status-chip--available`).
- **Impact**: Running `production-smoke.sh` will always fail on current `main`, masking real regressions in production startup and filtering.
- **Fix**: Update the smoke test assertions to check `"Toman"` and the current `status-chip` markup (or stable `data-` test attributes).

### MS-012 — Glass for Tablets and Watches: Accepted on Create, Rejected on Edit
- **Verification**: Re-confirmed in the service. **Lowered from Medium**: the create page offers only phone models, so this needs a crafted request.
- **Location**: `ProductsDataService.cs:1373, 1821, 2430`; `Edit.cshtml.cs`, `BulkEdit.cshtml.cs`
- **Root Cause**: Create accepts Phone, Tablet or SmartWatch models; single and bulk edit accept only Phone.
- **Impact**: Such a glass would lose its tablet fits on edit. The UI also gives no way to fit glass to a tablet or watch at all.
- **Fix**: Use one allowed set in create, edit and both pages.

### MS-015 — Gaps in Creation Validation
- **Verification**: Partly re-confirmed. **Lowered from Medium.** The claim that edits have no range checks is **wrong** (the service checks them).
- **Location**: `ProductsDataService.cs` (`CreateLaptopAsync`, `CreateDeviceAsync`); create input models
- **Root Cause**: Tablet, smart watch and laptop creation have no colour field. `CpuId`/`GpuId` aren't checked (500, crafted requests only). The guarantee year range is checked only for headphones. Cable length 0 is accepted.
- **Fix**: Add the colour field and the missing checks.

### MS-016 — `DatabaseMigrator` Schema Fingerprint Misses Constraints
- **Verification**: Fingerprint gap re-confirmed. The earlier "empty directory" item was not a real problem and is dropped.
- **Location**: `src/MobileShop.Dal/Initialization/DatabaseMigrator.cs:253-315`
- **Root Cause**: Only table names, column name/type/`notnull`/`pk` and index names are compared, not foreign keys, index columns or uniqueness, defaults or checks. `-journal` files are ignored, and connection strings are built by interpolation.
- **Fix**: Compare `pragma_foreign_key_list`, `pragma_index_list` and `pragma_index_info` too; use `SqliteConnectionStringBuilder`.

### MS-017 — `PowerBankPort` Missing Soft-Delete Index Filter & `BaseRepo.Delete` Over-Marks Graph
- **Verification**: Re-confirmed. Low impact: bulk update hard-removes ports.
- **Category**: Schema / Data Integrity
- **Location**:
  - `src/MobileShop.Models/Entities/Configuration/PowerBankPortConfiguration.cs:12-13`
  - `src/MobileShop.Dal/Repo/BaseRepo.cs:69-74, 170-175`
- **Root Cause**:
  1. `PowerBankPortConfiguration` sets `.IsUnique()` on `{ port.PowerBankId, port.PortNumber }` without `.HasFilter("IsDeleted = 0")`, unlike all other unique indexes in the model.
  2. `BaseRepo.Delete`/`DeleteAsync` sets `entity.IsDeleted = true` and calls `Table.Update(entity)`, which marks the entire reachable navigation graph as `Modified` if the entity was loaded with includes.
- **Fix**: Add `.HasFilter("IsDeleted = 0")` to the `PowerBankPort` unique index, and prefer attaching only `IsDeleted` modification (`Entry(entity).Property(e => e.IsDeleted).IsModified = true`) when already tracked or updating without cascading graph state.

### MS-018 — Employee Share Percentage TOCTOU Race Allows Sum > 100%
- **Verification**: Re-confirmed (code).
- **Category**: Concurrency / Financial
- **Location**: `src/MobileShop.Services/DataServices/Dal/ReportsDataService.cs:217-410`
- **Root Cause**: `UpdateEmployeeSharesAsync`, `CreateEmployeeAsync`, and `UpdateEmployeeAsync` read active employees' `SharePercent`, verify `sum <= 100`, and write outside a serializable transaction or DB lock.
- **Impact**: Concurrent edits can push total active shares past 100%, causing `DistributionCalculator.Calculate` to throw `InvalidOperationException` and break the Profit & Loss Distribution tab.
- **Fix**: Wrap share-mutation reads and writes in a SQLite `BEGIN IMMEDIATE` transaction and re-verify the sum before committing.

### MS-019 — Unsynchronized In-Place Mutation of Singleton `IOptions<PdfSettings>.Value`
- **Verification**: Re-confirmed. The code comments say the mutation is deliberate; only the thread safety is open.
- **Category**: Concurrency / Thread Safety
- **Location**: `src/MobileShop.Services/DataServices/Dal/ShopProfileDataService.cs:113-123`
- **Root Cause**: `ApplyToPdfSettings` directly overwrites `Name`, `Address`, `Phone`, and `Instagram` on the singleton `IOptions<PdfSettings>.Value` instance while concurrent PDF requests read from it.
- **Impact**: Data race / torn invoice headers (e.g., new shop name paired with old address/phone) when editing Shop Profile while PDFs are being generated.
- **Fix**: Pass an immutable `ShopProfileView` snapshot into `IPdfGenerator` per render, or swap an immutable snapshot reference atomically via `Interlocked`/`volatile`.

### MS-021 — `SampleDataInitializer.ClearData` Omits Tables & `sqlite_sequence` Can Throw
- **Verification**: Not re-checked in this pass; carried over.
- **Category**: Data Integrity / Seeding
- **Location**: `src/MobileShop.Dal/Initialization/SampleDataInitializer.cs:11-51, 122-128`
- **Root Cause**:
  1. `ClearData` never clears `Connectors`, `Cpus`, `Gpus`, or `ShopProfiles`.
  2. Line 47 executes `DELETE FROM sqlite_sequence` unconditionally, which throws `no such table: sqlite_sequence` on an empty migrated DB that has never had an autoincrement insert.
  3. `SeedIfEmpty` only checks `!context.People.Any()` rather than ensuring a `User` exists.
- **Fix**: Add the missing `ClearSet` calls in FK-safe order, guard `sqlite_sequence` deletion with an existence check, and ensure admin seeding checks `Users`.

### MS-022 — `ToSpecKey` Can Merge Different Items on One Factor Line
- **Verification**: Re-confirmed. The earlier missing-`IsDeleted` item is harmless (the global filter applies).
- **Location**: `src/MobileShop.Models/Extensions/ProductSpecExtensions.cs`
- **Root Cause**: The key leaves out power bank port connectors and the Apple ID profile.
- **Fix**: Include both.

### MS-023 — Account Service: Trimming, Policy and Logging Nits
- **Verification**: Partly re-confirmed. `GetAdminUsernameAsync` has no callers, so the rename-lockout item is dead code.
- **Location**: `AccountDataService.cs`
- **Root Cause**: Login doesn't trim the username; the minimum password length is enforced only in the web page; usernames are logged verbatim.
- **Fix**: Trim on login, enforce the policy in the service, strip CR/LF before logging.

### MS-026 — The Quick-Create Product Modal Is Unused Code
- **Verification**: **Rewritten.** No page renders the modal or the `_ProductCreate<Type>Form` partials, or loads `product-create-modal.js`, so the missing types don't affect anyone.
- **Location**: `Pages/Shared/ProductCreateRegistry.cs`, `_ProductCreate*Form.cshtml`, `wwwroot/js/product-create-modal.js`
- **Fix**: Delete it, or finish wiring it.

### MS-028 — Production Config Defaults, `Login.OnGet` ReturnUrl & Data Protection Key Ring
- **Verification**: Re-confirmed. The `returnUrl` item is not exploitable: `OnPost` checks `IsLocalUrl`.
- **Category**: Security / Operations
- **Location**:
  - `src/MobileShop.Web/appsettings.json:3-7, 16, 19`
  - `src/MobileShop.Api/appsettings.json:2-6, 15, 18`
  - `src/MobileShop.Web/Pages/Account/Login.cshtml.cs:14-19`
  - `src/MobileShop.Web/Extensions/DataProtectionExtensions.cs:17-21`
- **Root Cause**:
  1. Both `appsettings.json` files set `"AllowedHosts": "*"`, verbose `"Default": "Debug"` / `"File": "Debug"` logging, and commit `"ShopPhone": "+98 911 500 9109"`.
  2. `Login.cshtml.cs:16` assigns unvalidated `returnUrl` into `ReturnUrl` on `OnGet` (rendered into hidden input in `Login.cshtml:37`), even though `OnPostAsync:24` properly checks `Url.IsLocalUrl(returnUrl)`.
  3. `DataProtectionExtensions` calls `SetApplicationName("MobileShop")` without explicit `PersistKeysToFileSystem(...)` pointing to the persistent data directory (key ring location depends on the OS service user's home directory).
- **Fix**: Restrict `AllowedHosts` in production, set `Default`/`File` logging to `Information`/`Warning`, remove the personal-looking phone number from committed config, validate `Url.IsLocalUrl(returnUrl)` in `Login.OnGet`, and persist Data Protection keys under `SolutionPaths.Root` with restricted permissions.

### MS-030 — `EditCustomer` / `EditSeller` Corrupt Multi-Word First Names & Lose `BackId` on Error
- **Verification**: Re-confirmed (code).
- **Location**: `src/MobileShop.Web/Pages/People/EditCustomer.cshtml.cs:15-18, 25-37`, `EditSeller.cshtml.cs:16-19, 25-37`
- **Details**: `OnGetAsync` splits `details.Name` on the first space (`Split(' ', 2)`), turning e.g. `"Mohammad Ali Rezaei"` into `FirstName="Mohammad"`, `LastName="Ali Rezaei"`. `OnPostAsync` also omits `BackId = id` when returning `Page()` on validation/update error, leaving Cancel/Back links pointing to `id=0`.
- **Fix**: Expose `FirstName` and `LastName` separately on the details view models and set `BackId = id` in `OnPostAsync`.

### MS-031 — Minor UI Text, Unit & Error-Banner Defects
- **Verification**: Re-confirmed, except the delete count (carried over).
- **Location**:
  - `src/MobileShop.Web/Pages/Products/Details.cshtml.cs:24-28` — writes delete failure message into `SuccessMessage`.
  - `src/MobileShop.Web/Pages/Index.cshtml:160` — prints `"Finished price (Toman): @transaction.FinishedPrice.ToIrr()"`, resulting in a double unit (`"Finished price (Toman): ... Toman"`).
  - `src/MobileShop.Web/Pages/Index.cshtml.cs:185` — omits `" m"` unit on Cable length (unlike invoices).
  - `src/MobileShop.Web/Pages/Products/Index.cshtml.cs:153-163` — builds `SuccessMessage` from `distinctIds.Count` rather than the count actually soft-deleted by `SoftDeleteProductsAsync`.
- **Fix**: Use an `ErrorMessage` TempData property, drop duplicate `"Toman"` via `ToGroupedDigits()`, append `" m"`, and return the actual deleted count from `SoftDeleteProductsAsync`.

### MS-032 — Minor JavaScript and Client UX Edge Cases
- **Verification**: The `console.log` is re-confirmed. The "capped catalog" claim is **wrong** (the Sell page loads the full list) and the quick-create items are moot (MS-026). The rest is carried over.
- **Location**:
  - `profit-loss-chart.js:60, 158`: leftover `console.log`; blank tick labels are overridden.
  - `create-product-pricing.js`: profit fields are blanked on a loss; `Math.floor` on floating-point percentages can be off by 1.
  - `create-glass-fits.js:122, 250`, `person-picker.js:172`: `response.json()` on error pages; `window.alert`.
  - `jalali-datepicker.js:201-203`: month navigation doesn't clamp the year.
  - `combobox.js:18, 184-189`: unescaped selector; `Home`/`End` can land on disabled options.

### MS-033 — `install.sh` Checksum Fallback, Journal Handling & Rollback Gaps
- **Verification**: Re-confirmed (all four items).
- **Location**: `src/MobileShop.Scripts/Bash/install.sh:1453-1460, 1515, 1697-1706, 1874-1877, 2140`
- **Details**:
  - Lines 1453–1460 (stdin self-download): if `checksums` file exists but has no entry for `install.sh`, skips verification instead of aborting.
  - Lines 1697–1706 (`--archive`): warns and proceeds when no checksum is present or the archive is missing from a sidecar `checksums.txt`.
  - Lines 1515 (`restore_backup_file`) & 2140 (`cmd_adopt`): check/delete `-wal`/`-shm` but ignore `-journal`.
  - Lines 1874–1877 (rollback on post-migration health failure): restores the DB backup and switches `current` back to `INST_TAG`, but does not revert the launcher script installed at line 1852.

### MS-034 — Lookup Deduplication, Orphan Rows, IMEI TOCTOU & Price Clamping
- **Verification**: Partly re-confirmed (case-sensitive lookups, orphan rows). The negative-price clamp is not reachable from the web.
- **Location**:
  - `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs:990, 1054, 1165, 1400-1414, 1599, 3032-3040, 3071`
  - `src/MobileShop.Models/ViewModels/Web/BindModels/CreateCustomerInputModel.cs`
  - `src/MobileShop.Models/ViewModels/Web/BindModels/CreateAppleIdInputModel.cs`
- **Details**:
  - `CreateAppleIdAsync:1400-1414` persists `Apple` manufacturer / `iPhone` model before the Apple ID insert succeeds (orphans on failure) and uses case-sensitive `"Apple"` lookup.
  - `CreateManufacturerAsync:990`, `CreateColorAsync:1054`, and `CreateCasesAsync:1599` perform case-sensitive duplicate checks (unlike `CreateModelAsync` / `CreateNamedLookupAsync`).
  - `CreatePhoneAsync:1165` has an `IMEI1` uniqueness TOCTOU (unhandled `DbUpdateException` on concurrent save).
  - `TryResolvePurchasePrices:3032-3040, 3071` silently clamps negative finished prices (e.g., `profitPercent = -500`) to `0` instead of rejecting, and hardcodes `nameof(CreatePhoneInputModel.ProfitAmount)` in error keys.
  - `CreateCustomerInputModel.NationalId` allows arbitrary non-digit strings; `CreateAppleIdInputModel.Email` lacks a `[StringLength]` upper bound.

### MS-035 — Apple ID Is Named Differently in Different Places; People Counts Disagree
- **Verification**: Re-confirmed.
- **Location**: `ProductsDataService.cs`, `TransactionsDataService.cs:70-72, 107, 249`, `HomeDataService.cs:31`, `PeopleDataService.cs`
- **Root Cause**: Apple ID rows are named by buyer or "N/A" (inventory), "AppleId" (transaction list), "Apple iPhone" (details, profit report, second-hand list, dashboard) or nothing (sell picker). So one sale prints "AppleId" on a factor made from the list and "Apple iPhone" on one made from its details page. People lists count transactions, but detail pages count distinct products.
- **Fix**: One display rule.

### MS-036 — Unbounded In-Memory Loads, 13-Query Fan-Outs & N+1 Loops
- **Verification**: Re-confirmed (code).
- **Location**:
  - `TransactionsDataService.cs` (`GetListAsync`, `GetSelectableProductsAsync`)
  - `ReportsDataService.cs` (`GetProfitLossRowsAsync`, `GetProfitLossTrendAsync`)
  - `HomeDataService.cs:27-43` (`GetRecentTransactionsAsync`)
  - `PeopleDataService.cs` (`GetInventoryRowsForAsync`)
  - `ProductsDataService.cs` (`SearchInventoryAsync`, `GetInventoryRowsAsync`, `CreateModelAsync`, `CreateNamedLookupAsync`)
  - `src/MobileShop.Web/Pages/Products/CreateGlass.cshtml.cs:73-77`, `CreateCameraLensProtector.cshtml.cs:65-68`
  - `src/MobileShop.Web/Pages/Reports/ProfitLoss.cshtml.cs:209-212` (`GetProfitLossRowsAsync` executed twice via `GetProfitLossTotalAsync`)
- **Impact**: Acceptable at small single-shop volumes, but memory usage and query latency scale linearly with total historical rows as the database grows.

### MS-037 — Architectural Placement, Sync-in-Async & Logging Lifecycle Nits
- **Verification**: Partly re-confirmed. `BuildInvoice` is on the unused invoice path (MS-007).
- **Location**:
  - `src/MobileShop.Services/Logging/Settings/DistributionCalculator.cs` (misplaced under `Logging.Settings` namespace)
  - `src/MobileShop.Services/DataServices/Dal/TransactionsDataService.cs` (`BuildInvoice` runs synchronous EF `FirstOrDefault` wrapped in `Task.FromResult`)
  - `src/MobileShop.Services/ServiceCollectionExtensions.cs:55` (suppresses `RelationalEventId.NonTransactionalMigrationOperationWarning`)
  - `src/MobileShop.Services/Logging/Configuration/LoggingsConfiguration.cs:29-44` (creates Serilog `Logger` without host-managed disposal via `UseSerilog()`, risking dropped buffered entries on shutdown)

### MS-038 — `MakeProductAndBuyPricesNullable.Down` Coerces NULL Prices to `0`
- **Verification**: Re-confirmed (code).
- **Location**: `src/MobileShop.Dal/Migrations/20261216185328_MakeProductAndBuyPricesNullable.cs:59-77`
- **Details**: Rolling back the migration sets `defaultValue: 0L`, silently turning previously unknown/unpriced items into `0`. Add a pre-rollback guard or document the data loss before down-migration.

### MS-039 — Minor Code Quality & Tooling Findings
- **Verification**: Not re-checked in this pass; carried over.
- **Location**:
  - `src/MobileShop.Web/Pages/Account/Login.cshtml.cs:38-39` — stores raw user-typed `Username` casing in cookie claims rather than the canonical DB username.
  - `src/MobileShop.Web/Pages/Products/CreatePhone.cshtml:388, 411` — interpolates `manufacturerId`/`modelId` into query strings without `encodeURIComponent`.
  - `MobileShop.Tests` — `dotnet test` warns about outdated `Microsoft.NET.Test.Sdk` (`VSTEST_ARTIFACTS_DIRECTORY environment variable was not found`).
  - `graphify-out/graph.json` — slightly behind commit `4e60aac` (built against an earlier commit).

### MS-058 — Adding a Customer or Seller Always Creates a New Person
- **Verification**: New. Confirmed by code.
- **Category**: Data Model
- **Location**: `PeopleDataService.cs` (`CreateCustomerAsync`/`CreateSellerAsync` ~296-345)
- **Root Cause**: A new `Person` is always inserted, although the model lets one person be both. Person reuse was planned (plan "Stage 9", 2026-11-10) and never built.
- **Impact**: Someone who sells to the shop and later buys has two records with separate phones and history. Duplicates aren't detected.
- **Fix**: Search by phone or national ID first and offer the existing person.

### MS-059 — The Concurrency Token Never Changes on SQLite
- **Verification**: New. Confirmed by code; SQLite generates no rowversion (EF Core docs).
- **Category**: Data Integrity
- **Location**: `src/MobileShop.Models/Entities/Base/BaseEntity.cs:9-10`
- **Root Cause**: `[Timestamp]` expects a database-generated value. Nothing sets it, so `TimeStamp` stays NULL and every concurrency check passes. Edit forms don't post it back either.
- **Impact**: Two tabs editing the same record: the last save wins silently.
- **Fix**: Set a new value on save and round-trip it through edit forms, or remove the attribute.

## 5. Suggested Order of Work
1. **Wrong data in normal use**: MS-046, MS-050, MS-040 with MS-047, MS-048, MS-004.
2. **Records and paper**: MS-049, MS-041, MS-005, MS-051, MS-052, MS-053, MS-054, MS-057.
3. **Input and validation**: MS-027, MS-029, MS-010, MS-011, MS-014, MS-024, MS-043, MS-044, MS-056.
4. **Everything else** as convenient. Per `AGENTS.md`, Medium and Low are notes and do not block.

## 6. Test Gaps
- A second-hand link where `Phone.Id` differs from `ProductId` (MS-046).
- There are no JavaScript tests: bulk pricing with mixed paid prices (MS-050), the Enter key (MS-027), Persian digits (MS-029).
- A buy and a sale in different months (MS-004); chart data on days 29-31 (MS-005).
- Re-entering a removed IMEI (MS-040); history after removing a customer (MS-041).
- Same model name in two categories (MS-002); editing notes and storage capacity (MS-051, MS-054).

## 7. Coverage Limits
- Reviewed: entities and mappings, DbContext and repositories, data services, the edit, bulk edit, list, sell, report, account and shop profile page models, the factor PDF, pickers and main scripts, startup and config.
- Only spot-checked: other `.cshtml` markup, `jalali-datepicker.js`, `create-glass-fits.js`, `distribution-shares.js`, `DatabaseMigrator`, `install.sh`, CI scripts, the test suite.
- Not reviewed: CSS and visual layout (nothing was rendered in a real browser) and the helper scripts (`check.sh`, `log.sh`, `log.ps1`).

## 8. Owner Decisions and Open Questions

Decided (2026-12-27):
- [x] **MS-004**: Profit is sell − buy, counted when the item is sold. Unsold stock shows no loss.
- [x] **MS-048**: Recorded sales must be reversible, for returns and for mistakes.
- [x] **MS-049**: The factor needs a notes section too.
- [x] **MS-055**: A past period's profit is shared only among people employed then.

Still open (deferred earlier):
- [ ] **MS-040**: Should the shop be able to buy back a phone it sold?
- [ ] **MS-045**: Is entering a device's RAM and internal storage a planned feature?
