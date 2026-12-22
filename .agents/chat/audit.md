# MobileShop Repository Bug Audit

- **Repository**: `https://github.com/migueljocode/MobileShop`
- **Commit**: `b3466f5` (code identical to `4e60aac`, the commit of the earlier audit)
- **Method**: static review only. Nothing was built, run or tested: `.agents/chatbot.md` forbids `dotnet` in the sandbox. Line numbers marked `~` are approximate.
- **CI evidence**: `Action: unavailable`
- **Verdict**: no Critical findings. The High findings should be fixed first.

## 1. Summary

| Severity | Count | IDs |
| --- | ---: | --- |
| Critical | 0 | |
| High | 6 | MS-002, MS-004, MS-005, MS-007, MS-040, MS-041 |
| Medium | 17 | MS-001, MS-006, MS-010, MS-011, MS-012, MS-013, MS-014, MS-015, MS-020, MS-024, MS-025, MS-027, MS-029, MS-042, MS-043, MS-044, MS-045 |
| Low | 22 | MS-003, MS-008, MS-009, MS-016, MS-017, MS-018, MS-019, MS-021, MS-022, MS-023, MS-026, MS-028, MS-030, MS-031, MS-032, MS-033, MS-034, MS-035, MS-036, MS-037, MS-038, MS-039 |

**Total 45**: 22 confirmed, 17 partly confirmed (see each note for what is wrong or unchecked), 6 new.

**Start with these**
1. MS-004: cost is counted twice across periodic profit reports.
2. MS-040: a removed phone's IMEI can never be entered again.
3. MS-041: removing a customer or seller hides history that still counts in profit.
4. MS-002: a same-named model in another category crashes the save.
5. MS-005 and MS-007: chart days disappear, and second-hand invoices lose specs.

**Money unit**: Toman (owner, 2026-12-22). Open questions are in section 8.

**Carried over from the earlier audit, not reproduced**: restore and build passed, 764/764 tests passed, 0 vulnerable packages. Those are that agent's local results.

**Intentional, not flagged** (`.agents/project.md`, README): plaintext Apple ID passwords; destructive development DB initialization; non-hardened auth with default credentials; API stubs throwing `NotImplementedException`; hiding a removed *sold* product's transactions (the UI warns).

## 2. High Severity

### MS-002 — `Model` Unique Index Omits `CategoryId`
- **Verification**: Confirmed. Also hit by `CreateAppleIdAsync`, which creates model "iPhone" under Apple in category `AppleId` and collides with a Phone-category "iPhone" (and vice versa). `BaseRepo.AddAsync` does not catch it, so the result is a 500.
- **Category**: Schema / Data Integrity
- **Location**:
  - `src/MobileShop.Models/Entities/Configuration/ModelConfiguration.cs:8-10`
  - `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs:1030-1035`
- **Root Cause**: `ModelConfiguration` enforces `HasIndex(m => new { m.ManufacturerId, m.Name }).IsUnique().HasFilter("IsDeleted = 0")`, omitting `CategoryId`. However, `CreateModelAsync` checks uniqueness on `ManufacturerId && CategoryId && Name`.
- **Impact**: Creating two models with the same manufacturer and name in different categories (e.g., a phone and a tablet/accessory sharing a name) passes the app check and crashes with a SQLite `UNIQUE constraint failed` error.
- **Fix**: Include `CategoryId` in the unique index: `new { m.ManufacturerId, m.CategoryId, m.Name }` with `.HasFilter("IsDeleted = 0")`.

### MS-004 — Profit & Loss Calculation & Trend Inconsistencies
- **Verification**: Confirmed. Worse than described: see the replacement text below.
- **Category**: Business Logic / Financial
- **Location**: `src/MobileShop.Services/DataServices/Dal/ReportsDataService.cs` (`GetProfitLossRowsAsync`, `GetProfitLossTrendAsync` ~91-131); `ProfitLossRowViewModel.cs:9`
- **Root Cause**:
  1. A product bought in month 1 and sold in month 2 shows `-cost` in the month-1 report (it has no sale in range, so "bought" is the buys in range) and `sale - all buy history` in the month-2 report. **The cost is charged twice across periodic reports.**
  2. The trend chart is cash-basis, so a bucket's value changes with the selected range.
  3. An unpriced buy (`FinishedPrice ?? 0L`) counts as zero cost.
  4. There is a dead glass branch and a stale soft-delete comment in `GetEarliestTransactionDateAsync`.
- **Impact**: Monthly profit does not add up to the profit for the whole period, so employee distribution based on it is wrong.
- **Fix**: Pick one basis. For profit, charge cost in the period of the sale only, and report unsold purchases separately. Flag unpriced rows. Use the same basis in the table and the chart.

### MS-005 — Gregorian vs. Jalali Calendar Mismatch & Monthly Chart Drops Days 29–31
- **Verification**: Confirmed. Days 29-31 are dropped and `currentIndex` can reach 4. The presets in both page models use Monday weeks and Gregorian month/year.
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

### MS-007 — Second-Hand Flag Strips All Hardware Specs from Printed Invoices
- **Verification**: Confirmed. The early-return order is as described.
- **Category**: Business Logic / Invoicing
- **Location**: `src/MobileShop.Services/DataServices/Dal/TransactionsDataService.cs:580-611`
- **Root Cause**: `GetProductExtras` uses an early-return `if` chain where `if (product.SecondHandProfile is not null)` (line 586) executes *before* `LaptopProfile`, `CableProfile`, `ChargerProfile`, `PowerBankProfile`, `PortableStorageProfile`, `HeadphoneProfile`, `CaseProfile`, `GlassProfile`, `CameraLensProtectorProfile`, `TabletProfile`, and `SmartWatchProfile`.
- **Impact**: Any second-hand non-phone device (laptop, tablet, smartwatch, headphone, accessory) prints an invoice missing all of its hardware specifications.
- **Fix**: Collect extras into a `List<(string, string)>` and append `SecondHandProfile.GetInvoiceExtras()` alongside the device-type profile's extras instead of returning early.

### MS-040 — Removing a Product Permanently Blocks Its IMEI or Apple ID Email
- **Verification**: New in this pass.
- **Location**: `ProductsDataService.cs` (`SoftDeleteProductAsync`/`SoftDeleteProductsAsync` ~640-683, `CreatePhoneAsync` ~1165); `PhoneConfiguration.cs`
- **Root Cause**: Removal soft-deletes only `Product`. The `Phone`/`AppleId` row stays live, so the duplicate check (`phones.AnyAsync(p => p.IMEI1 == imei1)`), the filtered unique index (on `Phone.IsDeleted`) and the Apple ID email check still match it.
- **Impact**: A phone removed by mistake, or removed and later received again, can never be re-entered. There is no restore.
- **Fix**: Soft-delete the profile rows with the product, or make the checks ignore profiles of removed products.
- **Related owner question**: buying back a *sold* phone also has no path. Should it?

### MS-041 — Removing a Customer or Seller Hides Their Transactions but Not Their Money
- **Verification**: New in this pass.
- **Location**: `PeopleDataService.cs` (`SoftDeleteCustomerAsync`/`SoftDeleteSellerAsync`); transaction queries in `TransactionsDataService.cs`; `ReportsDataService.cs`
- **Root Cause**: The only guard is the "Zone Mobile" name. Transaction queries reach the person through required navigations, and the global soft-delete filter turns those into inner joins. Profit & Loss does not join the person.
- **Impact**: Their transactions vanish from the list and dashboard and their details page returns 404, while the amounts stay in Profit & Loss. The prompt only says "Remove this customer?", with no warning. Derived from EF Core semantics; not executed.
- **Fix**: Block removal when transactions exist, or load history with `IgnoreQueryFilters` and label the person as removed.

## 3. Medium Severity

### MS-001 — Non-Atomic Double-Sell Race (TOCTOU) & Missing DB Uniqueness Constraint
- **Verification**: Confirmed. Lowered from High: needs two near-simultaneous requests in a single shop.
- **Category**: Concurrency / Data Integrity
- **Location**:
  - `src/MobileShop.Services/DataServices/Dal/TransactionsDataService.cs:354-382`
  - `src/MobileShop.Models/Entities/Configuration/TransactionConfiguration.cs:6-25`
- **Root Cause**: `RecordSellAsync` reads existing transactions for `input.ProductId`, checks `.Any(t => t.Direction == TransactionDirection.Sell)` in memory, and then inserts a new `Transaction` without a database transaction or unique constraint. `TransactionConfiguration` has no partial unique index on `ProductId` where `Direction = Sell AND IsDeleted = 0`.
- **Impact**: Two concurrent sell requests (e.g., double-click or two open tabs) can both pass the check and sell the same device twice, corrupting inventory status, invoices, and Profit & Loss totals.
- **Fix**: Add a SQLite partial unique index on `Transactions(ProductId)` with filter `"Direction = 1 AND IsDeleted = 0"` (matching the enum backing value of `Sell`) via a new migration, and catch `DbUpdateException` in `RecordSellAsync` to return a clean validation failure.

### MS-006 — Dashboard "In Stock" Counts Include Already-Sold Phones & Apple IDs
- **Verification**: Confirmed. Lowered from High (display only). The counts also include **removed** products, because removal soft-deletes only `Product`, not the `Phone`/`AppleId` row. `GetRecentTransactionsAsync` loads everything, then takes 20.
- **Category**: Business Logic / Inventory
- **Location**:
  - `src/MobileShop.Services/DataServices/Dal/HomeDataService.cs:15-22`
  - `src/MobileShop.Web/Pages/Index.cshtml:22, 34`
- **Root Cause**: `GetStockAsync()` calls `await phones.CountAsync()` and `await appleIds.CountAsync()` with no check for existing `Sell` transactions — unlike `PhonesSecondHandAvailable` immediately beside them (lines 19–21). Yet the dashboard labels them `"Phones in stock"` and `"Apple IDs in stock"`.
- **Impact**: Dashboard stock counts permanently overstate available inventory by counting every sold phone and Apple ID.
- **Fix**: Filter both counts with `!p.ProductNavigation.Transactions.Any(t => t.Direction == TransactionDirection.Sell)` (or rename the cards if total historical count is intended).

### MS-010 — Empty Model Filter Dropdowns & Substring Name Filtering on Products Index
- **Verification**: Confirmed. Also: `glass` and `appleid` map to category `Phone`, so their model filter lists the wrong models.
- **Category**: Business Logic / Filtering
- **Location**: `src/MobileShop.Web/Pages/Products/Index.cshtml.cs:134-138, 255-271`
- **Root Cause**:
  1. `GetCategoryName` returns `"Smart Watch"` (line 261), `"Power Bank"` (line 265), and `"Portable Storage"` (line 266) **with spaces**, whereas `ProductsDataService` creates those categories as `"SmartWatch"`, `"PowerBank"`, and `"PortableStorage"` (no spaces).
  2. Lines 134–138 filter Manufacturer and Model by `row.Name.StartsWith(manufacturerName)` and `row.Name.Contains(modelName)` instead of matching `ManufacturerId` / `ModelId`.
- **Impact**: The Model filter dropdown is **always empty** for Smart Watches, Power Banks, and Portable Storage. Substring filtering produces false matches (e.g., `"Mi"` matches `"Microsoft"`, `"15"` matches `"15 Pro Max"`) and fails for Apple IDs where `row.Name` is the customer's name.
- **Fix**: Return exact DB category names (`"SmartWatch"`, `"PowerBank"`, `"PortableStorage"`) and filter rows by `ManufacturerId` and `ModelId` (shared via constants).

### MS-011 — Unbounded Batch Creation `Count` Enables Memory Exhaustion
- **Verification**: Confirmed.
- **Category**: Validation / DoS
- **Location**:
  - `src/MobileShop.Models/ViewModels/Web/BindModels/CreateCaseInputModel.cs`
  - `CreateChargerInputModel.cs`, `CreateGlassInputModel.cs`, `CreateHeadphoneInputModel.cs`, `CreatePortableStorageInputModel.cs`, `CreatePowerBankInputModel.cs`, `CreateCableInputModel.cs`, `CreateCameraLensProtectorInputModel.cs`
  - `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs:1581-1615`
- **Root Cause**: All 8 batch-creation models use `[Range(1, int.MaxValue)] public int Count { get; set; } = 1;` and services allocate `new List<Product>(input.Count)` with no upper bound.
- **Impact**: Submitting an extreme `Count` (e.g., `10_000_000`) crashes the web host with `OutOfMemoryException` or stalls SQLite.
- **Fix**: Cap `Count` at a realistic ceiling (e.g., `[Range(1, 500)]`) in both BindModels and service methods.

### MS-012 — Glass Compatibility Category Mismatch Between Create and Edit/BulkEdit
- **Verification**: Confirmed. Case compatibility is Phone-only on create, so this applies to glass.
- **Category**: Business Logic / Product Editing
- **Location**:
  - `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs:1373, 1821, 2430`
  - `src/MobileShop.Web/Pages/Products/Edit.cshtml.cs:152`
  - `src/MobileShop.Web/Pages/Products/BulkEdit.cshtml.cs:280`
- **Root Cause**: `CreateGlassesAsync` accepts `"Phone" or "Tablet" or "SmartWatch"` compatible models, but `UpdateProductAsync:1821` and `BulkUpdateProductsAsync:2430` restrict fits to `"Phone"` only. Both Edit PageModels also call `GetModelsAsync(manufacturer.Id)` (defaults to `"Phone"`).
- **Impact**: Any glass created for a Tablet or SmartWatch cannot be edited or bulk-edited without stripping its compatibility or failing validation.
- **Fix**: Use the same allowed category set (`Phone`, `Tablet`, `SmartWatch`) in `UpdateProductAsync`, `BulkUpdateProductsAsync`, `Edit.cshtml.cs`, and `BulkEdit.cshtml.cs`.

### MS-013 — `GetDetailsAsync` Missing Profile Null-Guards & Inconsistent Details Output
- **Verification**: Partly confirmed. Missing profile predicates and unformatted `ExpirationDate` confirmed. A 500 occurs only where the projection reads a non-nullable member through a missing profile; not every branch was checked.
- **Category**: Error Handling / Data Integrity
- **Location**: `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs:695, 712, 742, 755-779, 807, 836-866`
- **Root Cause**:
  1. Missing `product.<Type>Profile != null` predicate for 9 of 13 product types — mismatched `(id, type)` parameters dereference null profiles and throw HTTP 500.
  2. Line 807 (`case`) omits `.Where(fit => !fit.IsDeleted)`, displaying removed compatible models.
  3. Lines 712 (`glass`) and 742 (`appleid`) format `ExpirationDate` with default `ToString()` (includes time) instead of `ToString("d")`.
  4. `Phone.Notes` is omitted from `GetDetailsAsync` (lines 836–866) and `Products/Index.cshtml.cs` even though `UpdateProductAsync` saves it.
- **Fix**: Guard every type branch with `product.<Type>Profile != null` (return `null` -> 404 on mismatch), filter `!fit.IsDeleted` for cases, standardize date formatting, and expose `Phone.Notes`.

### MS-014 — Single-Product Edit Cannot Clear Fields & Disables IMEI Regex Validation
- **Verification**: Partly confirmed. **The IMEI-regex claim is wrong.** `UpdateProductAsync` re-validates with `Validator.TryValidateObject`, and `EditProductInputModel` has a 15-digit regex. The rest is confirmed; colour cannot be cleared either.
- **Category**: Business Logic / Validation
- **Location**:
  - `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs:1859-1889`
  - `src/MobileShop.Web/Pages/Products/Edit.cshtml.cs:81-89`
- **Root Cause**:
  1. `UpdateProductAsync` cannot clear `IMEI2`, `PartNumberId`, `GpuId`, or `Guarantee` in single-product edit, does not update `SupportsDualSim`/`SupportsEsim`, and does not check duplicate `IMEI1` before calling `SaveChangesAsync`.
  2. `Edit.cshtml.cs:81-82` removes `ModelState` for `Product.IMEI1` and `Product.IMEI2` (erasing `[RegularExpression(@"^[0-9]{15}$")]`) and only checks `Length != 15` — accepting letters or spaces!
  3. `Edit.cshtml.cs` trusts posted `Product.Type` for dropdowns and redirects.
- **Fix**: Support explicit clearing of nullable fields, update SIM flags, pre-check duplicate `IMEI1`, validate `Regex`/digits-only for IMEIs in `Edit.cshtml.cs`, and derive `Type` from the database row.

### MS-015 — Incomplete Validation Across Product Creation & Edit Models
- **Verification**: Partly confirmed. Unchecked `CpuId`/`GpuId` confirmed. The Tablet and Laptop input models have no `ColorId` at all, so the issue is a missing field rather than an ignored one. Other items not re-checked.
- **Category**: Validation
- **Location**:
  - `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs:1458-1464, 2951-2974`
  - `src/MobileShop.Models/ViewModels/Web/BindModels/EditProductInputModel.cs`
  - `src/MobileShop.Models/ViewModels/Web/BindModels/BulkEditProductsInputModel.cs`
  - `CreateCableInputModel.cs`, `CreateChargerInputModel.cs`, `CreateHeadphoneInputModel.cs`, `CreatePhoneInputModel.cs`, `CreatePortableStorageInputModel.cs`, `CreatePowerBankInputModel.cs`, `CreateTabletInputModel.cs`, `CreateCameraLensProtectorInputModel.cs`
- **Root Cause**:
  - `CreateLaptopAsync`/`CreateDeviceAsync` do not verify `CpuId`/`GpuId` exist, ignore `ColorId` on Tablet/SmartWatch/Laptop creation, and omit `GuaranteeExpiry` (2000–2100) and `TestPeriodDays >= 0` checks.
  - `EditProductInputModel` and `BulkEditProductsInputModel` lack `[Range]` attributes on `DisplaySize`, `CableLength`, `Wattage`, `PortCount`, `CapacityMah`, `MaxWattage`, and `Speed`.
  - `[Required]` on non-nullable `int` IDs (`ManufacturerId`, `ModelId`, `GlassManufacturerId`) does not reject `0`; `CreateCableInputModel.Length` permits `0` and `Connector1Id`/`Connector2Id` have no `[Range(1, int.MaxValue)]`.
- **Fix**: Add `[Range(1, int.MaxValue)]` on required FK IDs, enforce positive/valid ranges on numeric hardware specs across both BindModels and services, and verify `CpuId`/`GpuId` existence before insert.

### MS-020 — Fragile Magic-Name Coupling to `"Zone Mobile"` Across People & Shop Services
- **Verification**: Confirmed. Item 4 is the one users hit: saving a customer or seller **without changes** reports "could not be updated".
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

### MS-024 — Transaction Validation, Null-Guard, Sell Dropdown & Factor Cap Bugs
- **Verification**: Confirmed.
- **Category**: Business Logic / Transactions
- **Location**:
  - `src/MobileShop.Services/DataServices/Dal/TransactionsDataService.cs:319-392, 411-436`
  - `src/MobileShop.Web/Pages/Transactions/Sell.cshtml.cs:20-45`
  - `src/MobileShop.Web/Pages/Transactions/Index.cshtml.cs:84, 460-509`
- **Root Cause**:
  1. `RecordSellAsync` does not check that `input.CustomerId` exists and is live before insert (raw FK `DbUpdateException`).
  2. `BuildInvoice` accesses `PersonNavigation` without null-checking (unlike `SelectListRowsAsync`).
  3. `Sell.cshtml.cs` calls `LoadSelectionsAsync()` *before* `RecordSellAsync(Input)`, so when `saveAndAddAnother == false` the just-sold product remains in the dropdown on the confirmation page (and there is no PRG redirect).
  4. `Transactions/Index.cshtml.cs:84` does not whitelist `direction` (`"all"`, `"buy"`, `"sell"`).
  5. `GenerateListFactorPdfAsync` falsely reports selected IDs outside the `take` cap (max 500) as `"no longer exist"`.
- **Fix**: Validate `CustomerId` existence in `RecordSellAsync`, null-guard `PersonNavigation`, reload selections *after* save (or use PRG), whitelist `direction`, and query selected IDs directly by ID list without the list `take` cap.

### MS-025 — Hardcoded Shop Identity & Mismatched Header/Footer on PDFs
- **Verification**: Confirmed.
- **Category**: UI / Invoicing / Privacy
- **Location**: `src/MobileShop.Services/PDF/Configuration/QuestPdfGenerator.cs:14-16, 116, 121-128, 426, 447, 456, 470, 479`
- **Root Cause**:
  1. Header address (lines 121–125) reads `_settings.ShopAddress`, while header shop name (line 116) and footer contact block (`RenderFactorContactLines`, lines 447, 456, 470) hardcode `"موبایل زون"`, `"۰۹۱۱۵۰۰۹۱۰۹"`, `"گنبدکاووس٬ خیابان طالقانی شرقی٬ طالقانی دوم ٬ زون موبایل"`, and `"@zonemobile.ir"`. Editing Shop Profile leaves mismatched details on printed invoices.
  2. Line 426 hardcodes `"گوشی"` ("phone") in receipt confirmation terms even for accessories or purchases.
  3. Line 479 contains a Persian grammar typo (`"قبل از تغییرات قیمت را بررسی فرماید"` — likely missing `"خرید"` / `"ترک محل"`).
- **Fix**: Source all invoice header/footer shop fields from `PdfSettings`/`ShopProfileView`, use generic `"کالا"` / `"مورد معامله"` instead of `"گوشی"`, and proofread line 479.

### MS-027 — Global Enter-Key Handler Collides with Custom Combobox & Money Parser Loses Precision/Sign
- **Verification**: Confirmed.
- **Category**: UI / JavaScript
- **Location**:
  - `src/MobileShop.Web/wwwroot/js/site.js:5-8, 217-221, 277-310`
  - `src/MobileShop.Web/wwwroot/js/combobox.js:191-194`
- **Root Cause**:
  1. `site.js:277-310` listens globally for `Enter` and clicks the form's first submit button without checking `if (event.defaultPrevented) return;`. Meanwhile, `combobox.js:191-194` calls `event.preventDefault()` (without `stopPropagation()`), so pressing Enter to open or choose a combobox option immediately submits the surrounding form.
  2. `site.js:5-8` (`parseMoneyInput`) strips `-` (silently turning negative inputs positive) and converts to IEEE-754 `Number` (losing precision above `Number.MAX_SAFE_INTEGER`).
  3. `site.js:217-221` only strips spaces on submit for `moneyInputs` captured at `DOMContentLoaded` (missing dynamically injected modal inputs).
- **Fix**: Guard `site.js:278` with `if (event.defaultPrevented) return;`, avoid submitting destructive forms on Enter, preserve `-` or reject negative input explicitly, and strip spaces using a live delegated selector on `submit`.

### MS-029 — Persian/Arabic Digits in a Date Cause a 500; Missing Range and Label Guards
- **Verification**: Confirmed. **Root cause was wrong, and the effect is worse.** See the replacement text below.
- **Category**: Localization / Error Handling
- **Location**: `src/MobileShop.Models/Extensions/JalaliDateExtensions.cs` (`ShamsiDatePattern`, `TryParseJalali`, `LooksLikeJalaliDate`); `src/MobileShop.Web/Infrastructure/JalaliDateTimeModelBinder.cs`
- **Root Cause**: The server regexes use `\d` without `RegexOptions.ECMAScript`, so they **match** Persian and Arabic digits. The captured text then goes to `int.Parse(..., CultureInfo.InvariantCulture)`, which accepts only ASCII digits and throws `FormatException`. The parse is outside the `try` in `TryParseJalali`, and the binder does not catch it.
- **Impact**: Typing `۱۴۰۵/۰۷/۱۸` into a date field, or passing it in a query string, should return HTTP 500 instead of a validation message. This follows from .NET semantics and was not executed.
- **Also (from the earlier audit, not re-checked)**: unguarded `AddJalaliMonths`/`Years` bounds, `Hour` labels without a date, no `From > To` validation.
- **Fix**: Normalize Persian and Arabic digits to ASCII before matching (server, and client for convenience), and add a test.

### MS-042 — Editing a Case's Compatible Phones Does Not Update Its Derived Model Name
- **Verification**: New in this pass.
- **Location**: `ProductsDataService.cs` (create ~1598; single edit `case "Case"` ~1948; bulk edit ~2588)
- **Root Cause**: Create names the model from the compatible phones plus " Case". Both edit paths only sync the fits. Glass and Camera Lens Protector also move to a renamed model.
- **Impact**: After an edit, the case's name lists the old phones.
- **Fix**: Apply the same `ResolveOrCreateDerivedModelAsync` step to cases.

### MS-043 — IMEI2 Is Never Checked for Uniqueness
- **Verification**: New in this pass.
- **Location**: `ProductsDataService.cs` (`CreatePhoneAsync` ~1165-1228, `UpdateProductAsync` ~1874)
- **Root Cause**: Only `IMEI1` is checked. `IMEI2` may equal `IMEI1`, or another phone's `IMEI1` or `IMEI2`.
- **Impact**: Two devices can carry one IMEI, so lookups and invoices become ambiguous.
- **Fix**: Check both fields against both columns.

### MS-044 — A Sale Can Be Dated Before the Purchase
- **Verification**: New in this pass.
- **Location**: `TransactionsDataService.RecordSellAsync` (~319-392)
- **Root Cause**: Only future dates are rejected.
- **Impact**: Impossible history, and a profit can land in a period before its cost.
- **Fix**: Reject a sale date earlier than the product's latest buy date.

### MS-045 — The App Has No Way to Record a Device's RAM or Internal Storage
- **Verification**: New in this pass.
- **Location**: `Entities/DeviceSpec.cs`; written only by `SampleDataInitializer`
- **Root Cause**: No create or edit service writes `DeviceSpec`, and the phone, tablet and laptop create models have no RAM field. Invoices and spec keys read it.
- **Impact**: Devices entered in the app never show RAM or storage, only seeded sample data does.
- **Fix**: **Owner decision** first: if this is a planned feature, record it in `TODO.md` instead of treating it as a bug.

## 4. Low Severity

### MS-003 — Toman Amounts Carry Rial Names; `long` Sums Can Overflow
- **Verification**: Partly confirmed. **Owner answered (2026-12-22): all prices are in Toman.** So the UI is right and there is no 10x conversion error. Lowered from Medium.
- **Location**: `MoneyExtensions.cs` (`ToIrr`, XML docs); `MoneyLimit.cs` (`MaxRials`); `README.md:170`; `.agents/project.md:19`; migration `20261002060000_UseIntegerRialMoney`
- **Root Cause**: Names and docs say Rials for Toman values. `MaxRials` is `long.MaxValue`, so adding large valid amounts can wrap negative.
- **Impact**: A future contributor may add a 10x conversion. Overflow needs unrealistic input.
- **Fix**: Rename `ToIrr`/`MaxRials` and correct the docs to Toman (leave the applied migration's name), and set a realistic maximum.

### MS-008 — Missing Security Middleware, Cookie Policy, & Sensitive Cache Headers
- **Verification**: Partly confirmed. Production returns a blank 500, so no error detail leaks. HSTS and cookie policy are optional hardening, given `project.md`. `no-store` on credential responses is still worth adding.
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
- **Impact**: Unhandled exceptions leak raw errors or fail silently in production; auth cookies may traverse HTTP when deployed behind a reverse proxy without forwarded-proto/secure cookie config; browsers/proxies may cache plaintext Apple ID credentials.
- **Fix**: Add `UseExceptionHandler("/Error")`, `UseHsts()` (when behind HTTPS), `AllowAnonymousToPage("/Error")`/`"/Privacy"`, `Cookie.SecurePolicy` (configurable for TLS termination vs. localhost), and `[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]` on credential-bearing endpoints.

### MS-009 — Broken Production Smoke Test Assertions
- **Verification**: Partly confirmed. The assertions are stale, but no workflow or script calls `production-smoke.sh` (`release.yml` runs `publish-smoke.sh` and `installer-smoke.sh`). Fix or delete it.
- **Category**: CI / Release Verification
- **Location**: `.github/scripts/production-smoke.sh:185-201`
- **Root Cause**: The script still checks for legacy UI strings that no longer exist in `src/MobileShop.Web/Pages/` (verified 0 grep hits):
  - Line 186 greps for `"IRR"` (UI now displays `"Toman"`).
  - Lines 190–191 and 197–198 grep for `text-bg-secondary">Sold` and `text-bg-success">Available` (UI now uses `status-chip--sold` / `status-chip--available`).
- **Impact**: Running `production-smoke.sh` will always fail on current `main`, masking real regressions in production startup and filtering.
- **Fix**: Update the smoke test assertions to check `"Toman"` and the current `status-chip` markup (or stable `data-` test attributes).

### MS-016 — `DatabaseMigrator` Incomplete Schema Fingerprint, Empty Directory Fallback & Connection String Interpolation
- **Verification**: Partly confirmed. The fingerprint gap is real. The "empty directory fallback" item is **wrong** in practice (`Path.Combine("", file)` is fine). `-journal` and connection-string points are minor.
- **Category**: Schema / Migrations / Reliability
- **Location**:
  - `src/MobileShop.Dal/Initialization/DatabaseMigrator.cs:253-278, 281-315`
  - `src/MobileShop.Services/ServiceCollectionExtensions.cs:52`
  - `src/MobileShop.Dal/EfStructures/AppDbContextFactory.cs:10`
- **Root Cause**:
  1. `ReadSchemaFingerprint` only compares table names, column name/type/`notnull`/`pk`, and index names — ignoring foreign keys, indexed columns, index uniqueness, default values, and check constraints.
  2. `Path.GetDirectoryName("MobileShop.db")` returns `""` (not `null`), so `?? Path.GetTempPath()` never triggers.
  3. `DeleteDatabaseFiles` ignores SQLite rollback journal files (`-journal`).
  4. All three files build SQLite connection strings via raw interpolation (`$"Data Source={databaseFile};..."`), which breaks if a directory path contains `;`.
- **Fix**: Expand `ReadSchemaFingerprint` to inspect `pragma_foreign_key_list`, `pragma_index_list` (`unique`), `pragma_index_info`, `dflt_value`, and table SQL check constraints; check `string.IsNullOrEmpty(dir)`; delete `-journal`; use `SqliteConnectionStringBuilder`.

### MS-017 — `PowerBankPort` Missing Soft-Delete Index Filter & `BaseRepo.Delete` Over-Marks Graph
- **Verification**: Confirmed. Low impact: bulk update hard-removes ports.
- **Category**: Schema / Data Integrity
- **Location**:
  - `src/MobileShop.Models/Entities/Configuration/PowerBankPortConfiguration.cs:12-13`
  - `src/MobileShop.Dal/Repo/BaseRepo.cs:69-74, 170-175`
- **Root Cause**:
  1. `PowerBankPortConfiguration` sets `.IsUnique()` on `{ port.PowerBankId, port.PortNumber }` without `.HasFilter("IsDeleted = 0")`, unlike all other unique indexes in the model.
  2. `BaseRepo.Delete`/`DeleteAsync` sets `entity.IsDeleted = true` and calls `Table.Update(entity)`, which marks the entire reachable navigation graph as `Modified` if the entity was loaded with includes.
- **Fix**: Add `.HasFilter("IsDeleted = 0")` to the `PowerBankPort` unique index, and prefer attaching only `IsDeleted` modification (`Entry(entity).Property(e => e.IsDeleted).IsModified = true`) when already tracked or updating without cascading graph state.

### MS-018 — Employee Share Percentage TOCTOU Race Allows Sum > 100%
- **Verification**: Confirmed.
- **Category**: Concurrency / Financial
- **Location**: `src/MobileShop.Services/DataServices/Dal/ReportsDataService.cs:217-410`
- **Root Cause**: `UpdateEmployeeSharesAsync`, `CreateEmployeeAsync`, and `UpdateEmployeeAsync` read active employees' `SharePercent`, verify `sum <= 100`, and write outside a serializable transaction or DB lock.
- **Impact**: Concurrent edits can push total active shares past 100%, causing `DistributionCalculator.Calculate` to throw `InvalidOperationException` and break the Profit & Loss Distribution tab.
- **Fix**: Wrap share-mutation reads and writes in a SQLite `BEGIN IMMEDIATE` transaction and re-verify the sum before committing.

### MS-019 — Unsynchronized In-Place Mutation of Singleton `IOptions<PdfSettings>.Value`
- **Verification**: Confirmed. The code comments say the mutation is deliberate; only the thread safety is open.
- **Category**: Concurrency / Thread Safety
- **Location**: `src/MobileShop.Services/DataServices/Dal/ShopProfileDataService.cs:113-123`
- **Root Cause**: `ApplyToPdfSettings` directly overwrites `Name`, `Address`, `Phone`, and `Instagram` on the singleton `IOptions<PdfSettings>.Value` instance while concurrent PDF requests read from it.
- **Impact**: Data race / torn invoice headers (e.g., new shop name paired with old address/phone) when editing Shop Profile while PDFs are being generated.
- **Fix**: Pass an immutable `ShopProfileView` snapshot into `IPdfGenerator` per render, or swap an immutable snapshot reference atomically via `Interlocked`/`volatile`.

### MS-021 — `SampleDataInitializer.ClearData` Omits Tables & `sqlite_sequence` Can Throw
- **Verification**: Partly confirmed. The omitted tables are confirmed. `ClearData` has no caller in the running app. The `sqlite_sequence` throw was not executed.
- **Category**: Data Integrity / Seeding
- **Location**: `src/MobileShop.Dal/Initialization/SampleDataInitializer.cs:11-51, 122-128`
- **Root Cause**:
  1. `ClearData` never clears `Connectors`, `Cpus`, `Gpus`, or `ShopProfiles`.
  2. Line 47 executes `DELETE FROM sqlite_sequence` unconditionally, which throws `no such table: sqlite_sequence` on an empty migrated DB that has never had an autoincrement insert.
  3. `SeedIfEmpty` only checks `!context.People.Any()` rather than ensuring a `User` exists.
- **Fix**: Add the missing `ClearSet` calls in FK-safe order, guard `sqlite_sequence` deletion with an existence check, and ensure admin seeding checks `Users`.

### MS-022 — `ProductSpecExtensions.ToSpecKey` Grouping Bugs
- **Verification**: Partly confirmed. PowerBank connectors and `AppleIdProfile` are missing from the key. The missing `!IsDeleted` is probably harmless, because the global query filter applies to includes.
- **Category**: Business Logic / Invoicing
- **Location**: `src/MobileShop.Models/Extensions/ProductSpecExtensions.cs:16-33, 90-98`
- **Root Cause**:
  1. Lines 30–31 omit `!fit.IsDeleted` on `GlassProfile` and `CaseProfile` (present on `CameraLensProtectorProfile` at line 32).
  2. `PowerBankSegments` (lines 90–98) omits `powerBank.Ports` connector IDs (two power banks with different port types collapse into one invoice line).
  3. `ToSpecKey` omits `AppleIdProfile`, causing distinct Apple IDs sharing model/color to merge on a general factor.
- **Fix**: Filter `!fit.IsDeleted` on all fit collections, include sorted `ConnectorId`s for `PowerBank.Ports`, and include `AppleIdProfile.Id` or `Email` in the spec key.

### MS-023 — Account Service Rename Lockout, Trimming, Policy & Log Injection Risks
- **Verification**: Partly confirmed. `GetAdminUsernameAsync` has no callers, so the rename-lockout item is dead code. The username trim mismatch is real, and the Profile page enforces a 6-character minimum.
- **Category**: Security / Business Logic
- **Location**: `src/MobileShop.Services/DataServices/Dal/AccountDataService.cs:23-24, 66-89, 118-140`
- **Root Cause**:
  1. `GetAdminUsernameAsync` hardcodes `UsernameEquals("admin")` — returns `null` if the admin renames their username.
  2. `ValidateCredentialsAsync` does not trim `username` (whereas `ChangeCredentialsAsync` trims `newUsername`).
  3. `ChangeCredentialsAsync` enforces no password length/complexity in the service layer (only Web `ProfileModel` checks `MinimumLength = 6`).
  4. `UsernameEquals` relies on culture-sensitive `.ToLower()` (and SQLite `LOWER()` is ASCII-only).
  5. Lines 78 and 84 log untrusted `username` verbatim into the plain-text rolling log file (`app-.log`), allowing log-line/newline injection.
- **Fix**: Query the active user by `Id` or current claim rather than hardcoded `"admin"`, trim usernames on login, enforce minimum password policy in `ChangeCredentialsAsync`, sanitize/strip CR/LF from logged usernames, and use normalized uppercase/ASCII comparison columns if case-insensitive Unicode usernames are needed.

### MS-026 — `ProductCreateRegistry` Duplicate Keys & Missing Product Types in Create Modal
- **Verification**: Confirmed.
- **Category**: UI / Functionality
- **Location**:
  - `src/MobileShop.Web/Pages/Shared/ProductCreateRegistry.cs:16-25`
  - `src/MobileShop.Web/wwwroot/js/product-create-modal.js:9-21`
- **Root Cause**: `ProductCreateRegistry.cs` initializes `"cable"`, `"charger"`, `"powerbank"`, `"portablestorage"`, and `"case"` **twice** (lines 16–20 and 21–25). Both the C# registry and `product-create-modal.js` **omit `"headphone"` and `"cameralensprotector"`**.
- **Impact**: Headphones and Camera Lens Protectors are missing from the quick-create product modal (only 11 of 13 types supported).
- **Fix**: Remove the duplicate dictionary entries and add `headphone` and `cameralensprotector` to both `ProductCreateRegistry.cs` and `product-create-modal.js`.

### MS-028 — Production Config Defaults, `Login.OnGet` ReturnUrl & Data Protection Key Ring
- **Verification**: Partly confirmed. The `returnUrl` item is not exploitable: `OnPost` checks `IsLocalUrl`.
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
- **Verification**: Confirmed.
- **Location**: `src/MobileShop.Web/Pages/People/EditCustomer.cshtml.cs:15-18, 25-37`, `EditSeller.cshtml.cs:16-19, 25-37`
- **Details**: `OnGetAsync` splits `details.Name` on the first space (`Split(' ', 2)`), turning e.g. `"Mohammad Ali Rezaei"` into `FirstName="Mohammad"`, `LastName="Ali Rezaei"`. `OnPostAsync` also omits `BackId = id` when returning `Page()` on validation/update error, leaving Cancel/Back links pointing to `id=0`.
- **Fix**: Expose `FirstName` and `LastName` separately on the details view models and set `BackId = id` in `OnPostAsync`.

### MS-031 — Minor UI Text, Unit & Error-Banner Defects
- **Verification**: Partly confirmed. The delete-count item was re-checked; the other items were not.
- **Location**:
  - `src/MobileShop.Web/Pages/Products/Details.cshtml.cs:24-28` — writes delete failure message into `SuccessMessage`.
  - `src/MobileShop.Web/Pages/Index.cshtml:160` — prints `"Finished price (Toman): @transaction.FinishedPrice.ToIrr()"`, resulting in a double unit (`"Finished price (Toman): ... Toman"`).
  - `src/MobileShop.Web/Pages/Index.cshtml.cs:185` — omits `" m"` unit on Cable length (unlike invoices).
  - `src/MobileShop.Web/Pages/Products/Index.cshtml.cs:153-163` — builds `SuccessMessage` from `distinctIds.Count` rather than the count actually soft-deleted by `SoftDeleteProductsAsync`.
- **Fix**: Use an `ErrorMessage` TempData property, drop duplicate `"Toman"` via `ToGroupedDigits()`, append `" m"`, and return the actual deleted count from `SoftDeleteProductsAsync`.

### MS-032 — Minor JavaScript & Client UX Edge Cases
- **Verification**: Partly confirmed. The `console.log` was re-checked; the other items were not.
- **Location**:
  - `src/MobileShop.Web/wwwroot/js/profit-loss-chart.js:60, 158` — leftover `console.log('Chart data:', ...)` in production; `tickLabels[index] || this.getLabelForValue(value)` defeats intentionally blank tick labels.
  - `src/MobileShop.Web/wwwroot/js/create-product-pricing.js:40, 57-61, 64, 78, 81, 97` — blanks profit inputs when `finished < price` (loss case) and uses `Math.floor` on floating-point percentages (can be off by 1 unit on IEEE-754 rounding like `199999.99999999997`).
  - `src/MobileShop.Web/wwwroot/js/create-glass-fits.js:122, 250` — uses `window.alert(error.message)` and calls `response.json()` unconditionally (throws JSON parse error on non-JSON HTTP error pages).
  - `src/MobileShop.Web/wwwroot/js/person-picker.js:172`, `product-create-modal.js:178` — parse `response.json()` unconditionally on error responses.
  - `src/MobileShop.Web/wwwroot/js/product-picker.js:225, 297-300` — populates `typeFilter` only from the initially rendered capped catalog; reads `typeFilter.value` without null-guard at line 225.
  - `src/MobileShop.Web/wwwroot/js/jalali-datepicker.js:201-203` — month nav does not clamp `state.jy` to `[MIN_YEAR, MAX_YEAR]`.
  - `src/MobileShop.Web/wwwroot/js/combobox.js:18, 184-189` — unescaped CSS attribute selector in `findLabel` and `Home`/`End` can land on disabled options.

### MS-033 — `install.sh` Checksum Fallback, Journal Handling & Rollback Gaps
- **Verification**: Partly confirmed. The unverified `--archive` install and `-wal`/`-shm`-only cleanup were re-checked.
- **Location**: `src/MobileShop.Scripts/Bash/install.sh:1453-1460, 1515, 1697-1706, 1874-1877, 2140`
- **Details**:
  - Lines 1453–1460 (stdin self-download): if `checksums` file exists but has no entry for `install.sh`, skips verification instead of aborting.
  - Lines 1697–1706 (`--archive`): warns and proceeds when no checksum is present or the archive is missing from a sidecar `checksums.txt`.
  - Lines 1515 (`restore_backup_file`) & 2140 (`cmd_adopt`): check/delete `-wal`/`-shm` but ignore `-journal`.
  - Lines 1874–1877 (rollback on post-migration health failure): restores the DB backup and switches `current` back to `INST_TAG`, but does not revert the launcher script installed at line 1852.

### MS-034 — Lookup Deduplication, Orphan Rows, IMEI TOCTOU & Price Clamping
- **Verification**: Partly confirmed. IMEI TOCTOU and Apple orphan rows confirmed. The negative-price clamp is not reachable from the web (`Range >= 0`).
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

### MS-035 — Inconsistent Apple ID Display Name & People Transaction Counts
- **Verification**: Confirmed.
- **Location**:
  - `ProductsDataService.cs:135-139, 533-538, 625`
  - `TransactionsDataService.cs:70-72, 107, 249`
  - `HomeDataService.cs:31`
  - `PeopleDataService.cs` (list vs. details)
- **Details**: Apple ID `Name` renders differently across 5 places: buyer name/`"N/A"` (`GetInventoryRowsAsync`, `SearchInventoryAsync`), `Manufacturer Model` (`GetSecondHandRowsAsync`, `TransactionsDataService.GetDetailsAsync`, `HomeDataService.GetRecentTransactionsAsync`), `string.Empty` (`GetSelectableProductsAsync`), and `ShopLabels.AppleIdProduct` (`SelectListRowsAsync`). In `PeopleDataService`, list views count raw transactions while detail views deduplicate by `ProductId`.

### MS-036 — Unbounded In-Memory Loads, 13-Query Fan-Outs & N+1 Loops
- **Verification**: Confirmed.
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
- **Verification**: Partly confirmed. The `DistributionCalculator` namespace was re-checked.
- **Location**:
  - `src/MobileShop.Services/Logging/Settings/DistributionCalculator.cs` (misplaced under `Logging.Settings` namespace)
  - `src/MobileShop.Services/DataServices/Dal/TransactionsDataService.cs` (`BuildInvoice` runs synchronous EF `FirstOrDefault` wrapped in `Task.FromResult`)
  - `src/MobileShop.Services/ServiceCollectionExtensions.cs:55` (suppresses `RelationalEventId.NonTransactionalMigrationOperationWarning`)
  - `src/MobileShop.Services/Logging/Configuration/LoggingsConfiguration.cs:29-44` (creates Serilog `Logger` without host-managed disposal via `UseSerilog()`, risking dropped buffered entries on shutdown)

### MS-038 — `MakeProductAndBuyPricesNullable.Down` Coerces NULL Prices to `0`
- **Verification**: Confirmed.
- **Location**: `src/MobileShop.Dal/Migrations/20261216185328_MakeProductAndBuyPricesNullable.cs:59-77`
- **Details**: Rolling back the migration sets `defaultValue: 0L`, silently turning previously unknown/unpriced items into `0`. Add a pre-rollback guard or document the data loss before down-migration.

### MS-039 — Minor Code Quality & Tooling Findings
- **Verification**: Partly confirmed. The graph is stale, and `CreatePhone.cshtml` interpolates unencoded ids (numeric, so harmless). The test SDK warning was not checked.
- **Location**:
  - `src/MobileShop.Web/Pages/Account/Login.cshtml.cs:38-39` — stores raw user-typed `Username` casing in cookie claims rather than the canonical DB username.
  - `src/MobileShop.Web/Pages/Products/CreatePhone.cshtml:388, 411` — interpolates `manufacturerId`/`modelId` into query strings without `encodeURIComponent`.
  - `MobileShop.Tests` — `dotnet test` warns about outdated `Microsoft.NET.Test.Sdk` (`VSTEST_ARTIFACTS_DIRECTORY environment variable was not found`).
  - `graphify-out/graph.json` — slightly behind commit `4e60aac` (built against an earlier commit).

## 5. Suggested Order of Work
1. **Data correctness**: MS-004, MS-040, MS-041, MS-002.
2. **What users see**: MS-005, MS-007, MS-029, MS-020 (item 4), MS-010, MS-012, MS-027, MS-042.
3. **Validation**: MS-011, MS-014, MS-015, MS-024, MS-043, MS-044, MS-001.
4. **Everything else** as convenient. Per `AGENTS.md`, Medium and Low are notes and do not block.

## 6. Test Gaps
- Profit reports for a buy and sale in different months (MS-004).
- Re-entering a removed IMEI (MS-040), and history after removing a customer (MS-041).
- Persian-digit date input (MS-029).
- Same model name in two categories (MS-002).
- Chart data on days 29-31 (MS-005); second-hand non-phone invoice (MS-007); case model name after edit (MS-042).

## 7. Coverage Limits
Not reviewed, or only spot-checked, in this pass: most `.cshtml` markup, CSS, the test suite, most of `install.sh`, PDF layout, migrations other than the nullable-price one, and several JavaScript files. An absence of findings there does not mean they are clean. The "verified clean" list in the earlier audit (filtered indexes, chart JSON encoding, DOM rendering, logout CSRF) was not re-checked.

## 8. Open Questions (deferred by the owner)
- [ ] **MS-004**: Should profit count an item's cost only in the period it sells?
- [ ] **MS-040**: Should the shop be able to buy back a phone it sold?
- [ ] **MS-045**: Is entering a device's RAM and internal storage a planned feature?
