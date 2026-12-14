# Plan — Stages 1 to 4 — Employee Management in Reports > Distribution + Dashboard Quick Inventory Search

## How to read this plan
- **Target baseline:** `main` @ `8e1310a` (`v0.3.0`, latest migration `20261130100000_AddCameraLensProtectors`).
- **Actor execution:** execute one step per turn (`act`), pushing the step commit and reporting its CI run (`Action: #<run_number>`); per `AGENTS.md`, CI is the only build/test gate, so no local `dotnet build`/`test` unless the user asks or CI is unavailable. Mark only the completed step `~~[x] Step N.M ...~~` in `plan.md` and write `act.md`.
- **Graph refresh:** run `graphify update .` once at the end of the last step of each stage (Steps 1.2, 2.2, 3.2, 4.2) and commit the updated `graphify-out/` files by name in a separate `chore(graph): refresh knowledge graph after Stage N` commit. Never list `graphify-out/` under a step's `Files`.
- **Scope & sign-off:** this plan intentionally carries Stages 1–4 (the four `TODO.md` stage lines; see Assumption A3), each ending in its own test step. Reviewer sign-off for a stage applies that stage's group under `## Global Definition of Done`; the Stage 4 group also covers the whole plan.
- **Migration & upgrade safety (`mobileshop update` without data loss):**
  - Every field required for Employee management (`People`: `FirstName`, `LastName`, `PhoneNumber`, `Notes`; `Employees`: `PersonId`, `SharePercent`, `HireDate`, `IsActive`, `Notes`, `IsDeleted`) and Dashboard Quick Inventory Search (`Products`, all 13 product profiles, `Models`, `Manufacturers`, `Colors`, `PartNumbers`, `Transactions`, `SecondHands`, `Guarantees`) already exists in the current EF Core model (`20261130100000_AddCameraLensProtectors`).
  - Therefore **zero schema migrations** are added or altered. Production upgrades via `mobileshop update` (`MobileShop.Web --migrate-database` → `DatabaseMigrator.Migrate`) create a verified SQLite backup (`CreateVerifiedBackup`) and preserve 100% of existing `Employees`, `People`, `Customers`, `Sellers`, `Users`, `Products`, `Transactions`, and `ShopProfiles` with zero data loss and zero schema drift (`DatabaseMigrator.EnsureCurrent`).
  - Employee deletion MUST remain soft-delete (`Employee.IsDeleted = true`) while leaving the linked `Person` intact, so shared `Person` roles (`Customer`, `Seller`, `User`, `ShopLabels.ZoneMobile`) and historical `Transactions` are never broken or cascade-deleted.
- **Repository rules (`AGENTS.md` / `.agents/project.md`):**
  - Keep project-wide usings in each project's `GlobalUsings.cs`; keep new and modified feature files free of redundant `using` statements.
  - Never touch `src/MobileShop.Api`, `src/MobileShop.Scripts`, or `.github/`. Only add required `NotImplementedException` stubs to `Services/DataServices/Api/ApiReportsDataService.cs` and `Services/DataServices/Api/ApiProductsDataService.cs` when their interfaces gain new methods.
  - Commit with Conventional Commits, no `Co-authored-by`, `git add` named files only (never `-A` or `.`).
  - **Do not implement production code during planning/review:** this plan is reviewed in Job A before the Actor executes Stage 1.


## Reviewer Briefing
- **Step 1.1 (`MEDIUM` risk, `HIGH` confidence):** Adds `EmployeeListItemViewModel`, `EmployeeInputModel`, and four methods (`GetEmployeesAsync`, `CreateEmployeeAsync`, `UpdateEmployeeAsync`, `SoftDeleteEmployeeAsync`) to `IReportsDataService`, `ReportsDataService`, and `ApiReportsDataService`. Key invariants: creating an employee creates a fresh `Person` + `Employee` (matching `PeopleDataService.CreateCustomerAsync`/`CreateSellerAsync`, avoiding `IX_Employees_PersonId` unfiltered unique-index collisions after soft-delete), rejects creating `"Zone Mobile"` (`ShopLabels.ZoneMobile`), forbids renaming `"Zone Mobile"` on edit (protecting `ShopPartyResolver`), enforces active share total `<= 100%` whenever `IsActive == true` (while allowing `IsActive == false` edits/deactivations to repair or park inactive employees), avoids `SaveChangesAsync() == 0` false failures on unchanged edits, and soft-deletes only `Employee.IsDeleted = true` without deleting `Person`.
- **Step 2.1 (`HIGH` risk, `HIGH` confidence):** Wires Employee management into `Reports/ProfitLoss.cshtml(.cs)` (`#distribution` tab-pane) and `wwwroot/js/distribution-shares.js`. Two subtle ASP.NET Core / Bootstrap traps are explicitly neutralized: (1) `EmployeeInputModel` is passed as a handler parameter (`OnPostAddEmployeeAsync(EmployeeInputModel employeeInput)`, `OnPostEditEmployeeAsync(int employeeId, EmployeeInputModel employeeInput)`) rather than a class-level `[BindProperty]`, preventing `ModelState` cross-contamination with `OnPostSaveSharesAsync` and `OnPostDeleteEmployeeAsync`; (2) `#addEmployeeModal` and `#editEmployeeModal` set `data-bs-focus="false"` so Bootstrap's focus trap does not pull keyboard focus back out of the `document.body`-mounted `.jalali-picker-panel` (`HireDate`; ArrowDown in the input calls `focusFirstDay()`), accepting that these two modals lose Bootstrap's initial focus and focus trap (the JS focuses the first field on `shown.bs.modal` instead), and `#profitLossTabs` auto-activates `#distribution-tab` when `data-active-tab="distribution"` is emitted on any distribution/employee error return. Also emits `<input type="hidden" name="employeeInput.IsActive" value="false" />` after the `IsActive` checkbox in `#addEmployeeModal`/`#editEmployeeModal` so unchecking submits `false`, wires employee modal/tab JS independently of `#editSharesModal`, and guards `LoadAsync()` with `?? []` on `GetEmployeesAsync()` so existing Moq setups in `ProfitLossTests` stay green.
- **Step 3.1 (`MEDIUM` risk, `HIGH` confidence):** Adds `InventorySearchResult` and `IProductsDataService.SearchInventoryAsync(string? query, string? type = null, string? availability = null, int take = 20)` across all 13 product profiles (`Phone`, `Apple ID`, `Glass`, `Tablet`, `Smart Watch`, `Laptop`, `Cable`, `Charger`, `Power Bank`, `Portable Storage`, `Headphone`, `Case`, `Camera Lens Protector`), matching whitespace-split tokens across Type, Name (`Manufacturer Model` or Apple ID customer), Manufacturer, Model, Identifier (`IMEI1`/`Barcode`/`Email`), `Phone.IMEI2`, `Product.Barcode`, `Color`, `PartNumberLabel`, and `ModelFits` (`Case`/`Glass`/`CameraLensProtector`; projected as a list with `.ToList()` in an object initializer exactly like `GetDetailsAsync`, then joined in memory — never `string.Join` inside the EF query), and populates `Price = product.Price` on all 13 branches of `ProductsDataService.GetDetailsAsync`. Matching, ordering and `TotalCount` run in memory (like `SearchSelectableProductsAsync`), and a real-SQLite smoke test proves the EF projections translate.
- **Step 4.1 (`MEDIUM` risk, `HIGH` confidence):** Adds Quick Inventory Search + on-demand details modal to `Pages/Index.cshtml(.cs)` (`IndexModel(IHomeDataService, IProductsDataService)`) and `wwwroot/js/dashboard-inventory-search.js`. Supports both debounced live JSON search (`?handler=SearchInventory`) and bookmarkable/no-JS GET fallback (`?q=...`), plus on-demand product details (`?handler=ProductDetails&id=...&type=...`) formatted server-side (`DashboardProductDetailsViewModel` with `ToToman()` and `ToJalaliDateString()`) and rendered strictly via DOM `createElement` + `textContent` (zero `innerHTML`).
- **Decisions to confirm before Stage 1:** Assumption A1 (adding an employee always creates a new `Person`; editing renames a shared `Person`) and Assumption A3 (all four stages in one plan). Both are recorded with defaults; confirm or change them before Stage 1 starts.

## Shared Contracts & Migration Conventions
- **Zero-migration upgrade guarantee (`mobileshop update`):**
  - `AppDbContext`, `AppDbContextModelSnapshot.cs`, `Dal/Migrations/*`, `Dal/Initialization/SampleDataInitializer.cs`, and `Dal/Initialization/sample-data.json` remain untouched (`SampleDataSeedTests` continues asserting `2` active and `4` inactive seeded employees, `17` products, `26` transactions).
  - Existing `Employees` rows in `v0.3.0` databases (both active and inactive, including shared `Person` rows such as `Zone Mobile` or `Seller`/`Customer` records) load cleanly into `Reports -> Distribution -> Employees` and remain editable/removable without touching `People` or `Transactions`.
- **Canonical product type route keys (matching `Products/Index.cshtml` & `ProductsDataService.NormalizeDetailsType`):**
  - `"all"`, `"phone"`, `"appleid"`, `"glass"`, `"tablet"`, `"smartwatch"`, `"laptop"`, `"cable"`, `"charger"`, `"powerbank"`, `"portablestorage"`, `"headphone"`, `"case"`, `"cameralensprotector"`.
- **Employee validation rules (shared by Service & Web):**
  - `FirstName`: required, trimmed, max 50 chars.
  - `LastName`: required, trimmed, max 50 chars.
  - `PhoneNumber`: required, trimmed, max 20 chars.
  - `SharePercent`: integer `0..100`.
  - `HireDate`: required `DateTime` (Jalali string in UI via `JalaliDateTimeModelBinder`, rendered with `.ToJalaliDateString()`).
  - `IsActive`: `bool` (when `true`, active employees' total `SharePercent` across all non-deleted active employees must be `<= 100`).
  - `Notes`: optional, trimmed, max 500 chars (`null` when empty/whitespace).
  - `ShopLabels.ZoneMobile` (`"Zone Mobile"`): cannot be created as a new employee (avoids duplicate `"Zone Mobile"` `Person` ambiguity in `ShopPartyResolver`) and an existing `"Zone Mobile"` employee's `FirstName`/`LastName` cannot be renamed away from `"Zone Mobile"`.

## Assumptions & Open Decisions
- **Assumption A1 (Employee `Person` creation vs linking existing `People`):** Adding an employee creates a new `Person` + `Employee` (mirroring `CreateCustomerAsync` and `CreateSellerAsync` in `PeopleDataService`), while editing/deleting operates on existing `Employee` rows regardless of whether their `Person` was previously seeded or shared. No `Person` picker is added unless requested later, avoiding `IX_Employees_PersonId` collisions on soft-deleted rows without requiring a schema migration.
  - Accepted consequences (confirm before Stage 1): Edit renames the shared `Person` (sample data: Employee 1 is `Zone Mobile` itself, shared with a Seller, a Customer and the User; Employees 2 and 3 share their `Person` with a Seller and a Customer; renaming any of them renames that profile everywhere, and the `Zone Mobile` rename guard protects only the shop); Add always creates a second `People` row, even when the same person already exists as a Customer or Seller; a `Person` picker, or reactivating a soft-deleted employee, would change Steps 1.1 and 2.1 and needs a re-plan.
- **Assumption A2 (Dashboard initial state):** When `Q` is empty and both `Type` and `Availability` are `"all"` (default), the Dashboard search results table stays hidden so the Dashboard remains clean and fast; typing in the search bar or choosing a specific type/availability filter surfaces results immediately (capped at `take: 20` with total match count displayed).
- **Assumption A3 (plan scope):** this file carries Stages 1–4 (the four `TODO.md` stage lines) although `planner.md` normally plans only the current stage. Each stage has its own group under `## Global Definition of Done`. Stages 2–4 describe code that does not exist yet; if a one-stage layout is preferred, trim them after Stage 1 passes Job B and re-plan each against the code as it then stands.

---

# Stage 1 — Add Employee management (Add, Change, Delete) to Reports service layer and tests

## ~~[x] Step 1.1 — Employee view/bind models, `IReportsDataService`, `ReportsDataService` CRUD, and `ApiReportsDataService` stub~~
- Files:
  - inspect: `Models/Entities/Employee.cs`, `Models/Entities/Person.cs`, `Models/Settings/ShopLabels.cs`, `Models/ViewModels/Web/ServiceResult.cs`, `Models/ViewModels/Web/BindModels/CreateCustomerInputModel.cs`, `Services/DataServices/Interfaces/IReportsDataService.cs`, `Services/DataServices/Dal/ReportsDataService.cs`, `Services/DataServices/Api/ApiReportsDataService.cs`, `Services/DataServices/Dal/PeopleDataService.cs`
  - create: `Models/ViewModels/Web/EmployeeListItemViewModel.cs`, `Models/ViewModels/Web/BindModels/EmployeeInputModel.cs`
  - modify: `Services/DataServices/Interfaces/IReportsDataService.cs`, `Services/DataServices/Dal/ReportsDataService.cs`, `Services/DataServices/Api/ApiReportsDataService.cs`
  - do not touch: `Models/Entities/*`, `Models/GlobalUsings.cs`, `Services/GlobalUsings.cs`, `Dal/*`, `Web/*`, `src/MobileShop.Api/*`
- Symbols:
  - `EmployeeListItemViewModel` (`Id`, `FirstName`, `LastName`, `PhoneNumber`, `SharePercent`, `HireDate`, `IsActive`, `Notes`, `FullName`)
  - `EmployeeInputModel` (`FirstName`, `LastName`, `PhoneNumber`, `SharePercent`, `HireDate`, `IsActive`, `Notes`)
  - `IReportsDataService.GetEmployeesAsync()`, `IReportsDataService.CreateEmployeeAsync(EmployeeInputModel)`, `IReportsDataService.UpdateEmployeeAsync(int, EmployeeInputModel)`, `IReportsDataService.SoftDeleteEmployeeAsync(int)`
  - `ReportsDataService.GetEmployeesAsync()`, `ReportsDataService.CreateEmployeeAsync(EmployeeInputModel)`, `ReportsDataService.UpdateEmployeeAsync(int, EmployeeInputModel)`, `ReportsDataService.SoftDeleteEmployeeAsync(int)`
  - `ApiReportsDataService` stubs for the 4 new methods
- Current -> Desired:
  - Currently `IReportsDataService` / `ReportsDataService` only reads active employee shares (`GetActiveEmployeeSharesAsync`) and updates active share percentages (`UpdateEmployeeSharesAsync`); there is no service contract to list all employees (active + inactive), create an employee, edit employee fields/active status, or soft-delete an employee.
  - Add full Employee CRUD (`GetEmployeesAsync`, `CreateEmployeeAsync`, `UpdateEmployeeAsync`, `SoftDeleteEmployeeAsync`) to `IReportsDataService` / `ReportsDataService` (and `NotImplementedException` stubs on `ApiReportsDataService`) keeping `ReportsDataService`'s existing constructor `(IBaseRepo<Transaction> transactions, IBaseRepo<Employee> employees, ILogger<ReportsDataService> logger)` unchanged.
- Change:
  1. Create `Models/ViewModels/Web/EmployeeListItemViewModel.cs` (namespace `MobileShop.Models.ViewModels.Web;`, no local `using`s):
     ```csharp
     public sealed record EmployeeListItemViewModel(
         int Id,
         string FirstName,
         string LastName,
         string PhoneNumber,
         int SharePercent,
         DateTime HireDate,
         bool IsActive,
         string? Notes)
     {
         public string FullName => $"{FirstName} {LastName}".Trim();
     }
     ```
  2. Create `Models/ViewModels/Web/BindModels/EmployeeInputModel.cs` (namespace `MobileShop.Models.ViewModels.Web.BindModels;`, no local `using`s):
     - `[Required(ErrorMessage = "First name is required.")] [StringLength(50, ErrorMessage = "First name cannot exceed 50 characters.")] public string FirstName { get; set; } = string.Empty;`
     - `[Required(ErrorMessage = "Last name is required.")] [StringLength(50, ErrorMessage = "Last name cannot exceed 50 characters.")] public string LastName { get; set; } = string.Empty;`
     - `[Required(ErrorMessage = "Phone number is required.")] [StringLength(20, ErrorMessage = "Phone number cannot exceed 20 characters.")] public string PhoneNumber { get; set; } = string.Empty;`
     - `[Range(0, 100, ErrorMessage = "Share percent must be between 0 and 100.")] public int SharePercent { get; set; }`
     - `[Required(ErrorMessage = "Hire date is required.")] public DateTime? HireDate { get; set; }`
     - `public bool IsActive { get; set; } = true;`
     - `[StringLength(500, ErrorMessage = "Notes cannot exceed 500 characters.")] public string? Notes { get; set; }`
  3. Update `IReportsDataService.cs` adding XML-documented methods:
     - `Task<IReadOnlyList<EmployeeListItemViewModel>> GetEmployeesAsync();`
     - `Task<ServiceResult> CreateEmployeeAsync(EmployeeInputModel input);`
     - `Task<ServiceResult> UpdateEmployeeAsync(int employeeId, EmployeeInputModel input);`
     - `Task<ServiceResult> SoftDeleteEmployeeAsync(int employeeId);`
  4. Implement all four methods in `ReportsDataService.cs`:
     - `GetEmployeesAsync()`: project via `employees.SelectAllAsync(e => new EmployeeListItemViewModel(e.Id, e.PersonNavigation.FirstName, e.PersonNavigation.LastName, e.PersonNavigation.PhoneNumber, e.SharePercent, e.HireDate, e.IsActive, e.Notes))`, then order **in-memory** (`OrderByDescending(e => e.IsActive).ThenByDescending(e => e.SharePercent).ThenBy(e => e.FirstName, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.LastName, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Id)`) so SQLite EF translation never sees `OrdinalIgnoreCase`, and return `.ToList()`. (Global query filter automatically excludes `IsDeleted = true`, while including both `IsActive == true` and `IsActive == false`.)
     - Shared private validation helper `ValidateEmployeeInput(EmployeeInputModel input)` returning trimmed `(FirstName, LastName, PhoneNumber, Notes)` or a failure `ServiceResult`:
       - Reject null `input`, blank `FirstName`/`LastName`/`PhoneNumber`, length overflows (`50`/`50`/`20`/`500`), `SharePercent is < 0 or > 100`, or `HireDate is null` (`"Hire date is required."`).
     - `CreateEmployeeAsync(EmployeeInputModel input)`:
       - Validate normalized input.
       - Reject if `string.Equals($"{firstName} {lastName}", ShopLabels.ZoneMobile, StringComparison.OrdinalIgnoreCase)` with `new ServiceResult(false, $"{ShopLabels.ZoneMobile} is reserved for the shop.")`.
       - If `input.IsActive`: compute `otherActiveTotal = (await employees.SelectAllAsync(e => e.IsActive, e => e.SharePercent)).Sum()`; if `otherActiveTotal + input.SharePercent > 100`, return `new ServiceResult(false, $"Active employee shares total {otherActiveTotal + input.SharePercent}%; it cannot exceed 100%.")`.
       - Create `new Employee { SharePercent = input.SharePercent, HireDate = input.HireDate!.Value, IsActive = input.IsActive, Notes = notes, PersonNavigation = new Person { FirstName = firstName, LastName = lastName, PhoneNumber = phoneNumber } }` and persist via `await employees.AddAsync(employee)`. If `<= 0`, log warning and return failure; otherwise log info and return `new ServiceResult(true, null, null, employee.Id)`.
     - `UpdateEmployeeAsync(int employeeId, EmployeeInputModel input)`:
       - If `employeeId <= 0`, return `new ServiceResult(false, "The employee could not be found.")`.
       - Validate normalized input.
       - Load tracked `var employee = await employees.FindTrackedWithIncludesAsync(employeeId, "PersonNavigation");` — if `null`, return `new ServiceResult(false, "The employee could not be found.")`.
       - Guard `ShopLabels.ZoneMobile`: let `existingFullName = $"{employee.PersonNavigation.FirstName} {employee.PersonNavigation.LastName}".Trim()`; if `string.Equals(existingFullName, ShopLabels.ZoneMobile, StringComparison.Ordinal)` and `!string.Equals($"{firstName} {lastName}", ShopLabels.ZoneMobile, StringComparison.Ordinal)`, return `new ServiceResult(false, $"{ShopLabels.ZoneMobile} cannot be renamed.")`.
       - Also if `!string.Equals(existingFullName, ShopLabels.ZoneMobile, StringComparison.Ordinal)` and `string.Equals($"{firstName} {lastName}", ShopLabels.ZoneMobile, StringComparison.OrdinalIgnoreCase)`, return `new ServiceResult(false, $"{ShopLabels.ZoneMobile} is reserved for the shop.")`.
       - If `input.IsActive`: compute `otherActiveTotal = (await employees.SelectAllAsync(e => e.IsActive && e.Id != employeeId, e => e.SharePercent)).Sum()`; if `otherActiveTotal + input.SharePercent > 100`, return `new ServiceResult(false, $"Active employee shares total {otherActiveTotal + input.SharePercent}%; it cannot exceed 100%.")`.
       - Check if any value actually changed (`PersonNavigation.FirstName`, `LastName`, `PhoneNumber`, `SharePercent`, `HireDate`, `IsActive`, `Notes`). If nothing changed, return `new ServiceResult(true, null, null, employee.Id)` without calling `SaveChangesAsync()` (avoids false `updated == 0` failure on a no-op save).
       - Apply changes and call `await employees.SaveChangesAsync()`; log info and return `new ServiceResult(true, null, null, employee.Id)`.
     - `SoftDeleteEmployeeAsync(int employeeId)`:
       - If `employeeId <= 0`, return `new ServiceResult(false, "The employee could not be found.")`.
       - Load `var employee = await employees.FindAsync(employeeId);` — if `null`, return `new ServiceResult(false, "The employee could not be found.")`.
       - Set `employee.IsDeleted = true;` (do NOT delete `PersonNavigation`, preserving shared `Customer`/`Seller`/`User`/`Zone Mobile` records) and call `await employees.SaveChangesAsync()`. Return `new ServiceResult(true, null, null, employee.Id)`.
  5. Update `ApiReportsDataService.cs` with `NotImplementedException` stubs matching `IReportsDataService` (same pattern as existing methods).
- Depends on: none
- Edge cases / error handling:
  - Whitespace-only `FirstName`, `LastName`, `PhoneNumber` rejected even if ASP.NET model binding bypassed data annotations.
  - Inactive employees (`IsActive == false`) may hold any `SharePercent` `0..100` without triggering the active `<= 100%` sum cap; activating an employee (`false -> true`) validates `(other active total + SharePercent) <= 100`.
  - No-op edit (`Save` without changes) succeeds cleanly without `SaveChangesAsync() == 0` errors.
  - Soft-deleted employee disappears immediately from `GetEmployeesAsync()`, `GetActiveEmployeeSharesAsync()`, and `GetDistributionRowsAsync()`, returning their share back to `Shop`, while leaving `People` intact.
- Tests: none in this step (added in Step 1.2).
- Verify: CI green (`Action: #<run> — Success`) on this step's push (CI is the only gate; no local `dotnet build`/`test` unless the user asks or CI is unavailable).
- Done when: models, `IReportsDataService`, `ReportsDataService`, and `ApiReportsDataService` match all contracts and CI is green on the step's push.
- Risk: MEDIUM
- Confidence: HIGH

---

## ~~[x] Step 1.2 — Service unit tests for Employee CRUD, share invariants, `Zone Mobile` guard, and Stage 1 validation~~
- Files:
  - inspect: `Tests/Services/DataServices/Dal/ReportsDataServiceTests.cs`
  - modify: `Tests/Services/DataServices/Dal/ReportsDataServiceTests.cs`
  - do not touch: `Models/*`, `Dal/*`, `Services/*`, `Web/*`, `src/MobileShop.Api/*`
- Symbols: `ReportsDataServiceTests`
- Current -> Desired:
  - `ReportsDataServiceTests` currently tests P&L rows/trend/totals, `GetDistributionRowsAsync`, `GetActiveEmployeeSharesAsync`, and `UpdateEmployeeSharesAsync`, with no tests for `GetEmployeesAsync`, `CreateEmployeeAsync`, `UpdateEmployeeAsync`, or `SoftDeleteEmployeeAsync`.
  - Add thorough unit tests proving all CRUD paths, active-share cap enforcement, inactive employee lifecycle, `Zone Mobile` protection, no-op update safety, and `Person` preservation on soft-delete.
- Change:
  1. Add tests to `ReportsDataServiceTests.cs`:
     - `GetEmployeesAsync_returns_active_and_inactive_ordered_and_excludes_soft_deleted`
     - `CreateEmployeeAsync_creates_person_and_employee_and_appears_in_distribution`
     - `CreateEmployeeAsync_rejects_active_employee_when_total_exceeds_100`
     - `CreateEmployeeAsync_allows_inactive_employee_regardless_of_active_share_total`
     - `CreateEmployeeAsync_rejects_reserved_zone_mobile_name_and_blank_required_fields`
     - `UpdateEmployeeAsync_updates_person_and_employee_fields_and_supports_noop_save`
     - `UpdateEmployeeAsync_rejects_activating_or_raising_share_past_100_while_allowing_deactivation`
     - `UpdateEmployeeAsync_blocks_renaming_zone_mobile_employee`
     - `SoftDeleteEmployeeAsync_marks_employee_deleted_preserves_person_and_removes_from_distribution`
     - `SoftDeleteEmployeeAsync_returns_failure_for_unknown_or_already_deleted_employee`
- Depends on: Step 1.1
- Edge cases / error handling:
  - Tests use `Context.ChangeTracker.Clear()` before verifying persisted state, and `IgnoreQueryFilters()` when asserting `Employee.IsDeleted == true` and `Person` still exists (`IsDeleted == false`).
- Tests: 10 new facts in `ReportsDataServiceTests.cs`.
- Verify:
  - CI green (`Action: #<run> — Success`).
  - Stage 1 graph refresh: run `graphify update .` and commit updated `graphify-out/` files by name in a separate `chore(graph): refresh knowledge graph after Stage 1` commit.
- Done when: all new and existing `ReportsDataServiceTests` pass in CI and Stage 1 graph commit is pushed.
- Risk: LOW
- Confidence: HIGH

---

# Stage 2 — Wire Employee management UI into Reports > Distribution panel and PageModel tests

## ~~[x] Step 2.1 — `ProfitLoss` PageModel handlers, Razor UI in `#distribution` tab, modals, and `distribution-shares.js`~~
- Files:
  - inspect: `Web/Pages/Reports/ProfitLoss.cshtml.cs`, `Web/Pages/Reports/ProfitLoss.cshtml`, `Web/wwwroot/js/distribution-shares.js`, `Web/wwwroot/css/surfaces.css`, `Web/wwwroot/css/overlays.css`, `Web/wwwroot/js/jalali-datepicker.js`
  - modify: `Web/Pages/Reports/ProfitLoss.cshtml.cs`, `Web/Pages/Reports/ProfitLoss.cshtml`, `Web/wwwroot/js/distribution-shares.js`
  - do not touch: `Models/*`, `Dal/*`, `Services/*`, `src/MobileShop.Api/*`
- Symbols:
  - `ProfitLossModel.Employees`, `ProfitLossModel.AddEmployeeError`, `ProfitLossModel.EditEmployeeError`, `ProfitLossModel.DeleteEmployeeError`, `ProfitLossModel.PostedEmployee`, `ProfitLossModel.PostedEditEmployeeId`, `ProfitLossModel.ActiveTab`, `ProfitLossModel.OnPostAddEmployeeAsync`, `ProfitLossModel.OnPostEditEmployeeAsync`, `ProfitLossModel.OnPostDeleteEmployeeAsync`
  - `ProfitLoss.cshtml` (`#distribution`, `#addEmployeeModal`, `#editEmployeeModal`, `#employeesTable`)
  - `distribution-shares.js`
- Current -> Desired:
  - Currently `#distribution` only shows `Total profit`, the `Edit shares` button/modal (for active employees only), and the `DistributionRows` table; there is no UI to view inactive employees or to add, edit, or delete employees.
  - Add an `Employees` management panel directly inside the `#distribution` tab-pane with `Add employee` modal, per-row `Edit` modal, and inline `Remove` confirmation form, preserving the selected date range (`Mode`, `Preset`, `From`, `To`) and returning to `#distribution`.
- Change:
  1. Update `ProfitLoss.cshtml.cs`:
     - Add properties (NONE decorated with `[BindProperty]` so `OnPostSaveSharesAsync` and `OnPostDeleteEmployeeAsync` never suffer `ModelState` pollution from employee form validation):
       - `public IReadOnlyList<EmployeeListItemViewModel> Employees { get; private set; } = [];`
       - `public string? AddEmployeeError { get; private set; }`
       - `public string? EditEmployeeError { get; private set; }`
       - `public string? DeleteEmployeeError { get; private set; }`
       - `public EmployeeInputModel PostedEmployee { get; private set; } = new() { HireDate = DateTime.Today, IsActive = true };`
       - `public int? PostedEditEmployeeId { get; private set; }`
       - `public string ActiveTab { get; private set; } = "profit";`
     - Update `LoadAsync()`:
       - Add `Employees = await dataService.GetEmployeesAsync() ?? [];` (null-coalescing protects existing `ProfitLossTests` mock setups).
     - In `OnPostSaveSharesAsync()`: on error, also set `ActiveTab = "distribution";` so re-rendered page activates the Distribution tab behind `#editSharesModal`.
     - Add `OnPostAddEmployeeAsync(EmployeeInputModel employeeInput)`:
       - Validate `ModelState` first (catches `JalaliDateTimeModelBinder` invalid Shamsi date errors as well as `EmployeeInputModel` data annotations!). If `!ModelState.IsValid`: set `AddEmployeeError` to the first non-empty error message in `ModelState` (fallback `"Please correct the employee details."`), set `PostedEmployee = employeeInput`, `ActiveTab = "distribution"`, `await ResolveBoundsAsync(); await LoadAsync(); return Page();`.
       - Call `var result = await dataService.CreateEmployeeAsync(employeeInput);`.
       - On `!result.Succeeded`: set `AddEmployeeError = result.Message ?? "The employee could not be added."`, `PostedEmployee = employeeInput`, `ActiveTab = "distribution"`, `await ResolveBoundsAsync(); await LoadAsync(); return Page();`.
       - On success: set `SuccessMessage = "Employee added.";` and `RedirectToPage("/Reports/ProfitLoss", null, new { Mode, Preset, From = From?.ToJalaliDateString(), To = To?.ToJalaliDateString() }, "distribution")`.
     - Add `OnPostEditEmployeeAsync(int employeeId, EmployeeInputModel employeeInput)`:
       - Same `ModelState` check; on invalid, set `EditEmployeeError`, `PostedEditEmployeeId = employeeId`, `PostedEmployee = employeeInput`, `ActiveTab = "distribution"`, reload bounds/data, `return Page();`.
       - Call `var result = await dataService.UpdateEmployeeAsync(employeeId, employeeInput);`.
       - On `!result.Succeeded`: set `EditEmployeeError = result.Message ?? "The employee could not be updated."`, `PostedEditEmployeeId = employeeId`, `PostedEmployee = employeeInput`, `ActiveTab = "distribution"`, reload bounds/data, `return Page();`.
       - On success: set `SuccessMessage = "Employee updated.";` and redirect to `/Reports/ProfitLoss` with `Mode`, `Preset`, `From`, `To`, fragment `"distribution"`.
     - Add `OnPostDeleteEmployeeAsync(int employeeId)`:
       - Call `var result = await dataService.SoftDeleteEmployeeAsync(employeeId);`.
       - On `!result.Succeeded`: set `DeleteEmployeeError = result.Message ?? "The employee could not be removed."`, `ActiveTab = "distribution"`, `await ResolveBoundsAsync(); await LoadAsync(); return Page();`.
       - On success: set `SuccessMessage = "Employee removed.";` and redirect to `/Reports/ProfitLoss` with `Mode`, `Preset`, `From`, `To`, fragment `"distribution"`.
  2. Update `ProfitLoss.cshtml`:
     - Add `data-active-tab="@Model.ActiveTab"` on `#profitLossTabs`.
     - Inside `#distribution` tab-pane:
       - Top action bar right below `stat-grid`:
         - Left/primary or right-aligned action group (`.d-flex.justify-content-end.gap-2.my-2`):
           - Always show `<button type="button" class="btn btn-primary btn-sm" data-bs-toggle="modal" data-bs-target="#addEmployeeModal">Add employee</button>`
           - When `Model.EditableShares.Count > 0`, also show the existing `Edit shares` button.
         - If `Model.EditableShares.Count == 0`, keep `<p class="text-muted small my-2">No active employees.</p>` for clarity.
       - Keep `DistributionRows` table untouched.
       - Below `DistributionRows`, add `<section class="form-section mt-4" aria-labelledby="employees-heading">`:
         - Header row: `<h2 id="employees-heading" class="form-section__title mb-0">Employees</h2>` + count badge/text (`@Model.Employees.Count total`).
         - If `Model.DeleteEmployeeError is not null`: `<div class="alert alert-danger mt-2" role="alert">@Model.DeleteEmployeeError</div>`.
         - If `Model.Employees.Count == 0`: `<partial name="_EmptyState" model='("No employees yet", "Add an employee to configure profit distribution shares.")' />`.
         - Otherwise render `.table-responsive` -> `<table class="data-table" id="employeesTable">` with columns: `Name`, `Phone`, `Hire date`, `Share %`, `Status`, `Notes`, `Actions`:
           - Status uses `.status-chip status-chip--@(employee.IsActive ? "available" : "sold")` (`"Active"` / `"Inactive"`).
           - `Actions`:
             - `<button type="button" class="btn btn-outline-secondary btn-sm" data-edit-employee data-employee-id="@employee.Id" data-first-name="@employee.FirstName" data-last-name="@employee.LastName" data-phone-number="@employee.PhoneNumber" data-share-percent="@employee.SharePercent" data-hire-date="@employee.HireDate.ToJalaliDateString()" data-is-active="@(employee.IsActive ? "true" : "false")" data-notes="@(employee.Notes ?? string.Empty)">Edit</button>`
             - Sibling inline `<form method="post" asp-page-handler="DeleteEmployee" class="d-inline" data-delete-employee-form data-employee-name="@employee.FullName">` containing hidden `employeeId`, `Mode`, `Preset`, `From`, `To`, and `<button type="submit" class="btn btn-outline-danger btn-sm">Remove</button>`.
     - Add `#addEmployeeModal` and `#editEmployeeModal` (outside `#profitLossTabsContent`, sibling to `#editSharesModal`):
       - Both have `data-bs-focus="false"` (Bootstrap's focus trap would otherwise pull keyboard focus back out of the `document.body`-mounted `.jalali-picker-panel`: ArrowDown in the date input calls `focusFirstDay()`, which moves focus into the panel; accepted trade-off: these two modals lose Bootstrap's initial focus and focus trap, which the JS compensates for below) and `data-open-on-load="@(Model.AddEmployeeError is not null ? "true" : "false")"` / `data-open-on-load="@(Model.EditEmployeeError is not null ? "true" : "false")"`.
       - Both carry hidden `Mode`, `Preset`, `From`, `To` (`ToJalaliDateString()`).
       - Each modal has its own form: `<form id="addEmployeeForm" method="post" asp-page-handler="AddEmployee">` in `#addEmployeeModal` and `<form id="editEmployeeForm" method="post" asp-page-handler="EditEmployee">` in `#editEmployeeModal` (the form tag helper adds the antiforgery token). `#editEmployeeForm` also carries a hidden `employeeId` (handler parameter `int employeeId`), set by the `[data-edit-employee]` click handler.
       - Modal error alerts carry `data-employee-error` so client JS can dismiss stale server errors if the user closes an error modal and reopens via `Add employee` / row `Edit`.
       - Fields bound with `name="employeeInput.FirstName"`, `employeeInput.LastName`, `employeeInput.PhoneNumber`, `employeeInput.SharePercent` (`type="number" min="0" max="100" step="1"`), `employeeInput.HireDate` (`type="text" data-jalali-date placeholder="1405/01/01"`), `employeeInput.IsActive` (`<input type="checkbox" ... name="employeeInput.IsActive" value="true" ... />` immediately followed by `<input type="hidden" name="employeeInput.IsActive" value="false" />` so unchecking submits `false` rather than keeping `EmployeeInputModel`'s `true` default), `employeeInput.Notes` (`textarea maxlength="500"`).
       - `#addEmployeeModal` defaults `HireDate` to `(Model.AddEmployeeError is not null ? Model.PostedEmployee.HireDate : DateTime.Today)?.ToJalaliDateString()`, `SharePercent` to `Model.AddEmployeeError is not null ? Model.PostedEmployee.SharePercent : 0`, `IsActive` checked unless `AddEmployeeError is not null && !Model.PostedEmployee.IsActive`.
       - `#editEmployeeModal` renders `Model.PostedEditEmployeeId` and `Model.PostedEmployee` values when `Model.EditEmployeeError is not null`, and updates fields dynamically from `data-*` attributes when clicking an `Edit` button.
  3. Update `wwwroot/js/distribution-shares.js`:
     - **Before** the existing `if (!modal || !form) { return; }` guard for `#editSharesModal`/`#editSharesForm` (or by scoping the share editor inside `if (modal && form) { ... }`), wire all Employee & tab behavior so employee management never depends on `#editSharesModal` existing:
       - Activate `#distribution-tab` when `window.location.hash === '#distribution'` OR `tabsEl?.dataset.activeTab === 'distribution'`.
       - Wire `[data-edit-employee]` click handlers: populate `#editEmployeeForm` inputs (`employeeId`, `employeeInput.FirstName`, `LastName`, `PhoneNumber`, `SharePercent`, `HireDate`, `IsActive`, `Notes`), clear/hide any `[data-employee-error]` alert inside `#editEmployeeModal`, and show `#editEmployeeModal` via `bootstrap.Modal.getOrCreateInstance`.
       - Also clear/hide `[data-employee-error]` inside `#addEmployeeModal` when opened via `[data-bs-target="#addEmployeeModal"]`.
       - Auto-open `#addEmployeeModal` / `#editEmployeeModal` when `dataset.openOnLoad === 'true'`.
       - On `shown.bs.modal` of each employee modal, focus its first text input (`employeeInput.FirstName`), because `data-bs-focus="false"` makes Bootstrap skip initial focus.
       - Wire `[data-delete-employee-form]` submit confirmation (`window.confirm('Remove ' + name + ' from employees?')`) cleanly in JS (matching `products-bulk-select.js` instead of inline JS strings with unescaped names).
- Depends on: Step 1.1
- Edge cases / error handling:
  - Employee names containing apostrophes or quotes are safely passed in `data-employee-name` attributes (Razor HTML-encodes attributes) and read via `dataset.employeeName` in JS (never `onsubmit="return confirm('...')"`, which breaks on apostrophes).
  - Keyboard use of the Jalali picker inside `#addEmployeeModal` / `#editEmployeeModal` works because `data-bs-focus="false"` stops Bootstrap's focus trap from pulling focus back out of the `document.body`-mounted panel when ArrowDown calls `focusFirstDay()` (`jalali-datepicker.js`). Mouse clicks never needed the attribute: the panel's `mousedown` handler calls `preventDefault` (`jalali-datepicker.js:246`). Accepted trade-off: Bootstrap neither moves initial focus into these modals nor traps Tab inside them, so the JS focuses the first field on `shown.bs.modal`.
  - Validation errors from `JalaliDateTimeModelBinder` (invalid Shamsi date) or `ReportsDataService` (active shares `> 100%`, `Zone Mobile` rename) reopen the exact modal with the posted fields intact (an invalid Shamsi `HireDate` re-renders empty, because the binder yields `null`) and the `#distribution` tab active.
  - When `Add`/`Edit`/`Delete` succeeds and redirects to `#distribution`, all date-range query params (`Mode`, `Preset`, `From`, `To`) are preserved.
- Tests: added in Step 2.2.
- Verify: CI green (`Action: #<run> — Success`) on this step's push (CI is the only gate; no local `dotnet build`/`test` unless the user asks or CI is unavailable).
- Done when: `ProfitLossModel`, `ProfitLoss.cshtml`, and `distribution-shares.js` wire full employee management inside `#distribution` without breaking any existing `Edit shares` or P&L behavior.
- Risk: HIGH
- Confidence: HIGH

---

## ~~[x] Step 2.2 — `ProfitLossTests` coverage for Employee management handlers and Stage 2 validation~~
- Files:
  - inspect: `Tests/Web/Pages/Reports/ProfitLossTests.cs`
  - modify: `Tests/Web/Pages/Reports/ProfitLossTests.cs`
  - do not touch: `Models/*`, `Dal/*`, `Services/*`, `Web/*`, `src/MobileShop.Api/*`
- Symbols: `ProfitLossTests`
- Current -> Desired:
  - `ProfitLossTests` only covers P&L date presets and `OnPostSaveSharesAsync`.
  - Add coverage for `OnGetAsync` populating `Employees`, and `OnPostAddEmployeeAsync`, `OnPostEditEmployeeAsync`, and `OnPostDeleteEmployeeAsync` (success redirects + `#distribution` + Jalali date params + `TempData` `SuccessMessage`, `ModelState` validation failure re-rendering with `ActiveTab = "distribution"` and modal error state, service error re-rendering with posted values).
- Change:
  1. Update `ProfitLossTests.CreateModel` to also set up `serviceMock.Setup(s => s.GetEmployeesAsync()).ReturnsAsync([...])` and instantiate `TempDataDictionary` when needed for POST tests.
  2. Add tests to `ProfitLossTests.cs`:
     - `OnGetAsync_populates_employees_list`
     - `OnPostAddEmployeeAsync_success_redirects_to_distribution_preserving_dates`
     - `OnPostAddEmployeeAsync_invalid_model_state_rerenders_with_error_and_distribution_tab`
     - `OnPostAddEmployeeAsync_service_failure_rerenders_with_error_and_posted_values`
     - `OnPostEditEmployeeAsync_success_redirects_to_distribution_preserving_dates`
     - `OnPostEditEmployeeAsync_service_failure_rerenders_with_error_and_posted_employee_id`
     - `OnPostDeleteEmployeeAsync_success_redirects_to_distribution_preserving_dates`
     - `OnPostDeleteEmployeeAsync_service_failure_rerenders_with_delete_error_and_distribution_tab`
- Depends on: Step 2.1
- Edge cases / error handling:
  - Existing `OnPostSaveSharesAsync` tests stay unchanged and green; isolation from employee validation comes from the handler-parameter design (no `[BindProperty]` on employee state). PageModel unit tests do not run model binding, so no extra test is claimed for it.
- Tests: 8 new tests in `ProfitLossTests.cs`.
- Verify:
  - CI green (`Action: #<run> — Success`).
  - Stage 2 graph refresh: run `graphify update .` and commit updated `graphify-out/` files by name in a separate `chore(graph): refresh knowledge graph after Stage 2` commit.
- Done when: all `ProfitLossTests` and existing tests pass in CI and Stage 2 graph commit is pushed.
- Risk: LOW
- Confidence: HIGH

---

# Stage 3 — Add Quick Inventory Search and price-populated Details to Products service layer and tests

## ~~[x] Step 3.1 — `InventorySearchResult`, `IProductsDataService.SearchInventoryAsync`, `ProductsDataService` search & `Price` details, and `ApiProductsDataService` stub~~
- Files:
  - inspect: `Models/ViewModels/Web/ProductListItemViewModel.cs`, `Models/ViewModels/Web/ProductDetailsViewModel.cs`, `Services/DataServices/Interfaces/IProductsDataService.cs`, `Services/DataServices/Dal/ProductsDataService.cs`, `Services/DataServices/Api/ApiProductsDataService.cs`, `Services/DataServices/Dal/TransactionsDataService.cs`
  - create: `Models/ViewModels/Web/InventorySearchResult.cs`
  - modify: `Services/DataServices/Interfaces/IProductsDataService.cs`, `Services/DataServices/Dal/ProductsDataService.cs`, `Services/DataServices/Api/ApiProductsDataService.cs`
  - do not touch: `Models/Entities/*`, `Models/GlobalUsings.cs`, `Services/GlobalUsings.cs`, `Dal/*`, `Web/*`, `src/MobileShop.Api/*`
- Symbols:
  - `InventorySearchResult` (`Items`, `TotalCount`)
  - `IProductsDataService.SearchInventoryAsync(string?, string?, string?, int)`
  - `ProductsDataService.SearchInventoryAsync(string?, string?, string?, int)`
  - `ProductsDataService.GetDetailsAsync(int, string)` (populates `Price = product.Price`)
  - `ApiProductsDataService.SearchInventoryAsync(string?, string?, string?, int)`
- Current -> Desired:
  - Currently `IProductsDataService` only has `GetInventoryRowsAsync(type, partNumberId, availability)` (no text query, no `SuggestedPrice` catalog price, no `IMEI2` or `CompatibleModels` matching, no result cap), and `GetDetailsAsync` leaves `ProductDetailsViewModel.Price` at default `0`.
  - Add `SearchInventoryAsync` across all 13 product types with multi-token matching, catalog price (`SuggestedPrice`), unsold-first ordering, and `TotalCount`, and populate `Price = product.Price` in `GetDetailsAsync` across all 13 product types.
- Change:
  1. Create `Models/ViewModels/Web/InventorySearchResult.cs` (namespace `MobileShop.Models.ViewModels.Web;`, no local `using`s):
     ```csharp
     public sealed record InventorySearchResult(
         IReadOnlyList<ProductListItemViewModel> Items,
         int TotalCount);
     ```
  2. Update `IProductsDataService.cs` adding XML-documented method:
     ```csharp
     Task<InventorySearchResult> SearchInventoryAsync(
         string? query,
         string? type = null,
         string? availability = null,
         int take = 20);
     ```
  3. Update `ProductsDataService.cs`:
     - Implement `SearchInventoryAsync(string? query, string? type = null, string? availability = null, int take = 20)`:
       - Normalize `normalizedType = NormalizeDetailsType(type)` (`""` or `"all"` or unrecognized treated as all 13 types), `normalizedAvailability = availability?.Trim().ToLowerInvariant()`, `normalizedQuery = query?.Trim()`, `limit = Math.Clamp(take, 1, 100)`, and `showAll = normalizedType is not ("phone" or "appleid" or "glass" or "tablet" or "smartwatch" or "laptop" or "cable" or "charger" or "powerbank" or "portablestorage" or "headphone" or "case" or "cameralensprotector")` (so `""`, `"all"` and any unrecognized value all mean "every type", exactly as the query below treats them).
       - If `string.IsNullOrWhiteSpace(normalizedQuery)` and `showAll` and `normalizedAvailability is not ("available" or "sold")`: return `new InventorySearchResult([], 0)`.
       - Query only the requested type (or all 13 types when `showAll`), projecting an internal `private sealed record InventorySearchEntry(ProductListItemViewModel Item, string? SecondaryIdentifier, string? Barcode) { public List<string>? CompatibleModels { get; init; } }`:
         - Per-type projection shape: copy the per-type projections of `TransactionsDataService.GetSelectableProductsAsync` (L185–271), which already covers all 13 types and already sets `SuggestedPrice`, `ManufacturerId`/`ManufacturerName` and `ModelId`/`ModelName`, but drop its `direction` predicate; take `Type`, `Name`, `Identifier`, `Color`, `IsSold`, `IsSecondHand` and `PartNumberLabel` (phones only; default `"N/A"`) unchanged from the matching `GetInventoryRowsAsync` branch so the Dashboard rows read exactly like `Products/Index`.
         - `Phone`: `Item` includes `PartNumberLabel`, `SuggestedPrice = phone.ProductNavigation.Price`, `ManufacturerId`, `ManufacturerName`, `ModelId`, `ModelName`; `SecondaryIdentifier = phone.IMEI2`, `Barcode = phone.ProductNavigation.Barcode`.
         - `Apple ID`: `Item` includes `SuggestedPrice = appleId.ProductNavigation.Price`, `ManufacturerId`, `ManufacturerName`, `ModelId`, `ModelName`; `Barcode = appleId.ProductNavigation.Barcode`.
         - `Glass`, `Case`, `Camera Lens Protector`: `Item` includes `SuggestedPrice = product.Price`, `ManufacturerId`, `ManufacturerName`, `ModelId`, `ModelName`; `CompatibleModels = product.<Profile>!.ModelFits.Where(f => !f.IsDeleted).Select(f => f.ModelNavigation.ManufacturerNavigation.Name + " " + f.ModelNavigation.Name).ToList()`, assigned in the object initializer (the repo-proven shape at `ProductsDataService.cs:281` for Glass and `:370` for Case). Never put `string.Join` inside the EF projection: it has no precedent in this repo and its SQLite translation is unverified.
         - `Tablet`, `Smart Watch`, `Laptop`, `Cable`, `Charger`, `Power Bank`, `Portable Storage`, `Headphone`: `Item` includes `SuggestedPrice = product.Price`, `ManufacturerId`, `ManufacturerName`, `ModelId`, `ModelName` (and `Color` for `Tablet`/`SmartWatch`/`Laptop`/`Headphone`).
       - Apply availability filter (`"available"` => `!entry.Item.IsSold`, `"sold"` => `entry.Item.IsSold`).
       - If `!string.IsNullOrWhiteSpace(normalizedQuery)`: split on whitespace (`StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries`) into `tokens`; keep entries where EVERY token matches case-insensitively (`OrdinalIgnoreCase`) in at least one of: `Item.Type`, `Item.Name`, `Item.ManufacturerName`, `Item.ModelName`, `Item.Identifier`, `Item.Color`, `Item.PartNumberLabel`, `SecondaryIdentifier`, `Barcode`, and `string.Join(" ", entry.CompatibleModels ?? [])` (joined in memory after the query has run).
       - Order matches by `entry.Item.IsSold` (available items first), then `entry.Item.Name` (`OrdinalIgnoreCase`), then `entry.Item.ProductId`.
       - Compute `totalCount = matches.Count`, take `limit`, return `new InventorySearchResult(matches.Take(limit).Select(m => m.Item).ToList(), totalCount)`.
     - Update `GetDetailsAsync(int id, string type)`:
       - Add `Price = product.Price` across the 12 `products.SelectAsync(...)` branches (note: `appleid` also queries `products.SelectAsync(...)` in `GetDetailsAsync`) and `Price = phone.ProductNavigation.Price` in the `phone` branch (`phones.SelectAsync(...)`) without changing any existing fields.
  4. Update `ApiProductsDataService.cs` adding the `NotImplementedException` stub for `SearchInventoryAsync`.
- Depends on: none
- Edge cases / error handling:
  - Soft-deleted products (`Product.IsDeleted = true`) are automatically excluded by EF global query filters.
  - Searching by `Phone.IMEI2` or `Phone.Barcode` or `AppleId.Email` or `PartNumber.Code` or `CompatibleModels` (for Case/Glass/CameraLensProtector) finds the matching item even when `ProductListItemViewModel.Identifier` only displays `IMEI1` or `Barcode`.
  - Leaving `GetInventoryRowsAsync` untouched preserves existing `Products/Index` behavior and `ProductsDataServiceTests` contracts.
  - Matching, ordering and `TotalCount` run in memory after each type's rows are loaded, as in `TransactionsDataService.SearchSelectableProductsAsync`; no SQL-side text search is added.
  - Accepted duplication: `SearchInventoryAsync` becomes the third copy of the 13 per-type projections (after `GetInventoryRowsAsync` and `GetSelectableProductsAsync`); extracting a shared helper is out of scope for this plan.
- Tests: added in Step 3.2.
- Verify: CI green (`Action: #<run> — Success`) on this step's push (CI is the only gate; no local `dotnet build`/`test` unless the user asks or CI is unavailable).
- Done when: `SearchInventoryAsync` and `Price`-populated `GetDetailsAsync` are implemented, `ApiProductsDataService` carries the stub, and CI is green on the step's push.
- Risk: MEDIUM
- Confidence: HIGH

---

## ~~[x] Step 3.2 — Unit tests for `SearchInventoryAsync` and `GetDetailsAsync` catalog price, plus Stage 3 validation~~
- Files:
  - inspect: `Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs` (constructor, L19–41), `Tests/Dal/BaseClass/SqliteRepoTestBase.cs`, `Tests/Dal/EfStructures/PartNumberEfTests.cs`
  - create: `Tests/Services/DataServices/Dal/ProductsDataServiceSqliteTests.cs`
  - modify: `Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs`
  - do not touch: `Models/*`, `Dal/*`, `Services/*`, `Web/*`, `src/MobileShop.Api/*`
- Symbols: `ProductsDataServiceTests`, `ProductsDataServiceSqliteTests`
- Current -> Desired:
  - `ProductsDataServiceTests` tests `GetInventoryRowsAsync` and `GetDetailsAsync`, with no tests for `SearchInventoryAsync` or `GetDetailsAsync` returning `Price`.
  - Add targeted tests covering all query modes, filters, soft-deletion, `TotalCount` + `take`, and `Price` in `GetDetailsAsync`, plus a real-SQLite smoke test proving every EF projection in `SearchInventoryAsync` translates (the InMemory provider is lenient and cannot prove that).
- Change:
  1. Add tests to `ProductsDataServiceTests.cs`:
     - `SearchInventoryAsync_returns_empty_when_query_and_filters_are_unset`
     - `SearchInventoryAsync_matches_across_product_types_imei2_barcode_email_part_number_and_color`
     - `SearchInventoryAsync_matches_multi_token_queries_and_compatible_models`
     - `SearchInventoryAsync_filters_by_type_and_availability_orders_available_first_and_reports_total_count`
     - `SearchInventoryAsync_excludes_soft_deleted_products_and_populates_suggested_price`
     - `GetDetailsAsync_populates_catalog_price_for_products`
  2. Create `Tests/Services/DataServices/Dal/ProductsDataServiceSqliteTests.cs` (namespace `MobileShop.Tests.Services.DataServices.Dal;`, no `[Collection]`, no local `using`s): `public class ProductsDataServiceSqliteTests : SqliteRepoTestBase`, with a private `CreateService()` that builds `ProductsDataService` over `Context` from the same 17 `BaseRepo<...>` arguments, in the same order, plus `NullLogger<ProductsDataService>.Instance`, exactly as the `_service = new ProductsDataService(...)` call in the `ProductsDataServiceTests` constructor does (L22–40, including its fully-qualified `MobileShop.Models.Entities.Color`).
     - One fact, `SearchInventoryAsync_translates_on_sqlite_for_every_type_key`: on the empty database, call `SearchInventoryAsync("a", key)` for `key` in `""`, `"all"` and each of the 13 canonical keys, plus `SearchInventoryAsync(null, null, "sold")`, and assert `TotalCount == 0` for each (a query that EF cannot translate throws when it executes, even with zero rows).
     - Limit it to `SearchInventoryAsync`; do not exercise `GetDetailsAsync` here.
- Depends on: Step 3.1
- Edge cases / error handling:
  - Verifies `TotalCount` reflects total matches even when `take` caps returned `Items`, and verifies `Phone` matched via `IMEI2` or `Barcode` is returned cleanly.
  - The EF InMemory provider is lenient about LINQ translation, so `ProductsDataServiceSqliteTests` (real SQLite, temp file) is the guard that every `SearchInventoryAsync` projection translates; functional behaviour stays covered by the InMemory facts.
- Tests: 6 new facts in `ProductsDataServiceTests.cs` (InMemory) + 1 new fact in `ProductsDataServiceSqliteTests.cs` (real SQLite).
- Verify:
  - CI green (`Action: #<run> — Success`).
  - Stage 3 graph refresh: run `graphify update .` and commit updated `graphify-out/` files by name in a separate `chore(graph): refresh knowledge graph after Stage 3` commit.
- Done when: all `ProductsDataServiceTests` and `ProductsDataServiceSqliteTests` pass in CI and Stage 3 graph commit is pushed.
- Risk: LOW
- Confidence: HIGH

---

# Stage 4 — Add Dashboard Quick Inventory Search bar, on-demand details modal, PageModel tests, upgrade verification, and docs

## ~~[x] Step 4.1 — Dashboard Quick Inventory Search UI, `IndexModel` handlers, `DashboardProductDetailsViewModel`, and `dashboard-inventory-search.js`~~
- Files:
  - inspect: `Web/Pages/Index.cshtml.cs`, `Web/Pages/Index.cshtml`, `Web/Pages/Products/Details.cshtml`, `Web/Pages/Shared/_Layout.cshtml`, `Web/wwwroot/css/surfaces.css`, `Web/wwwroot/js/site.js`
  - create: `Models/ViewModels/Web/DashboardProductDetailsViewModel.cs`, `Web/wwwroot/js/dashboard-inventory-search.js`
  - modify: `Web/Pages/Index.cshtml.cs`, `Web/Pages/Index.cshtml`
  - do not touch: `Dal/*`, `Services/*`, `src/MobileShop.Api/*`, `Web/Pages/Products/*`, `Web/Pages/Reports/*`
- Symbols:
  - `ProductDetailSpecItem` (`Label`, `Value`), `DashboardProductTransactionItem` (`DateJalali`, `DirectionLabel`, `FinishedPriceLabel`, `SellerLabel`, `CustomerLabel`), `DashboardProductDetailsViewModel`
  - `IndexModel` (`IHomeDataService`, `IProductsDataService`, `Q`, `Type`, `Availability`, `SearchResults`, `TotalSearchMatches`, `HasSearched`, `TypeOptions`, `AvailabilityOptions`, `ToTypeKey`, `OnGetAsync`, `OnGetSearchInventoryAsync`, `OnGetProductDetailsAsync`)
  - `Pages/Index.cshtml` (`#quick-inventory-search`, `#dashboardInventorySearchForm`, `#dashboardSearchResults`, `#dashboardProductDetailsModal`)
  - `wwwroot/js/dashboard-inventory-search.js`
- Current -> Desired:
  - Currently `Pages/Index.cshtml(.cs)` only shows the 4 stock stat tiles and `Recent transactions` cards, with no inventory search bar or product details lookup on the Dashboard.
  - Add a Quick Inventory Search section to the Dashboard with live debounced search + GET fallback, type and availability filters, concise result rows showing Price + Status + Identifier, and an on-demand `#dashboardProductDetailsModal` displaying full type-specific specs, compatible models, and transaction history.
- Change:
  1. Create `Models/ViewModels/Web/DashboardProductDetailsViewModel.cs` (namespace `MobileShop.Models.ViewModels.Web;`, no local `using`s):
     - `public sealed record ProductDetailSpecItem(string Label, string Value);`
     - `public sealed record DashboardProductTransactionItem(string DateJalali, string DirectionLabel, string FinishedPriceLabel, string SellerLabel, string CustomerLabel);`
     - `public sealed record DashboardProductDetailsViewModel(int ProductId, string Type, string TypeKey, string Title, string Identifier, string PriceLabel, string? Color, string OwnerLabel, bool IsSold, bool IsSecondHand, string GuaranteeLabel, IReadOnlyList<ProductDetailSpecItem> Specs, IReadOnlyList<string> CompatibleModels, IReadOnlyList<DashboardProductTransactionItem> Transactions);`
  2. Update `Web/Pages/Index.cshtml.cs`:
     - Primary constructor: `public class IndexModel(IHomeDataService dataService, IProductsDataService productsService) : PageModel`.
     - Add `[BindProperty(SupportsGet = true)] public string? Q { get; set; }`
     - Add `[BindProperty(SupportsGet = true)] public string? Type { get; set; }`
     - Add `[BindProperty(SupportsGet = true)] public string? Availability { get; set; }`
     - Add `public IReadOnlyList<ProductListItemViewModel> SearchResults { get; private set; } = [];`
     - Add `public int TotalSearchMatches { get; private set; }`
     - Add `public bool HasSearched { get; private set; }`
     - Add `public IReadOnlyList<SelectListItem> TypeOptions { get; } = [...]` (All types + all 13 canonical type keys/labels).
     - Add `public IReadOnlyList<SelectListItem> AvailabilityOptions { get; } = [new("All", "all"), new("Available", "available"), new("Sold", "sold")];`
     - Add `public static string ToTypeKey(string? type) => (type ?? string.Empty).Trim().Replace(" ", string.Empty).ToLowerInvariant();`. For the 13 type labels this equals the `Products/Details.cshtml.cs` type-key switch (`"Apple ID"` -> `"appleid"`, `"Smart Watch"` -> `"smartwatch"`, `"Power Bank"` -> `"powerbank"`, `"Portable Storage"` -> `"portablestorage"`, `"Camera Lens Protector"` -> `"cameralensprotector"`, single words lowercased). It is the only place the key is built: the JSON items, the details DTO and the Razor `data-product-type` / `asp-route-type` attributes all call it.
     - In `OnGetAsync()`: load `Stock`, `RecentTransactions`; normalize `Type` (default `"all"`) and `Availability` (default `"all"`); if `!string.IsNullOrWhiteSpace(Q) || Type != "all" || Availability != "all"`, set `HasSearched = true`, call `var search = await productsService.SearchInventoryAsync(Q, Type, Availability, take: 20);`, and populate `SearchResults` and `TotalSearchMatches`.
     - Add `OnGetSearchInventoryAsync(string? q, string? type = null, string? availability = null)`:
       - Call `await productsService.SearchInventoryAsync(q, type, availability, take: 20);`
       - Return `new JsonResult(new { totalCount = result.TotalCount, items = result.Items.Select(item => new { productId = item.ProductId, type = item.Type, typeKey = ToTypeKey(item.Type), name = item.Name, identifier = item.Identifier, partNumberLabel = item.PartNumberLabel, color = item.Color ?? "N/A", priceLabel = item.SuggestedPrice.ToToman(), isSold = item.IsSold, isSecondHand = item.IsSecondHand }) })`.
     - Add `OnGetProductDetailsAsync(int id, string type)`:
       - Call `var details = await productsService.GetDetailsAsync(id, type ?? string.Empty);`
       - If `details is null`, return `NotFound()`.
       - Map into `DashboardProductDetailsViewModel` using `IsSold = !string.Equals(details.OwnerLabel, "Not sold", StringComparison.Ordinal)`, `TypeKey = ToTypeKey(details.Type)` (see `ToTypeKey` above), `details.Price.ToToman()`, `t.Date.ToJalaliDateString()`, `t.FinishedPrice.ToToman()`, and `BuildSpecs(details)` covering every product type (`Phone`: Part number/Dual SIM/eSIM; `Apple ID`: Password/Q1/Q2/Q3/Notes; `Laptop`: CPU/GPU/Screen size/Device notes; `Tablet`/`Smart Watch`: Device notes; `Cable`: Connector 1/Connector 2/Length/Notes; `Charger`: Wattage/PD/Ports/Notes; `Power Bank`: Capacity/Max wattage/PD/Ports/Port types/Notes; `Portable Storage`: Storage kind/Capacity/Speed/Notes; `Headphone`: Kind/Connection/Noise cancelling/Connector/Microphone/Notes; `Case`: Notes; `Glass`/`Camera Lens Protector`: Notes), plus `CompatibleModels` and `Transactions`, and return `new JsonResult(dto)`.
  3. Update `Web/Pages/Index.cshtml`:
     - Keep `.page-head` and `.stat-grid` at the top, and `<h2>Recent transactions</h2>` below the new search section.
     - Insert `<section class="form-section my-4" id="quick-inventory-search" aria-labelledby="quick-inventory-search-title">` between `.stat-grid` and `<h2>Recent transactions</h2>`:
       - Heading: `<h2 id="quick-inventory-search-title" class="form-section__title">Quick inventory search</h2>` + `<p class="page-head__sub mb-3">Search by name, model, IMEI, barcode, email, part number, or color.</p>`.
       - `<form method="get" id="dashboardInventorySearchForm" class="toolbar" role="search">`:
         - Search input `#dashboardInventoryQuery` (`asp-for="Q"`, `name="q"`, `type="search"`, `class="form-control"`, `placeholder="Search inventory..."`, `aria-label="Search inventory"`)
         - Type select `#dashboardInventoryType` (`asp-for="Type"`, `name="type"`, `asp-items="Model.TypeOptions"`, `class="form-select"`, `aria-label="Filter by product type"`)
         - Availability select `#dashboardInventoryAvailability` (`asp-for="Availability"`, `name="availability"`, `asp-items="Model.AvailabilityOptions"`, `class="form-select"`, `aria-label="Filter by availability"`)
         - `<button type="submit" class="btn btn-primary">Search</button>`
         - `<button type="button" id="dashboardInventoryClear" class="btn btn-outline-secondary @(Model.HasSearched ? "" : "d-none")">Clear</button>`
       - Live status line `<p id="dashboardSearchSummary" class="text-muted small mb-2" role="status" aria-live="polite">...</p>`.
       - Server-rendered `#dashboardSearchResults` (`.table-responsive`, hidden when `!Model.HasSearched` or `Model.SearchResults.Count == 0`) with columns `Type`, `Product`, `Identifier`, `Part number`, `Color`, `Price`, `Status`, `Actions` (each row has `<button type="button" class="btn btn-outline-primary btn-sm" data-quick-details data-product-id="@item.ProductId" data-product-type="@IndexModel.ToTypeKey(item.Type)">Details</button>` and `<a asp-page="/Products/Details" asp-route-id="@item.ProductId" asp-route-type="@IndexModel.ToTypeKey(item.Type)" class="btn btn-outline-secondary btn-sm">Full page</a>`).
       - Empty-state container `#dashboardSearchEmpty` (shown when `HasSearched && SearchResults.Count == 0`, hidden otherwise).
     - Add `#dashboardProductDetailsModal` (Bootstrap 5 modal) with title, identifier/status/price summary, `<dl class="row">` for core + type-specific specs, compatible models list, transaction history table, error alert for failed fetch, and footer links (`Edit`, `Full page`, `Close`).
     - Add `@section Scripts { <script src="~/js/dashboard-inventory-search.js" asp-append-version="true"></script> }`.
  4. Create `Web/wwwroot/js/dashboard-inventory-search.js`:
     - Debounce input (`220ms`) and react immediately on type/availability dropdown change.
     - Cancel stale in-flight fetches using `AbortController` + monotonic request ID so fast typing never renders out-of-order results.
     - If query is empty and `type === 'all'` and `availability === 'all'`, clear/hide results and `Clear` button without hitting the server; `Clear` resets inputs and hides results.
     - Render result rows and modal details strictly using `document.createElement` + `.textContent` (NEVER `innerHTML`) to prevent XSS from product notes, emails, or names.
     - Intercept form submit when JS is active to run live search immediately (while preserving native GET submit when JS is unavailable).
     - Wire delegated clicks on `[data-quick-details]` to fetch `/?handler=ProductDetails&id=...&type=...`, populate `#dashboardProductDetailsModal` (including `Edit` href `/Products/Edit?id=...&type=...` and `Full page` href `/Products/Details?id=...&type=...`), and show the modal.
- Depends on: Step 3.1
- Edge cases / error handling:
  - Out-of-order network responses discarded via `AbortController` and request counter.
  - Non-2xx or deleted-product `404` on `ProductDetails` displays an inline error message inside `#dashboardProductDetailsModal` instead of throwing an unhandled promise rejection.
  - Zero `innerHTML` usage with dynamic strings (strictly `.textContent` / DOM nodes).
  - Keyboard and screen-reader accessible (`role="search"`, `aria-live="polite"`, native `<button>` and `<a href>`).
- Tests: added in Step 4.2.
- Verify: CI green (`Action: #<run> — Success`) on this step's push (CI is the only gate; no local `dotnet build`/`test` unless the user asks or CI is unavailable).
- Done when: Dashboard quick search bar and on-demand details modal work end-to-end with live search and GET fallback.
- Risk: MEDIUM
- Confidence: HIGH

---

## ~~[x] Step 4.2 — `IndexModelTests`, `DatabaseMigrator` `v0.3.0` upgrade verification, `README.md`, and final validation~~
- Files:
  - inspect: `Tests/Dal/Initialization/DatabaseMigratorTests.cs`, `Tests/GlobalUsings.cs`, `README.md`
  - create: `Tests/Web/Pages/IndexModelTests.cs`
  - modify: `Tests/Dal/Initialization/DatabaseMigratorTests.cs`, `README.md`
  - do not touch: `Models/*`, `Dal/Migrations/*`, `Services/*`, `src/MobileShop.Api/*`, `src/MobileShop.Scripts/*`, `.github/*`
- Symbols: `IndexModelTests`, `DatabaseMigratorTests.V030_database_with_employees_and_inventory_upgrades_cleanly_without_data_loss`
- Current -> Desired:
  - There are currently no `IndexModel` page tests and no `DatabaseMigratorTests` case explicitly asserting zero-data-loss upgrade from `v0.3.0` (`20261130100000_AddCameraLensProtectors`) with populated `Employees`, `People`, `Products`, and `Transactions`.
  - Add `IndexModelTests`, add the `v0.3.0` upgrade-preservation test in `DatabaseMigratorTests`, update `README.md` features list, and run final validation.
- Change:
  1. Create `Tests/Web/Pages/IndexModelTests.cs` (qualifying `MobileShop.Web.Pages.IndexModel`):
     - `OnGetAsync_skips_inventory_search_when_query_and_filters_are_empty`
     - `OnGetAsync_runs_inventory_search_when_query_or_filter_is_present`
     - `OnGetSearchInventoryAsync_returns_formatted_json_items_and_total_count`
     - `OnGetProductDetailsAsync_returns_not_found_when_product_missing`
     - `OnGetProductDetailsAsync_returns_formatted_specs_jalali_dates_and_toman_prices`
  2. In `Tests/Dal/Initialization/DatabaseMigratorTests.cs`, add `V030_database_with_employees_and_inventory_upgrades_cleanly_without_data_loss()`:
     - Create a temp SQLite DB migrated to `"20261130100000_AddCameraLensProtectors"`.
     - Insert representative `People`, active + inactive `Employees`, `Manufacturers`, `Categories`, `Models`, `Products`, `Phones`, `Customers`, `Sellers`, and `Transactions`.
     - Run `DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance)` and `DatabaseMigrator.EnsureCurrent(context, publishedLayout: true)`.
     - Assert `GetPendingMigrations()` is empty, `EnsureCurrent` succeeds without throwing, and every seeded `Person`, `Employee` (active + inactive), `Product`, `Phone`, and `Transaction` row survived unchanged.
     - Purpose: a data-survival regression guard for `mobileshop update`. No migration is added and `20261130100000_AddCameraLensProtectors` is already the latest, so `Migrate` is a no-op here; do not describe this test as proof of a schema upgrade.
  3. Update `README.md` Features section to mention employee management in Reports > Distribution and quick inventory search on the Dashboard.
- Depends on: Step 4.1
- Edge cases / error handling:
  - Exercises the `Migrate` + `EnsureCurrent` path that `mobileshop update` (`--migrate-database`) runs, against a `v0.3.0` database with existing employees and inventory.
- Tests: 5 new tests in `IndexModelTests.cs` + 1 upgrade test in `DatabaseMigratorTests.cs`.
- Verify:
  - CI green (`Action: #<run> — Success`) across all workflow jobs.
  - Final graph refresh: run `graphify update .` and commit updated `graphify-out/` files by name in a separate `chore(graph): refresh knowledge graph after Stage 4` commit.
  - Diff check: `git diff --name-only 8e1310a..HEAD -- src/MobileShop.Api src/MobileShop.Scripts .github` is empty.
- Done when: all tests pass in CI, `v0.3.0` data survival through `Migrate` + `EnsureCurrent` is covered by the regression test, `README.md` is updated, and Stage 4 graph commit is pushed.
- Risk: LOW
- Confidence: HIGH

---

## Global Definition of Done
Each stage is signed off against its own group; the Stage 4 group also covers the whole plan.

### Stage 1
- Employee CRUD (`GetEmployeesAsync`, `CreateEmployeeAsync`, `UpdateEmployeeAsync`, `SoftDeleteEmployeeAsync`) is implemented in the owning layers with the active-share `<= 100%`, `Zone Mobile` and soft-delete (`Person` preserved) invariants, and `ApiReportsDataService` carries the stubs.
- The 10 new `ReportsDataServiceTests` and all existing tests are green in CI (`Action: #<run> — Success`); the Stage 1 graph commit is pushed.

### Stage 2
- `Reports -> Distribution` lists all employees (active and inactive) and supports Adding, Editing (Change) and Removing (soft-delete) them while preserving `Edit shares`, the date range (`Mode`, `Preset`, `From`, `To`) and the `#distribution` tab state.
- The 8 new `ProfitLossTests` and all existing tests are green in CI (`Action: #<run> — Success`); the Stage 2 graph commit is pushed.

### Stage 3
- `SearchInventoryAsync` covers all 13 product types and fields (IMEI1, IMEI2, Barcode, Email, Part Number, Color, Name, Type, Compatible Models), and `GetDetailsAsync` returns `Price` on all 13 branches; `ApiProductsDataService` carries the stub.
- The new `ProductsDataServiceTests` facts and `ProductsDataServiceSqliteTests` are green in CI (`Action: #<run> — Success`); the Stage 3 graph commit is pushed.

### Stage 4 (and whole plan)
- Dashboard (`/`) provides Quick Inventory Search with live search, GET fallback and an on-demand product details modal; `IndexModelTests` and the V030 data-survival test pass.
- `README.md` mentions employee management and the Dashboard quick inventory search.
- Zero destructive schema changes and no migration added; `mobileshop update` preserves 100% of existing shop data (`DatabaseMigratorTests` + `MigrationChainTests` green).
- All files named in Stages 1–4 are implemented cleanly in their owning layers with zero `GlobalUsings.cs` violations.
- Full CI workflow (`dotnet restore`, `dotnet build`, `dotnet test` + script checks) passes (`Action: #<run> — Success`) with no remaining errors or out-of-scope edits (`src/MobileShop.Api`, `src/MobileShop.Scripts`, `.github/` untouched); the Stage 4 graph commit is pushed.
