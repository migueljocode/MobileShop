# MobileShop Repository Security & Bug Audit

- **Repository**: `https://github.com/migueljocode/MobileShop`
- **Commit Audited**: `4e60aac` (`docs(todo): complete Stage 5`)
- **Stack**: .NET 10 (ASP.NET Core Razor Pages, EF Core + SQLite, QuestPDF, Serilog, Argon2id, vanilla JS + Bootstrap + Chart.js)
- **Audit Scope**: Full static review of C# hosts, DAL/migrations, entity configurations, business services, Razor Pages, JavaScript assets, configuration files, installer/CI scripts, plus baseline restore/build/test and transitive NuGet vulnerability scan. (Read-only audit — repository files were not modified.)

---

## 1. Executive Summary

### Baseline Verification
| Check | Command | Result |
| --- | --- | --- |
| Restore | `dotnet restore MobileShop/src/MobileShop.slnx -m:1` | Passed (exit 0) |
| Build | `dotnet build MobileShop/src/MobileShop.slnx --no-restore -m:1` | **Succeeded — 0 warnings, 0 errors** |
| Tests | `dotnet test MobileShop/src/MobileShop.slnx --no-build -m:1` | **764 / 764 passed** (0 failed, 0 skipped; note outdated `Microsoft.NET.Test.Sdk` warning) |
| Dependency Scan | `dotnet list MobileShop/src/MobileShop.slnx package --vulnerable --include-transitive` | **0 vulnerable packages** across all 6 projects |

### Findings by Severity
| Severity | Count | Summary |
| --- | ---: | --- |
| **Critical** | 0 | No RCE, SQL injection, or unauthenticated data breach found in inspected code. |
| **High** | 10 | Double-sell race, cross-category schema constraint crash, Rials/Toman unit mismatch, P&L profit/trend math bugs, Jalali/Gregorian & days 29–31 chart drop, dashboard stock count bug, stripped second-hand invoice specs, missing web security middleware & cache headers, broken production smoke script, broken product-type filters. |
| **Medium** | 19 | Unbounded batch `Count` DoS, glass edit/bulk-edit category mismatch, `GetDetailsAsync` null-ref 500s, single-edit data-clearing gaps, incomplete validation, `DatabaseMigrator` fingerprint/path gaps, `PowerBankPort` soft-delete index & `BaseRepo.Delete` graph update, employee-share race, unsynchronized `IOptions` mutation, Zone Mobile coupling, incomplete `ClearData`, `ToSpecKey` omissions, account service gaps, transaction flow bugs, hardcoded PDF footer vs Shop Profile, duplicate/missing create-modal registry entries, global Enter-key collision, config/security hardening, Jalali digit parsing & range validation. |
| **Low** | 10 | Multi-word name splitting, minor UI/message bugs, JS edge cases, `install.sh` checksum/rollback gaps, lookup dedup/orphan bugs, Apple ID naming inconsistencies, N+1/unbounded queries, architectural/logging nits, nullable migration rollback default, tooling/artifact staleness. |
| **Total Confirmed Findings** | **39** | Excluding documented intentional design decisions listed in Section 2. |

---

## 2. Scope, Intentional Design Exclusions & Verified Clean Checks

### Documented Intentional Design Choices (Not Flagged as Bugs)
Per `.agents/project.md` and `README.md`:
1. **Plaintext Apple ID passwords** are stored unencrypted by design so shop staff can retrieve them for customers.
2. **Destructive Development DB initialization** (`DatabaseInitializer.InitializeForDevelopment` calls `EnsureDeleted` + `EnsureCreated` + seed) is intentional and guarded by `EnsureDevelopmentIsSafe(SolutionPaths.IsPublishedLayout)`.
3. **Non-production-hardened authentication & default `admin` / `Admin@123`** credentials are explicitly documented in `README.md` (still noted as operational context where missing rate limiting/lockout or forced first-login password change matters).
4. **`UseApi = true` service stubs** in `MobileShop.Services.DataServices.Api` intentionally throw `NotImplementedException`.
5. **Soft-deleting a sold product hides its transactions**: `ProductRemovalMessages.SoldWarning` explicitly warns the user before deletion that transactions disappear from lists, reports, and customer/seller views without being erased (though no restore/undelete UI exists and `Transaction.IsDeleted` remains `0`).

### Verified Non-Issues / Clean Security Checks
- **Filtered unique indexes**: `.HasFilter("IsDeleted = 0")` *is* properly configured on `Phone`, `Model`, `Product`, `User`, `Manufacturer`, `PartNumber`, `Connector`, `StorageCapacity`, `GlassModelFit`, `CaseModelFit`, and `CameraLensProtectorModelFit` (only `PowerBankPort` is missing it — see `MS-017`).
- **Chart JSON `@Html.Raw` in `ProfitLoss.cshtml`**: `System.Text.Json.JsonSerializer.Serialize` uses `JavaScriptEncoder.Default`, which escapes `'`, `"`, `<`, `>`, and `&` as `\uXXXX`, preventing HTML attribute breakout XSS.
- **Dashboard quick search DOM rendering**: `dashboard-inventory-search.js` builds DOM nodes with `textContent`, `replaceChildren`, and `encodeURIComponent` — no DOM XSS found.
- **Logout CSRF**: `Logout.cshtml.cs` only implements `OnPostAsync`, and `Logout.cshtml` renders an antiforgery-protected POST confirmation form.
- **NuGet vulnerabilities**: All 6 projects report zero vulnerable packages (direct and transitive).
- **Sample data PII**: `sample-data.json` uses synthetic phone numbers (`09120000001`–`09120000009`) and `example.com` emails, with placeholder `"passwordHash": "REPLACE_WITH_REAL_HASH"`.

---

## 3. High Severity Findings

### MS-001 — Non-Atomic Double-Sell Race (TOCTOU) & Missing DB Uniqueness Constraint
- **Category**: Concurrency / Data Integrity
- **Location**:
  - `src/MobileShop.Services/DataServices/Dal/TransactionsDataService.cs:354-382`
  - `src/MobileShop.Models/Entities/Configuration/TransactionConfiguration.cs:6-25`
- **Root Cause**: `RecordSellAsync` reads existing transactions for `input.ProductId`, checks `.Any(t => t.Direction == TransactionDirection.Sell)` in memory, and then inserts a new `Transaction` without a database transaction or unique constraint. `TransactionConfiguration` has no partial unique index on `ProductId` where `Direction = Sell AND IsDeleted = 0`.
- **Impact**: Two concurrent sell requests (e.g., double-click or two open tabs) can both pass the check and sell the same device twice, corrupting inventory status, invoices, and Profit & Loss totals.
- **Fix**: Add a SQLite partial unique index on `Transactions(ProductId)` with filter `"Direction = 1 AND IsDeleted = 0"` (matching the enum backing value of `Sell`) via a new migration, and catch `DbUpdateException` in `RecordSellAsync` to return a clean validation failure.

### MS-002 — `Model` Unique Index Omits `CategoryId`
- **Category**: Schema / Data Integrity
- **Location**:
  - `src/MobileShop.Models/Entities/Configuration/ModelConfiguration.cs:8-10`
  - `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs:1030-1035`
- **Root Cause**: `ModelConfiguration` enforces `HasIndex(m => new { m.ManufacturerId, m.Name }).IsUnique().HasFilter("IsDeleted = 0")`, omitting `CategoryId`. However, `CreateModelAsync` checks uniqueness on `ManufacturerId && CategoryId && Name`.
- **Impact**: Creating two models with the same manufacturer and name in different categories (e.g., a phone and a tablet/accessory sharing a name) passes the app check and crashes with a SQLite `UNIQUE constraint failed` error.
- **Fix**: Include `CategoryId` in the unique index: `new { m.ManufacturerId, m.CategoryId, m.Name }` with `.HasFilter("IsDeleted = 0")`.

### MS-003 — Pervasive Rials vs. Toman Unit Mismatch & Unchecked `long` Sum Overflow
- **Category**: Business Logic / Financial
- **Location**:
  - `src/MobileShop.Models/Extensions/MoneyExtensions.cs:18-51`
  - `src/MobileShop.Models/Settings/MoneyLimit.cs:3-8`
  - `src/MobileShop.Models/ViewModels/Web/BindModels/SellInputModel.cs:13-14`
  - `src/MobileShop.Dal/Migrations/20261002060000_UseIntegerRialMoney.cs`
  - `src/MobileShop.Models/ViewModels/Web/TransactionFactorViewModel.cs:14`
- **Root Cause**: Method names, XML docs, and DB migrations reference Rials (`ToIrr()`, `MaxRials`, `UseIntegerRialMoney`), yet `ToIrr()` literally calls `ToToman()` and appends `" Toman"` with **no ×10 conversion** (in Iran, 1 Toman = 10 Rials). Additionally, `MoneyLimits.MaxRials` is `long.MaxValue`, so summing two or more large prices in unchecked `long` arithmetic silently overflows and wraps negative.
- **Impact**: Confusion between Rials and Toman risks 10× financial reporting or pricing errors; extreme valid-range inputs can overflow report totals and invoice sums.
- **Fix**: Standardize on a single canonical storage unit (document and rename `ToIrr`/`MaxRials` if Toman is canonical, or convert explicitly at display boundaries), cap `MoneyLimits` to a safe business ceiling (e.g., `10_000_000_000_000L`), and use `checked` sums or `Int128`/`decimal` for aggregates.

### MS-004 — Profit & Loss Calculation & Trend Inconsistencies
- **Category**: Business Logic / Financial
- **Location**: `src/MobileShop.Services/DataServices/Dal/ReportsDataService.cs:50-60, 91-131, 146-152`
- **Root Cause**:
  1. Nullable `Buy.FinishedPrice ?? 0L` (introduced in `MakeProductAndBuyPricesNullable`) treats unknown purchase cost as `0`, inflating reported profit to **100% of the sale price**.
  2. In `GetProfitLossTrendAsync`, `hasBuyInRange` (lines 111–122) changes how profit is attributed across periods: if a device is bought in Month 1 and sold in Month 2, viewing Months 1–2 shows `-cost` in Month 1 and `+salePrice` in Month 2, while viewing Month 2 alone shows `+(salePrice - cost)`.
  3. Lines 126–130 handle non-buy, non-sell glass rows in `filtered`, which appears unreachable/dead.
  4. Lines 146–148 contain a stale comment claiming `IBaseRepo<T>` applies no soft-delete filter (it inherits the `AppDbContext` global query filter).
- **Impact**: Unpriced purchases distort P&L profit margins and employee payout amounts; Month 2 profit changes depending on whether Month 1 is included in the query range.
- **Fix**: Track/display "unpriced cost" count (or exclude unpriced pairs from margin totals with a warning badge), choose one consistent accounting basis (accrual on sale date vs. cash flow) for both table and trend chart, remove dead code, and fix the misleading comment.

### MS-005 — Gregorian vs. Jalali Calendar Mismatch & Monthly Chart Drops Days 29–31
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

### MS-006 — Dashboard "In Stock" Counts Include Already-Sold Phones & Apple IDs
- **Category**: Business Logic / Inventory
- **Location**:
  - `src/MobileShop.Services/DataServices/Dal/HomeDataService.cs:15-22`
  - `src/MobileShop.Web/Pages/Index.cshtml:22, 34`
- **Root Cause**: `GetStockAsync()` calls `await phones.CountAsync()` and `await appleIds.CountAsync()` with no check for existing `Sell` transactions — unlike `PhonesSecondHandAvailable` immediately beside them (lines 19–21). Yet the dashboard labels them `"Phones in stock"` and `"Apple IDs in stock"`.
- **Impact**: Dashboard stock counts permanently overstate available inventory by counting every sold phone and Apple ID.
- **Fix**: Filter both counts with `!p.ProductNavigation.Transactions.Any(t => t.Direction == TransactionDirection.Sell)` (or rename the cards if total historical count is intended).

### MS-007 — Second-Hand Flag Strips All Hardware Specs from Printed Invoices
- **Category**: Business Logic / Invoicing
- **Location**: `src/MobileShop.Services/DataServices/Dal/TransactionsDataService.cs:580-611`
- **Root Cause**: `GetProductExtras` uses an early-return `if` chain where `if (product.SecondHandProfile is not null)` (line 586) executes *before* `LaptopProfile`, `CableProfile`, `ChargerProfile`, `PowerBankProfile`, `PortableStorageProfile`, `HeadphoneProfile`, `CaseProfile`, `GlassProfile`, `CameraLensProtectorProfile`, `TabletProfile`, and `SmartWatchProfile`.
- **Impact**: Any second-hand non-phone device (laptop, tablet, smartwatch, headphone, accessory) prints an invoice missing all of its hardware specifications.
- **Fix**: Collect extras into a `List<(string, string)>` and append `SecondHandProfile.GetInvoiceExtras()` alongside the device-type profile's extras instead of returning early.

### MS-008 — Missing Security Middleware, Cookie Policy, & Sensitive Cache Headers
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
- **Category**: CI / Release Verification
- **Location**: `.github/scripts/production-smoke.sh:185-201`
- **Root Cause**: The script still checks for legacy UI strings that no longer exist in `src/MobileShop.Web/Pages/` (verified 0 grep hits):
  - Line 186 greps for `"IRR"` (UI now displays `"Toman"`).
  - Lines 190–191 and 197–198 grep for `text-bg-secondary">Sold` and `text-bg-success">Available` (UI now uses `status-chip--sold` / `status-chip--available`).
- **Impact**: Running `production-smoke.sh` will always fail on current `main`, masking real regressions in production startup and filtering.
- **Fix**: Update the smoke test assertions to check `"Toman"` and the current `status-chip` markup (or stable `data-` test attributes).

### MS-010 — Empty Model Filter Dropdowns & Substring Name Filtering on Products Index
- **Category**: Business Logic / Filtering
- **Location**: `src/MobileShop.Web/Pages/Products/Index.cshtml.cs:134-138, 255-271`
- **Root Cause**:
  1. `GetCategoryName` returns `"Smart Watch"` (line 261), `"Power Bank"` (line 265), and `"Portable Storage"` (line 266) **with spaces**, whereas `ProductsDataService` creates those categories as `"SmartWatch"`, `"PowerBank"`, and `"PortableStorage"` (no spaces).
  2. Lines 134–138 filter Manufacturer and Model by `row.Name.StartsWith(manufacturerName)` and `row.Name.Contains(modelName)` instead of matching `ManufacturerId` / `ModelId`.
- **Impact**: The Model filter dropdown is **always empty** for Smart Watches, Power Banks, and Portable Storage. Substring filtering produces false matches (e.g., `"Mi"` matches `"Microsoft"`, `"15"` matches `"15 Pro Max"`) and fails for Apple IDs where `row.Name` is the customer's name.
- **Fix**: Return exact DB category names (`"SmartWatch"`, `"PowerBank"`, `"PortableStorage"`) and filter rows by `ManufacturerId` and `ModelId` (shared via constants).

---

## 4. Medium Severity Findings

### MS-011 — Unbounded Batch Creation `Count` Enables Memory Exhaustion
- **Category**: Validation / DoS
- **Location**:
  - `src/MobileShop.Models/ViewModels/Web/BindModels/CreateCaseInputModel.cs`
  - `CreateChargerInputModel.cs`, `CreateGlassInputModel.cs`, `CreateHeadphoneInputModel.cs`, `CreatePortableStorageInputModel.cs`, `CreatePowerBankInputModel.cs`, `CreateCableInputModel.cs`, `CreateCameraLensProtectorInputModel.cs`
  - `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs:1581-1615`
- **Root Cause**: All 8 batch-creation models use `[Range(1, int.MaxValue)] public int Count { get; set; } = 1;` and services allocate `new List<Product>(input.Count)` with no upper bound.
- **Impact**: Submitting an extreme `Count` (e.g., `10_000_000`) crashes the web host with `OutOfMemoryException` or stalls SQLite.
- **Fix**: Cap `Count` at a realistic ceiling (e.g., `[Range(1, 500)]`) in both BindModels and service methods.

### MS-012 — Glass Compatibility Category Mismatch Between Create and Edit/BulkEdit
- **Category**: Business Logic / Product Editing
- **Location**:
  - `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs:1373, 1821, 2430`
  - `src/MobileShop.Web/Pages/Products/Edit.cshtml.cs:152`
  - `src/MobileShop.Web/Pages/Products/BulkEdit.cshtml.cs:280`
- **Root Cause**: `CreateGlassesAsync` accepts `"Phone" or "Tablet" or "SmartWatch"` compatible models, but `UpdateProductAsync:1821` and `BulkUpdateProductsAsync:2430` restrict fits to `"Phone"` only. Both Edit PageModels also call `GetModelsAsync(manufacturer.Id)` (defaults to `"Phone"`).
- **Impact**: Any glass created for a Tablet or SmartWatch cannot be edited or bulk-edited without stripping its compatibility or failing validation.
- **Fix**: Use the same allowed category set (`Phone`, `Tablet`, `SmartWatch`) in `UpdateProductAsync`, `BulkUpdateProductsAsync`, `Edit.cshtml.cs`, and `BulkEdit.cshtml.cs`.

### MS-013 — `GetDetailsAsync` Missing Profile Null-Guards & Inconsistent Details Output
- **Category**: Error Handling / Data Integrity
- **Location**: `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs:695, 712, 742, 755-779, 807, 836-866`
- **Root Cause**:
  1. Missing `product.<Type>Profile != null` predicate for 9 of 13 product types — mismatched `(id, type)` parameters dereference null profiles and throw HTTP 500.
  2. Line 807 (`case`) omits `.Where(fit => !fit.IsDeleted)`, displaying removed compatible models.
  3. Lines 712 (`glass`) and 742 (`appleid`) format `ExpirationDate` with default `ToString()` (includes time) instead of `ToString("d")`.
  4. `Phone.Notes` is omitted from `GetDetailsAsync` (lines 836–866) and `Products/Index.cshtml.cs` even though `UpdateProductAsync` saves it.
- **Fix**: Guard every type branch with `product.<Type>Profile != null` (return `null` -> 404 on mismatch), filter `!fit.IsDeleted` for cases, standardize date formatting, and expose `Phone.Notes`.

### MS-014 — Single-Product Edit Cannot Clear Fields & Disables IMEI Regex Validation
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

### MS-016 — `DatabaseMigrator` Incomplete Schema Fingerprint, Empty Directory Fallback & Connection String Interpolation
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
- **Category**: Schema / Data Integrity
- **Location**:
  - `src/MobileShop.Models/Entities/Configuration/PowerBankPortConfiguration.cs:12-13`
  - `src/MobileShop.Dal/Repo/BaseRepo.cs:69-74, 170-175`
- **Root Cause**:
  1. `PowerBankPortConfiguration` sets `.IsUnique()` on `{ port.PowerBankId, port.PortNumber }` without `.HasFilter("IsDeleted = 0")`, unlike all other unique indexes in the model.
  2. `BaseRepo.Delete`/`DeleteAsync` sets `entity.IsDeleted = true` and calls `Table.Update(entity)`, which marks the entire reachable navigation graph as `Modified` if the entity was loaded with includes.
- **Fix**: Add `.HasFilter("IsDeleted = 0")` to the `PowerBankPort` unique index, and prefer attaching only `IsDeleted` modification (`Entry(entity).Property(e => e.IsDeleted).IsModified = true`) when already tracked or updating without cascading graph state.

### MS-018 — Employee Share Percentage TOCTOU Race Allows Sum > 100%
- **Category**: Concurrency / Financial
- **Location**: `src/MobileShop.Services/DataServices/Dal/ReportsDataService.cs:217-410`
- **Root Cause**: `UpdateEmployeeSharesAsync`, `CreateEmployeeAsync`, and `UpdateEmployeeAsync` read active employees' `SharePercent`, verify `sum <= 100`, and write outside a serializable transaction or DB lock.
- **Impact**: Concurrent edits can push total active shares past 100%, causing `DistributionCalculator.Calculate` to throw `InvalidOperationException` and break the Profit & Loss Distribution tab.
- **Fix**: Wrap share-mutation reads and writes in a SQLite `BEGIN IMMEDIATE` transaction and re-verify the sum before committing.

### MS-019 — Unsynchronized In-Place Mutation of Singleton `IOptions<PdfSettings>.Value`
- **Category**: Concurrency / Thread Safety
- **Location**: `src/MobileShop.Services/DataServices/Dal/ShopProfileDataService.cs:113-123`
- **Root Cause**: `ApplyToPdfSettings` directly overwrites `Name`, `Address`, `Phone`, and `Instagram` on the singleton `IOptions<PdfSettings>.Value` instance while concurrent PDF requests read from it.
- **Impact**: Data race / torn invoice headers (e.g., new shop name paired with old address/phone) when editing Shop Profile while PDFs are being generated.
- **Fix**: Pass an immutable `ShopProfileView` snapshot into `IPdfGenerator` per render, or swap an immutable snapshot reference atomically via `Interlocked`/`volatile`.

### MS-020 — Fragile Magic-Name Coupling to `"Zone Mobile"` Across People & Shop Services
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

### MS-021 — `SampleDataInitializer.ClearData` Omits Tables & `sqlite_sequence` Can Throw
- **Category**: Data Integrity / Seeding
- **Location**: `src/MobileShop.Dal/Initialization/SampleDataInitializer.cs:11-51, 122-128`
- **Root Cause**:
  1. `ClearData` never clears `Connectors`, `Cpus`, `Gpus`, or `ShopProfiles`.
  2. Line 47 executes `DELETE FROM sqlite_sequence` unconditionally, which throws `no such table: sqlite_sequence` on an empty migrated DB that has never had an autoincrement insert.
  3. `SeedIfEmpty` only checks `!context.People.Any()` rather than ensuring a `User` exists.
- **Fix**: Add the missing `ClearSet` calls in FK-safe order, guard `sqlite_sequence` deletion with an existence check, and ensure admin seeding checks `Users`.

### MS-022 — `ProductSpecExtensions.ToSpecKey` Grouping Bugs
- **Category**: Business Logic / Invoicing
- **Location**: `src/MobileShop.Models/Extensions/ProductSpecExtensions.cs:16-33, 90-98`
- **Root Cause**:
  1. Lines 30–31 omit `!fit.IsDeleted` on `GlassProfile` and `CaseProfile` (present on `CameraLensProtectorProfile` at line 32).
  2. `PowerBankSegments` (lines 90–98) omits `powerBank.Ports` connector IDs (two power banks with different port types collapse into one invoice line).
  3. `ToSpecKey` omits `AppleIdProfile`, causing distinct Apple IDs sharing model/color to merge on a general factor.
- **Fix**: Filter `!fit.IsDeleted` on all fit collections, include sorted `ConnectorId`s for `PowerBank.Ports`, and include `AppleIdProfile.Id` or `Email` in the spec key.

### MS-023 — Account Service Rename Lockout, Trimming, Policy & Log Injection Risks
- **Category**: Security / Business Logic
- **Location**: `src/MobileShop.Services/DataServices/Dal/AccountDataService.cs:23-24, 66-89, 118-140`
- **Root Cause**:
  1. `GetAdminUsernameAsync` hardcodes `UsernameEquals("admin")` — returns `null` if the admin renames their username.
  2. `ValidateCredentialsAsync` does not trim `username` (whereas `ChangeCredentialsAsync` trims `newUsername`).
  3. `ChangeCredentialsAsync` enforces no password length/complexity in the service layer (only Web `ProfileModel` checks `MinimumLength = 6`).
  4. `UsernameEquals` relies on culture-sensitive `.ToLower()` (and SQLite `LOWER()` is ASCII-only).
  5. Lines 78 and 84 log untrusted `username` verbatim into the plain-text rolling log file (`app-.log`), allowing log-line/newline injection.
- **Fix**: Query the active user by `Id` or current claim rather than hardcoded `"admin"`, trim usernames on login, enforce minimum password policy in `ChangeCredentialsAsync`, sanitize/strip CR/LF from logged usernames, and use normalized uppercase/ASCII comparison columns if case-insensitive Unicode usernames are needed.

### MS-024 — Transaction Validation, Null-Guard, Sell Dropdown & Factor Cap Bugs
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
- **Category**: UI / Invoicing / Privacy
- **Location**: `src/MobileShop.Services/PDF/Configuration/QuestPdfGenerator.cs:14-16, 116, 121-128, 426, 447, 456, 470, 479`
- **Root Cause**:
  1. Header address (lines 121–125) reads `_settings.ShopAddress`, while header shop name (line 116) and footer contact block (`RenderFactorContactLines`, lines 447, 456, 470) hardcode `"موبایل زون"`, `"۰۹۱۱۵۰۰۹۱۰۹"`, `"گنبدکاووس٬ خیابان طالقانی شرقی٬ طالقانی دوم ٬ زون موبایل"`, and `"@zonemobile.ir"`. Editing Shop Profile leaves mismatched details on printed invoices.
  2. Line 426 hardcodes `"گوشی"` ("phone") in receipt confirmation terms even for accessories or purchases.
  3. Line 479 contains a Persian grammar typo (`"قبل از تغییرات قیمت را بررسی فرماید"` — likely missing `"خرید"` / `"ترک محل"`).
- **Fix**: Source all invoice header/footer shop fields from `PdfSettings`/`ShopProfileView`, use generic `"کالا"` / `"مورد معامله"` instead of `"گوشی"`, and proofread line 479.

### MS-026 — `ProductCreateRegistry` Duplicate Keys & Missing Product Types in Create Modal
- **Category**: UI / Functionality
- **Location**:
  - `src/MobileShop.Web/Pages/Shared/ProductCreateRegistry.cs:16-25`
  - `src/MobileShop.Web/wwwroot/js/product-create-modal.js:9-21`
- **Root Cause**: `ProductCreateRegistry.cs` initializes `"cable"`, `"charger"`, `"powerbank"`, `"portablestorage"`, and `"case"` **twice** (lines 16–20 and 21–25). Both the C# registry and `product-create-modal.js` **omit `"headphone"` and `"cameralensprotector"`**.
- **Impact**: Headphones and Camera Lens Protectors are missing from the quick-create product modal (only 11 of 13 types supported).
- **Fix**: Remove the duplicate dictionary entries and add `headphone` and `cameralensprotector` to both `ProductCreateRegistry.cs` and `product-create-modal.js`.

### MS-027 — Global Enter-Key Handler Collides with Custom Combobox & Money Parser Loses Precision/Sign
- **Category**: UI / JavaScript
- **Location**:
  - `src/MobileShop.Web/wwwroot/js/site.js:5-8, 217-221, 277-310`
  - `src/MobileShop.Web/wwwroot/js/combobox.js:191-194`
- **Root Cause**:
  1. `site.js:277-310` listens globally for `Enter` and clicks the form's first submit button without checking `if (event.defaultPrevented) return;`. Meanwhile, `combobox.js:191-194` calls `event.preventDefault()` (without `stopPropagation()`), so pressing Enter to open or choose a combobox option immediately submits the surrounding form.
  2. `site.js:5-8` (`parseMoneyInput`) strips `-` (silently turning negative inputs positive) and converts to IEEE-754 `Number` (losing precision above `Number.MAX_SAFE_INTEGER`).
  3. `site.js:217-221` only strips spaces on submit for `moneyInputs` captured at `DOMContentLoaded` (missing dynamically injected modal inputs).
- **Fix**: Guard `site.js:278` with `if (event.defaultPrevented) return;`, avoid submitting destructive forms on Enter, preserve `-` or reject negative input explicitly, and strip spaces using a live delegated selector on `submit`.

### MS-028 — Production Config Defaults, `Login.OnGet` ReturnUrl & Data Protection Key Ring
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

### MS-029 — Jalali Input Rejects Persian/Arabic Digits & Missing Range/Label Guards
- **Category**: Localization / Calendar
- **Location**:
  - `src/MobileShop.Models/Extensions/JalaliDateExtensions.cs:18-21, 127-144`
  - `src/MobileShop.Web/wwwroot/js/jalali-datepicker.js:20`
  - `src/MobileShop.Models/Extensions/ProfitLossPeriodExtensions.cs:38`
  - `src/MobileShop.Web/Pages/Reports/ProfitLoss.cshtml.cs:69-74`
- **Root Cause**:
  1. Both server and client Jalali parsers only accept ASCII digits (`\d`), rejecting Persian (`۰-۹`) and Arabic (`٠-٩`) numerals commonly entered on Iranian keyboards.
  2. `AddJalaliMonths`/`AddJalaliYears` do not guard against `ArgumentOutOfRangeException`.
  3. `ProfitLossPeriodExtensions:38` formats `Hour` labels as `"h tt"` without the date, causing colliding labels on multi-day hourly ranges.
  4. `ProfitLoss.cshtml.cs` Manual mode does not validate or swap `From > To`.
- **Fix**: Normalize Persian/Arabic digits to ASCII before parsing on both client and server, guard date arithmetic bounds, include date in `Hour` labels, and validate/report `From > To`.

---

## 5. Low Severity Findings

### MS-030 — `EditCustomer` / `EditSeller` Corrupt Multi-Word First Names & Lose `BackId` on Error
- **Location**: `src/MobileShop.Web/Pages/People/EditCustomer.cshtml.cs:15-18, 25-37`, `EditSeller.cshtml.cs:16-19, 25-37`
- **Details**: `OnGetAsync` splits `details.Name` on the first space (`Split(' ', 2)`), turning e.g. `"Mohammad Ali Rezaei"` into `FirstName="Mohammad"`, `LastName="Ali Rezaei"`. `OnPostAsync` also omits `BackId = id` when returning `Page()` on validation/update error, leaving Cancel/Back links pointing to `id=0`.
- **Fix**: Expose `FirstName` and `LastName` separately on the details view models and set `BackId = id` in `OnPostAsync`.

### MS-031 — Minor UI Text, Unit & Error-Banner Defects
- **Location**:
  - `src/MobileShop.Web/Pages/Products/Details.cshtml.cs:24-28` — writes delete failure message into `SuccessMessage`.
  - `src/MobileShop.Web/Pages/Index.cshtml:160` — prints `"Finished price (Toman): @transaction.FinishedPrice.ToIrr()"`, resulting in a double unit (`"Finished price (Toman): ... Toman"`).
  - `src/MobileShop.Web/Pages/Index.cshtml.cs:185` — omits `" m"` unit on Cable length (unlike invoices).
  - `src/MobileShop.Web/Pages/Products/Index.cshtml.cs:153-163` — builds `SuccessMessage` from `distinctIds.Count` rather than the count actually soft-deleted by `SoftDeleteProductsAsync`.
- **Fix**: Use an `ErrorMessage` TempData property, drop duplicate `"Toman"` via `ToGroupedDigits()`, append `" m"`, and return the actual deleted count from `SoftDeleteProductsAsync`.

### MS-032 — Minor JavaScript & Client UX Edge Cases
- **Location**:
  - `src/MobileShop.Web/wwwroot/js/profit-loss-chart.js:60, 158` — leftover `console.log('Chart data:', ...)` in production; `tickLabels[index] || this.getLabelForValue(value)` defeats intentionally blank tick labels.
  - `src/MobileShop.Web/wwwroot/js/create-product-pricing.js:40, 57-61, 64, 78, 81, 97` — blanks profit inputs when `finished < price` (loss case) and uses `Math.floor` on floating-point percentages (can be off by 1 unit on IEEE-754 rounding like `199999.99999999997`).
  - `src/MobileShop.Web/wwwroot/js/create-glass-fits.js:122, 250` — uses `window.alert(error.message)` and calls `response.json()` unconditionally (throws JSON parse error on non-JSON HTTP error pages).
  - `src/MobileShop.Web/wwwroot/js/person-picker.js:172`, `product-create-modal.js:178` — parse `response.json()` unconditionally on error responses.
  - `src/MobileShop.Web/wwwroot/js/product-picker.js:225, 297-300` — populates `typeFilter` only from the initially rendered capped catalog; reads `typeFilter.value` without null-guard at line 225.
  - `src/MobileShop.Web/wwwroot/js/jalali-datepicker.js:201-203` — month nav does not clamp `state.jy` to `[MIN_YEAR, MAX_YEAR]`.
  - `src/MobileShop.Web/wwwroot/js/combobox.js:18, 184-189` — unescaped CSS attribute selector in `findLabel` and `Home`/`End` can land on disabled options.

### MS-033 — `install.sh` Checksum Fallback, Journal Handling & Rollback Gaps
- **Location**: `src/MobileShop.Scripts/Bash/install.sh:1453-1460, 1515, 1697-1706, 1874-1877, 2140`
- **Details**:
  - Lines 1453–1460 (stdin self-download): if `checksums` file exists but has no entry for `install.sh`, skips verification instead of aborting.
  - Lines 1697–1706 (`--archive`): warns and proceeds when no checksum is present or the archive is missing from a sidecar `checksums.txt`.
  - Lines 1515 (`restore_backup_file`) & 2140 (`cmd_adopt`): check/delete `-wal`/`-shm` but ignore `-journal`.
  - Lines 1874–1877 (rollback on post-migration health failure): restores the DB backup and switches `current` back to `INST_TAG`, but does not revert the launcher script installed at line 1852.

### MS-034 — Lookup Deduplication, Orphan Rows, IMEI TOCTOU & Price Clamping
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
- **Location**:
  - `ProductsDataService.cs:135-139, 533-538, 625`
  - `TransactionsDataService.cs:70-72, 107, 249`
  - `HomeDataService.cs:31`
  - `PeopleDataService.cs` (list vs. details)
- **Details**: Apple ID `Name` renders differently across 5 places: buyer name/`"N/A"` (`GetInventoryRowsAsync`, `SearchInventoryAsync`), `Manufacturer Model` (`GetSecondHandRowsAsync`, `TransactionsDataService.GetDetailsAsync`, `HomeDataService.GetRecentTransactionsAsync`), `string.Empty` (`GetSelectableProductsAsync`), and `ShopLabels.AppleIdProduct` (`SelectListRowsAsync`). In `PeopleDataService`, list views count raw transactions while detail views deduplicate by `ProductId`.

### MS-036 — Unbounded In-Memory Loads, 13-Query Fan-Outs & N+1 Loops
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
- **Location**:
  - `src/MobileShop.Services/Logging/Settings/DistributionCalculator.cs` (misplaced under `Logging.Settings` namespace)
  - `src/MobileShop.Services/DataServices/Dal/TransactionsDataService.cs` (`BuildInvoice` runs synchronous EF `FirstOrDefault` wrapped in `Task.FromResult`)
  - `src/MobileShop.Services/ServiceCollectionExtensions.cs:55` (suppresses `RelationalEventId.NonTransactionalMigrationOperationWarning`)
  - `src/MobileShop.Services/Logging/Configuration/LoggingsConfiguration.cs:29-44` (creates Serilog `Logger` without host-managed disposal via `UseSerilog()`, risking dropped buffered entries on shutdown)

### MS-038 — `MakeProductAndBuyPricesNullable.Down` Coerces NULL Prices to `0`
- **Location**: `src/MobileShop.Dal/Migrations/20261216185328_MakeProductAndBuyPricesNullable.cs:59-77`
- **Details**: Rolling back the migration sets `defaultValue: 0L`, silently turning previously unknown/unpriced items into `0`. Add a pre-rollback guard or document the data loss before down-migration.

### MS-039 — Minor Code Quality & Tooling Findings
- **Location**:
  - `src/MobileShop.Web/Pages/Account/Login.cshtml.cs:38-39` — stores raw user-typed `Username` casing in cookie claims rather than the canonical DB username.
  - `src/MobileShop.Web/Pages/Products/CreatePhone.cshtml:388, 411` — interpolates `manufacturerId`/`modelId` into query strings without `encodeURIComponent`.
  - `MobileShop.Tests` — `dotnet test` warns about outdated `Microsoft.NET.Test.Sdk` (`VSTEST_ARTIFACTS_DIRECTORY environment variable was not found`).
  - `graphify-out/graph.json` — slightly behind commit `4e60aac` (built against an earlier commit).

---

## 6. Prioritized Remediation Roadmap

1. **Immediate (Data Correctness & Concurrency)**
   - Add SQLite partial unique indexes for `Transactions(ProductId)` (`Direction = Sell`, `MS-001`), `Model(ManufacturerId, CategoryId, Name)` (`MS-002`), and `PowerBankPort(PowerBankId, PortNumber)` (`MS-017`).
   - Fix `HomeDataService.GetStockAsync` (`MS-006`), `TransactionsDataService.GetProductExtras` (`MS-007`), `Products/Index.cshtml.cs` category/model filters (`MS-010`), and `ProfitLoss.cshtml` days 29–31 drop + Jalali bounds (`MS-005`).
   - Resolve Rials/Toman naming and overflow safety (`MS-003`) and P&L null-cost / trend consistency (`MS-004`).
2. **Short Term (Validation, Security & CI)**
   - Cap batch `Count` (`MS-011`), fix `Edit.cshtml.cs` IMEI validation & `UpdateProductAsync` clearability (`MS-014`), align Glass compatible categories (`MS-012`), and add profile null-guards in `GetDetailsAsync` (`MS-013`).
   - Add `UseExceptionHandler`, `UseHsts`, `Cookie.SecurePolicy`, `Cache-Control: no-store` on credential endpoints (`MS-008`), tighten `appsettings.json` (`MS-028`), fix `AccountDataService` rename/logging issues (`MS-023`), and fix `production-smoke.sh` (`MS-009`).
   - Fix `site.js` Enter-key collision (`MS-027`), add `headphone` and `cameralensprotector` to create modal registry (`MS-026`), and make `ShopProfile` snapshots immutable (`MS-019`).
3. **Medium Term (Hardening & Performance)**
   - Expand `DatabaseMigrator.ReadSchemaFingerprint`, fix `DeleteDatabaseFiles` / `install.sh` `-journal` handling (`MS-016`, `MS-033`), wrap employee share updates in `BEGIN IMMEDIATE` (`MS-018`), replace `"Zone Mobile"` magic-name matching with a foreign key (`MS-020`), and source PDF footer identity from `ShopProfile` (`MS-025`).
   - Push sorting/paging/filtering into SQLite (`MS-036`) and unify Apple ID naming (`MS-035`).

---

## 7. Test Coverage Gaps Identified
- Concurrent double-sell attempt hitting `RecordSellAsync` (`MS-001`) and concurrent employee-share updates (`MS-018`).
- Creating two `Model` records with the same manufacturer and name in different categories (`MS-002`).
- Monthly Profit & Loss chart including transactions on the **29th, 30th, and 31st** of a month (`MS-005`).
- Invoice rendering for **second-hand non-phone** products verifying hardware specs remain visible (`MS-007`).
- Editing a Glass product compatible with `Tablet` or `SmartWatch` (`MS-012`).
- `Products/Index` model filter dropdown for `smartwatch`, `powerbank`, and `portablestorage` (`MS-010`).
- `HomeDataService.GetStockAsync` excluding sold phones and Apple IDs (`MS-006`).
- `ProfitLoss` & `Transactions` with Persian/Arabic digit date inputs (`MS-029`).
- `DatabaseMigrator.ReadSchemaFingerprint` catching changed index uniqueness or missing foreign keys (`MS-016`).
- `production-smoke.sh` executed in CI against the current Toman/`status-chip` UI (`MS-009`).
