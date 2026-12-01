# Plan — Stages 1 to 4 — Camera Lens Protector product type + Products list multi-select bulk delete

## How to read this plan

- All four stages are planned upfront at the user's request (2026-12-01). That is a deliberate exception to "active stage only" in `AGENTS.md`. `.agents/TODO.md` holds the four stage lines; the Reviewer ticks them one at a time after the final step of each stage passes Job B.
- The Actor takes the first unstruck step whose dependencies are done and performs **one step per pass**. The first step of a stage starts only after the Reviewer has ticked the previous stage in `.agents/TODO.md`.
- Path shorthands: `Models/` = `src/MobileShop.Models/`, `Dal/` = `src/MobileShop.Dal/`, `Services/` = `src/MobileShop.Services/`, `Web/` = `src/MobileShop.Web/`, `Tests/` = `src/MobileShop.Tests/`, `docs/` = repository `docs/`. Line numbers come from `main` @ `94225f2` and drift as steps land; locate every edit target by symbol.
- **Migration-ready, zero-data-loss invariant (`mobileshop update`):** Existing production SQLite databases will upgrade from `20261123100000_MoveConnectorsToLookupTable` via `MobileShop.Web --migrate-database` (`DatabaseMigrator.Migrate(...)` creates a verified SQLite backup first, then runs `context.Database.Migrate()`). Schema changes MUST be strictly additive (`CreateTable` / `CreateIndex` / `AddForeignKey` with `ReferentialAction.NoAction`), MUST NOT alter, recreate, or drop existing tables/columns/rows, and MUST NOT require seeded `Categories` rows in migrations (`ProductsDataService.GetOrCreateCategoryAsync("CameraLensProtector")` creates the category on demand). Product deletion MUST remain soft-delete (`IsDeleted = true`) so transactions, invoices, and reports keep full history.
- **Nothing ships between steps.** One release ships only after Stage 4 finishes. Never tag, release, or mutate a live database during implementation; CI (`dotnet restore`, `dotnet build`, `dotnet test` on `src/MobileShop.slnx`) is the gate.
- **Repository rules (`AGENTS.md` / `.agents/project.md`):**
  - Keep project-wide usings in each project's `GlobalUsings.cs`; keep new/modified feature files free of redundant `using` statements (only EF migrations, `*.Designer.cs`, and `_ViewImports.cshtml` keep local usings).
  - Never touch `src/MobileShop.Api` or `.github/` workflows or `src/MobileShop.Scripts/`. Only add the required `NotImplementedException` stubs to `Services/DataServices/Api/ApiProductsDataService.cs` when `IProductsDataService` gains new methods.
  - Mark dead UI registry files (`Web/Pages/Shared/ProductCreateRegistry.cs`, `Web/Pages/Shared/_ProductCreate*Form.cshtml`, `Web/wwwroot/js/product-create-modal.js`) **OUT OF SCOPE** — do not touch them.
  - Commit with Conventional Commits, no `Co-authored-by`, `git add` named files only (never `-A` or `.`). After modifying code, run `graphify update .` and commit `graphify-out/graph.json` by name if it changed.

## Reviewer Briefing

- **Step 1.1 (`HIGH` risk, `HIGH` confidence):** Adds `CameraLensProtector`, `CameraLensProtectorModelFit`, their EF Core configurations (`DeleteBehavior.NoAction` + SQLite filtered unique index `IsDeleted = 0`), `Product`/`Model`/`AppDbContext` wiring, additive migration `20261130100000_AddCameraLensProtectors`, `AppDbContextModelSnapshot`, and `MigrationChainTests`. Both `MigrationChainTests.Migrations_are_discovered_in_order` and `Snapshot_matches_the_current_model` fail CI unless entity, config, snapshot, Designer (via `splice` recipe), migration, and test list update in the same step.
- **Step 1.2 (`MEDIUM` risk, `HIGH` confidence):** Proves upgrade safety for `mobileshop update` by migrating from `20261123100000_MoveConnectorsToLookupTable` with populated legacy rows (active + soft-deleted) through both EF `Migrate()` and `DatabaseMigrator.Migrate(...)` (verified backup + zero data loss + downgrade safety).
- **Step 2.1 (`HIGH` risk, `HIGH` confidence):** Wires `CameraLensProtector` into `IProductsDataService`, `ProductsDataService` (`EditIncludes`, `GetInventoryRowsAsync`, `GetDetailsAsync`, `CreateCameraLensProtectorsAsync`, `UpdateProductAsync`, `SynchronizeCameraLensProtectorModelFits`, `GetProductType`, `CaptureEditableState`), and `ApiProductsDataService`. Sibling `Model` naming must find-or-create a `"CameraLensProtector"` category model (`GlassModelNaming.Build(..., " Camera Lens Protector")`) on edit instead of renaming a shared `Model` row.
- **Step 3.2 (`MEDIUM` risk, `HIGH` confidence):** Updates `Details.cshtml(.cs)` `indexType` switch, `Edit.cshtml(.cs)`, `_ProductEditForm.cshtml`, and docs. Both `Details.cshtml` and `Details.cshtml.cs` MUST explicitly map `"Camera Lens Protector" => "cameralensprotector"` because their default `_ => ...ToLowerInvariant()` branch preserves spaces and would break back/delete redirects.
- **Step 4.1 (`MEDIUM` risk, `HIGH` confidence):** Implements `SoftDeleteProductsAsync(IReadOnlyCollection<int> productIds)` atomically: rejects empty/non-positive inputs and rejects any batch containing a missing or already soft-deleted ID *before* calling `products.DeleteRangeAsync(...)` so partial deletions cannot occur.
- **Step 4.2 (`MEDIUM` risk, `HIGH` confidence):** Adds multi-select checkboxes and bulk delete POST handler to `Products/Index.cshtml(.cs)` without nesting inside the existing `<form method="get">` filter bar, preserving active filter/sort query params across PRG redirect.

## Shared Contracts & Migration Conventions

- **Migration Designer `splice` recipe (use whenever editing `AppDbContextModelSnapshot.cs`):**
  A `.Designer.cs` file's `BuildTargetModel` body must stay byte-identical to `AppDbContextModelSnapshot.cs` (only the `[Migration(...)]` attribute and `partial class` name match the new migration). Generate `20261130100000_AddCameraLensProtectors.Designer.cs` from `20261123100000_MoveConnectorsToLookupTable.Designer.cs` + `AppDbContextModelSnapshot.cs`:
  ```bash
  splice() {
    PREV=$1; NEW=$2
    { awk '{print} /pragma warning disable 612, 618/{exit}' "$PREV.Designer.cs"         | sed -e "/Migration(/s/$PREV/$NEW/" -e "s/partial class ${PREV#*_}/partial class ${NEW#*_}/"
      awk '/pragma warning disable 612, 618/{f=1;next} /pragma warning restore 612, 618/{f=0} f' AppDbContextModelSnapshot.cs
      awk '/pragma warning restore 612, 618/{f=1} f' "$PREV.Designer.cs"
    } > "$NEW.Designer.cs"
  }
  body() { awk '/pragma warning disable 612, 618/{f=1;next} /pragma warning restore 612, 618/{f=0} f' "$1"; }
  (cd src/MobileShop.Dal/Migrations && splice 20261123100000_MoveConnectorsToLookupTable 20261130100000_AddCameraLensProtectors && diff <(body 20261130100000_AddCameraLensProtectors.Designer.cs) <(body AppDbContextModelSnapshot.cs) && echo IDENTICAL)
  ```
- **Canonical naming & keys for Camera Lens Protector:**
  - Category name (`Category.Name`): `"CameraLensProtector"`
  - Display type (`ProductListItemViewModel.Type`, `ProductDetailsViewModel.Type`, `EditProductInputModel.Type`): `"Camera Lens Protector"`
  - Route / query / filter / tab key: `"cameralensprotector"` (matches `Products/Index.cshtml` line 151 `p.Type.ToLowerInvariant().Replace(" ", "")`)
  - Generated `Model.Name` suffix: `" Camera Lens Protector"` (22 chars; fits `GlassModelNaming.MaxNameLength = 100` safely alongside `Model.Name` `[StringLength(100)]`)
  - SQLite tables: `"CameraLensProtectors"` and `"CameraLensProtectorModelFits"`

---

# Stage 1 — Add CameraLensProtector entity, additive migration, and sample-data wiring

## [ ] Step 1.1 — CameraLensProtector entity, join entity, EF config, additive migration, snapshot, and chain test

- Files:
  - inspect: `Models/Entities/Case.cs`, `Models/Entities/CaseModelFit.cs`, `Models/Entities/Configuration/CaseConfiguration.cs`, `Models/Entities/Configuration/CaseModelFitConfiguration.cs`, `Models/Entities/Product.cs`, `Models/Entities/Model.cs`, `Dal/EfStructures/AppDbContext.cs`, `Dal/Migrations/20261121100000_AddHeadphones.cs`, `Dal/Migrations/AppDbContextModelSnapshot.cs`, `Tests/Dal/EfStructures/MigrationChainTests.cs`
  - create: `Models/Entities/CameraLensProtector.cs`, `Models/Entities/CameraLensProtectorModelFit.cs`, `Models/Entities/Configuration/CameraLensProtectorConfiguration.cs`, `Models/Entities/Configuration/CameraLensProtectorModelFitConfiguration.cs`, `Dal/Migrations/20261130100000_AddCameraLensProtectors.cs`, `Dal/Migrations/20261130100000_AddCameraLensProtectors.Designer.cs`
  - modify: `Models/Entities/Product.cs`, `Models/Entities/Model.cs`, `Dal/EfStructures/AppDbContext.cs`, `Dal/Migrations/AppDbContextModelSnapshot.cs`, `Tests/Dal/EfStructures/MigrationChainTests.cs`
  - do not touch: `Models/GlobalUsings.cs`, `Dal/GlobalUsings.cs`, `Services/*`, `Web/*`, `Dal/Initialization/*`, `src/MobileShop.Api/*`
- Symbols: `CameraLensProtector`, `CameraLensProtectorModelFit`, `CameraLensProtectorConfiguration`, `CameraLensProtectorModelFitConfiguration`, `Product.CameraLensProtectorProfile`, `Model.CameraLensProtectorFits`, `AppDbContext.CameraLensProtectors`, `AppDbContext.CameraLensProtectorModelFits`, `AddCameraLensProtectors`, `MigrationChainTests.Migrations_are_discovered_in_order`, `MigrationChainTests.Chain_applies_to_an_empty_database`
- Current -> Desired:
  - Currently `Product` has profiles through `CaseProfile` and `GlassProfile`, `Model` has `CaseFits` and `GlassFits`, and the migration head is `20261123100000_MoveConnectorsToLookupTable`.
  - Add `CameraLensProtector` (`[Table("CameraLensProtectors")]`) and `CameraLensProtectorModelFit` (`[Table("CameraLensProtectorModelFits")]`), wire EF configurations + DbSets + snapshot, and add purely additive migration `20261130100000_AddCameraLensProtectors`.
- Change:
  1. Create `Models/Entities/CameraLensProtector.cs` mirroring `Case.cs`:
     - Inherits `BaseEntity`, `[Table("CameraLensProtectors")]`
     - `public int ProductId { get; set; }`, `public virtual Product ProductNavigation { get; set; } = null!;`
     - `[StringLength(500, ErrorMessage = "{0} cannot exceed {1} characters.")] public string? Notes { get; set; }`
     - `public virtual ICollection<CameraLensProtectorModelFit> ModelFits { get; set; } = [];`
  2. Create `Models/Entities/CameraLensProtectorModelFit.cs` mirroring `CaseModelFit.cs`:
     - Inherits `BaseEntity`, `[Table("CameraLensProtectorModelFits")]`
     - `public int CameraLensProtectorId { get; set; }`, `public virtual CameraLensProtector CameraLensProtectorNavigation { get; set; } = null!;`
     - `public int ModelId { get; set; }`, `public virtual Model ModelNavigation { get; set; } = null!;`
  3. Update `Models/Entities/Product.cs` (add `public virtual CameraLensProtector? CameraLensProtectorProfile { get; set; }`) and `Models/Entities/Model.cs` (add `public virtual ICollection<CameraLensProtectorModelFit> CameraLensProtectorFits { get; set; } = [];`).
  4. Create `Models/Entities/Configuration/CameraLensProtectorConfiguration.cs` (`HasOne(c => c.ProductNavigation).WithOne(p => p.CameraLensProtectorProfile).HasForeignKey<CameraLensProtector>(c => c.ProductId).OnDelete(DeleteBehavior.NoAction)`) and `CameraLensProtectorModelFitConfiguration.cs` (unique filtered index on `{ f.CameraLensProtectorId, f.ModelId }` with `.IsUnique().HasFilter("IsDeleted = 0")`, plus `NoAction` FKs to `CameraLensProtectorNavigation.ModelFits` and `ModelNavigation.CameraLensProtectorFits`).
  5. Update `Dal/EfStructures/AppDbContext.cs` adding `DbSet<CameraLensProtector> CameraLensProtectors` and `DbSet<CameraLensProtectorModelFit> CameraLensProtectorModelFits`.
  6. Update `Dal/Migrations/AppDbContextModelSnapshot.cs` in alphabetical order with `CameraLensProtector` & `CameraLensProtectorModelFit` entity definitions, relationship blocks, and `Model.CameraLensProtectorFits` + `Product.CameraLensProtectorProfile` navigations matching `Case` & `CaseModelFit`.
  7. Create `Dal/Migrations/20261130100000_AddCameraLensProtectors.cs`:
     - `Up`:
       - `CreateTable("CameraLensProtectors", ...)` with `Id` (`INTEGER`, `Sqlite:Autoincrement`), `ProductId` (`INTEGER`), `Notes` (`TEXT`, `maxLength: 500`, `nullable: true`), `TimeStamp` (`BLOB`, `rowVersion: true`, `nullable: true`), `IsDeleted` (`INTEGER`), `PK_CameraLensProtectors`, `FK_CameraLensProtectors_Products_ProductId` (`onDelete: ReferentialAction.NoAction`, matching EF Core default / `AddHeadphones`).
       - `CreateTable("CameraLensProtectorModelFits", ...)` with `Id`, `CameraLensProtectorId`, `ModelId`, `TimeStamp`, `IsDeleted`, `PK_CameraLensProtectorModelFits`, `FK_CameraLensProtectorModelFits_CameraLensProtectors_CameraLensProtectorId` (`ReferentialAction.NoAction`), `FK_CameraLensProtectorModelFits_Models_ModelId` (`ReferentialAction.NoAction`).
       - `CreateIndex("IX_CameraLensProtectors_ProductId", "CameraLensProtectors", "ProductId", unique: true)`.
       - `CreateIndex("IX_CameraLensProtectorModelFits_CameraLensProtectorId_ModelId", "CameraLensProtectorModelFits", new[] { "CameraLensProtectorId", "ModelId" }, unique: true, filter: "IsDeleted = 0")`.
       - `CreateIndex("IX_CameraLensProtectorModelFits_ModelId", "CameraLensProtectorModelFits", "ModelId")`.
     - `Down`: `DropTable("CameraLensProtectorModelFits")` then `DropTable("CameraLensProtectors")`.
  8. Generate `Dal/Migrations/20261130100000_AddCameraLensProtectors.Designer.cs` using the `splice` recipe and verify `IDENTICAL`.
  9. Update `MigrationChainTests.cs`: append `"20261130100000_AddCameraLensProtectors"` to `Migrations_are_discovered_in_order()` and assert `CameraLensProtectors` and `CameraLensProtectorModelFits` foreign keys (`NO ACTION`) and indexes (`IX_CameraLensProtectors_ProductId`, `IX_CameraLensProtectorModelFits_CameraLensProtectorId_ModelId` with `IsUnique == 1`) in `Chain_applies_to_an_empty_database()`.
- Depends on: none
- Edge cases / error handling:
  - Filtered unique index `IsDeleted = 0` allows removing a fit (`IsDeleted = true`) and later re-adding the same `(CameraLensProtectorId, ModelId)` without unique-constraint failure.
  - Both FKs use `ReferentialAction.NoAction` to preserve soft-delete history and prevent cascade deletes.
  - All existing tables (`Products`, `Models`, `Cases`, `Glasses`, `Transactions`, etc.) are untouched in `Up`.
- Tests: `MigrationChainTests.Migrations_are_discovered_in_order`, `MigrationChainTests.Snapshot_matches_the_current_model`, `MigrationChainTests.Chain_applies_to_an_empty_database`
- Verify: `splice` diff outputs `IDENTICAL`; CI `dotnet build` & `dotnet test` green (`Action: #<run> — Success`)
- Done when: CI is green, `Snapshot_matches_the_current_model` passes with zero relational model diffs, and new tables/indexes/FKs are asserted on empty DB migration.
- Risk: HIGH
- Confidence: HIGH

---

## [ ] Step 1.2 — Migration data-preservation and `DatabaseMigrator` upgrade verification (`mobileshop update` path)

- Files:
  - inspect: `Tests/Dal/EfStructures/MigrationChainTests.cs`, `Tests/Dal/Initialization/DatabaseMigratorTests.cs`, `Dal/Initialization/DatabaseMigrator.cs`
  - modify: `Tests/Dal/EfStructures/MigrationChainTests.cs`, `Tests/Dal/Initialization/DatabaseMigratorTests.cs`
  - do not touch: `Dal/Migrations/*`, `Dal/Initialization/DatabaseMigrator.cs`, `src/MobileShop.Scripts/*`
- Symbols: `MigrationChainTests`, `DatabaseMigratorTests`, `DatabaseMigrator.Migrate`
- Current -> Desired:
  - Currently `MigrationChainTests` tests upgrading from earlier connector migrations and `DatabaseMigratorTests` tests upgrading from `20261001161450_AddPartNumber`.
  - Add dedicated SQLite upgrade/downgrade tests starting from `20261123100000_MoveConnectorsToLookupTable` (current release head) so upgrading with `mobileshop update` (`--migrate-database`) is verified to keep 100% of existing data and create a verified backup.
- Change:
  1. In `MigrationChainTests.cs`, add `AddCameraLensProtectors_up_and_down_preserve_existing_data_and_enforce_filtered_unique_index()`:
     - Migrate temp SQLite DB to `"20261123100000_MoveConnectorsToLookupTable"`.
     - Insert representative existing records via raw SQL: active + soft-deleted `Manufacturers`, `Categories`, `Models`, `Products`, `Phones`, `Cases` + `CaseModelFits`, `Glasses` + `GlassModelFits`, `Headphones`, `People`/`Sellers`/`Customers`, and `Transactions`.
     - Migrate forward to `"20261130100000_AddCameraLensProtectors"`.
     - Assert every pre-existing row count and column value is unchanged, both new tables exist and are empty, inserting a `CameraLensProtector` + `CameraLensProtectorModelFit` works, soft-deleting a fit (`IsDeleted = 1`) allows re-inserting `(CameraLensProtectorId, ModelId)` while two live (`IsDeleted = 0`) duplicate fits raise `SqliteException`.
     - Migrate back down to `"20261123100000_MoveConnectorsToLookupTable"`, assert the two new tables are gone, and assert all pre-existing rows remain intact.
  2. In `DatabaseMigratorTests.cs`, add `Pre_camera_lens_protector_database_is_backed_up_and_upgraded_without_data_loss()`:
     - Migrate a temp SQLite DB to `"20261123100000_MoveConnectorsToLookupTable"`, seed existing `Manufacturers`/`Categories`/`Models`/`Products`/`Transactions`, invoke `DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance)`.
     - Assert `DatabaseMigrationStatus.Upgraded`, `BackupPath` exists and is readable with `PRAGMA integrity_check == ok` and pre-upgrade migration count (`Count - 1`), `GetPendingMigrations()` is empty, and all seeded `Products`/`Transactions` survived intact in the upgraded database.
- Depends on: Step 1.1
- Edge cases / error handling:
  - Tests both active (`IsDeleted = 0`) and soft-deleted (`IsDeleted = 1`) rows across `Up` and `Down` transitions.
  - Verifies SQLite backup integrity matching the exact `MobileShop.Web --migrate-database` call executed by `mobileshop update`.
- Tests: Two new SQLite migration/migrator tests in `MigrationChainTests` and `DatabaseMigratorTests`.
- Verify: CI green (`Action: #<run> — Success`).
- Done when: Both upgrade/downgrade data-preservation tests pass in CI.
- Risk: MEDIUM
- Confidence: HIGH

---

## [ ] Step 1.3 — Sample data wiring (non-breaking) and Stage 1 validation

- Files:
  - inspect: `Dal/Initialization/SampleDataLoader.cs`, `Dal/Initialization/SampleDataInitializer.cs`, `Dal/Initialization/sample-data.json`, `Tests/Dal/Initialization/SampleDataSeedTests.cs`
  - modify: `Dal/Initialization/SampleDataLoader.cs`, `Dal/Initialization/SampleDataInitializer.cs`, `Dal/Initialization/sample-data.json`, `Tests/Dal/Initialization/SampleDataSeedTests.cs`
  - do not touch: `Dal/Migrations/*`, `Services/*`, `Web/*`, `src/MobileShop.Api/*`
- Symbols: `SampleDataSet.CameraLensProtectors`, `SampleDataSet.CameraLensProtectorModelFits`, `SampleDataLoader.Load`, `SampleDataInitializer.ClearData`, `SampleDataInitializer.SeedData`, `SampleDataSeedTests`
- Current -> Desired:
  - `SampleDataLoader` and `SampleDataInitializer` wire `Cases`/`CaseModelFits` and `Glasses`/`GlassModelFits`, and `sample-data.json` declares `"headphones": []` without changing seeded `17` products / `26` transactions asserted in `SampleDataSeedTests`.
  - Wire `CameraLensProtectors` and `CameraLensProtectorModelFits` identically so dev reset/clear/seed handles them in FK-safe order without breaking existing seed counts.
- Change:
  1. In `SampleDataLoader.cs`: add `public List<CameraLensProtector> CameraLensProtectors { get; init; } = [];` and `public List<CameraLensProtectorModelFit> CameraLensProtectorModelFits { get; init; } = [];` to `SampleDataSet`; populate both in `Load` via `Deserialize<CameraLensProtector>(root, "cameraLensProtectors")` and `Deserialize<CameraLensProtectorModelFit>(root, "cameraLensProtectorModelFits")`.
  2. In `SampleDataInitializer.cs`:
     - In `ClearData`, call `ClearSet<CameraLensProtectorModelFit>(context);` and `ClearSet<CameraLensProtector>(context);` before `ClearSet<Product>(context)` and `ClearSet<Model>(context)` (matching `CaseModelFit`/`Case`).
     - In `SeedData`, call `ProcessInsert(context, context.CameraLensProtectors, data.CameraLensProtectors);` and `ProcessInsert(context, context.CameraLensProtectorModelFits, data.CameraLensProtectorModelFits);` after `Products` and `Models`.
  3. In `Dal/Initialization/sample-data.json`: add `"cameraLensProtectors": []` and `"cameraLensProtectorModelFits": []` (leave existing seeded `categories`, `products`, and `transactions` untouched).
  4. In `Tests/Dal/Initialization/SampleDataSeedTests.cs`: assert `Assert.Equal(0, context.CameraLensProtectors.Count());` and `Assert.Equal(0, context.CameraLensProtectorModelFits.Count());` alongside `Tablets`/`SmartWatches`/`Laptops`/`PortableStorages`.
- Depends on: Step 1.1
- Edge cases / error handling:
  - `ClearData` deletes `CameraLensProtectorModelFit` before `CameraLensProtector` before `Product`/`Model` so re-seeding never trips SQLite `NoAction` FK constraints even when camera lens protector sample rows are later added.
  - Keeping JSON arrays empty preserves exact counts (`17` products, `26` transactions) asserted across `SampleDataSeedTests`.
- Tests: `SampleDataSeedTests` assertions on empty `CameraLensProtectors` / `CameraLensProtectorModelFits` and existing seed invariants.
- Verify:
  - CI green (`Action: #<run> — Success`).
  - Stage 1 validation: `MigrationChainTests`, `DatabaseMigratorTests`, and `SampleDataSeedTests` all pass; `git diff --name-only 94225f2..HEAD -- src/MobileShop.Api src/MobileShop.Scripts .github` is empty.
- Done when: `SampleDataLoader`/`SampleDataInitializer`/`sample-data.json` compile and pass Stage 1 validation in CI.
- Risk: LOW
- Confidence: HIGH

---

# Stage 2 — Wire CameraLensProtector into services, spec keys, invoices, and API stub

## [ ] Step 2.1 — Input model, service contract, `ProductsDataService` CRUD, `ApiProductsDataService` stub, and tests

- Files:
  - inspect: `Models/ViewModels/Web/BindModels/CreateCaseInputModel.cs`, `Models/ViewModels/Web/BindModels/EditProductInputModel.cs`, `Models/ViewModels/Web/ProductDetailsViewModel.cs`, `Services/DataServices/Interfaces/IProductsDataService.cs`, `Services/DataServices/Api/ApiProductsDataService.cs`, `Services/DataServices/Dal/ProductsDataService.cs`, `Services/DataServices/Shared/GlassModelNaming.cs`, `Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs`, `Tests/Services/DataServices/Dal/ProductsDataServiceEditIncludesTests.cs`
  - create: `Models/ViewModels/Web/BindModels/CreateCameraLensProtectorInputModel.cs`
  - modify: `Services/DataServices/Interfaces/IProductsDataService.cs`, `Services/DataServices/Api/ApiProductsDataService.cs`, `Services/DataServices/Dal/ProductsDataService.cs`, `Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs`, `Tests/Services/DataServices/Dal/ProductsDataServiceEditIncludesTests.cs`
  - do not touch: `Models/ViewModels/Web/ProductDetailsViewModel.cs` (already has `CompatibleModels` & `Notes`), `Models/ViewModels/Web/BindModels/EditProductInputModel.cs` (already has `CompatibleModels` & `Notes`), `src/MobileShop.Api/*`, `Services/DataServices/Dal/ReportsDataService.cs`, `Web/*`
- Symbols: `CreateCameraLensProtectorInputModel`, `IProductsDataService.CreateCameraLensProtectorsAsync`, `ApiProductsDataService.CreateCameraLensProtectorsAsync`, `ProductsDataService.EditIncludes`, `ProductsDataService.GetInventoryRowsAsync`, `ProductsDataService.GetDetailsAsync`, `ProductsDataService.CreateCameraLensProtectorsAsync`, `ProductsDataService.ResolveCompatibleCameraLensProtectorModelsAsync`, `ProductsDataService.UpdateProductAsync`, `ProductsDataService.SynchronizeCameraLensProtectorModelFits`, `ProductsDataService.GetProductType`, `ProductsDataService.CaptureEditableState`, `ProductsDataServiceEditIncludesTests`
- Current -> Desired:
  - Currently `ProductsDataService` supports create/list/details/edit for `Case` and `Glass`.
  - Support full create (`CreateCameraLensProtectorsAsync`), list (`GetInventoryRowsAsync`), details (`GetDetailsAsync`), edit-load (`EditIncludes`), and update (`UpdateProductAsync`) for `CameraLensProtector`.
- Change:
  1. Create `Models/ViewModels/Web/BindModels/CreateCameraLensProtectorInputModel.cs` mirroring `CreateCaseInputModel`:
     - `SellerId` (`[Range(1, int.MaxValue, ErrorMessage = "Select a seller.")]`)
     - `ManufacturerId` (`[Required]`)
     - `CompatibleModelIds` (`List<int> = []`)
     - `Notes` (`[StringLength(500)] string?`)
     - `Price` (`[Range(0, MoneyLimits.MaxRials)] long`)
     - `ProfitPercent` (`[Range(0, double.MaxValue)] decimal?`)
     - `ProfitAmount` (`[Range(0, MoneyLimits.MaxRials)] long?`)
     - `Count` (`[Range(1, int.MaxValue, ErrorMessage = "Count must be at least 1.")] int = 1`)
  2. Add `Task<ServiceResult> CreateCameraLensProtectorsAsync(CreateCameraLensProtectorInputModel input);` to `IProductsDataService` and `=> throw new NotImplementedException();` stub to `ApiProductsDataService`.
  3. Update `ProductsDataService`:
     - `EditIncludes`: append `"CameraLensProtectorProfile"`, `"CameraLensProtectorProfile.ModelFits"`, `"CameraLensProtectorProfile.ModelFits.ModelNavigation"`.
     - `GetInventoryRowsAsync`: add `"cameralensprotector"` to `showAll`'s `is not (...)` check and add `if (showAll || normalizedType == "cameralensprotector")` block projecting `ProductListItemViewModel(product.Id, product.Id, "Camera Lens Protector", product.ModelNavigation.ManufacturerNavigation.Name + " " + product.ModelNavigation.Name, "Barcode: " + product.Barcode, null, product.Transactions.Any(t => t.Direction == TransactionDirection.Sell), product.SecondHandProfile != null)` ordered by `ProductId`.
     - `GetDetailsAsync`: add `"cameralensprotector"` to the `NormalizeDetailsType` allowlist and add `else if (string.Equals(type, "cameralensprotector", StringComparison.OrdinalIgnoreCase))` calling `products.SelectAsync(product => product.Id == id && product.CameraLensProtectorProfile != null, ...)` returning `ProductDetailsViewModel("Camera Lens Protector", ..., CompatibleModels = product.CameraLensProtectorProfile!.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelNavigation.Name).ToList(), Notes = product.CameraLensProtectorProfile.Notes)`.
     - Add `CreateCameraLensProtectorsAsync(CreateCameraLensProtectorInputModel input)` and `ResolveCompatibleCameraLensProtectorModelsAsync(IReadOnlyCollection<int> requestedIds)` mirroring `CreateCasesAsync` + `CreateGlassesAsync`:
       - Validate `Count >= 1`, `Price <= MoneyLimits.MaxRials`, `ProfitAmount <= MoneyLimits.MaxRials`, `TryComputeFinishedPrice`, `manufacturers.FindAsync(input.ManufacturerId)`, `ResolveCompatibleCameraLensProtectorModelsAsync` (distinct IDs, at least 1, every model exists and has `CategoryNavigation.Name == PhoneCategoryName`), `ResolvePurchasePartiesAsync(input.SellerId)`, `GetOrCreateCategoryAsync("CameraLensProtector")`.
       - Compute model name via `GlassModelNaming.Build(compatibleModels.Select(m => m.Name).ToList(), " Camera Lens Protector")` and find or create `Model` under `(input.ManufacturerId, category.Id, modelName)`.
       - Build `input.Count` `Product` + `CameraLensProtector` (with `Notes = NormalizeNote(input.Notes)`) + `CameraLensProtectorModelFit` + `TransactionDirection.Buy` rows and commit together in one `AddRangeAsync` save.
     - Update `UpdateProductAsync`:
       - Include `"Camera Lens Protector"` in `if (actualType is "Case" or "Glass" or "Camera Lens Protector")` and require `CompatibleModels.Count > 0` for `actualType is "Glass" or "Camera Lens Protector"`.
       - Add `case "Camera Lens Protector":` updating `product.CameraLensProtectorProfile!.Notes = NormalizeNote(input.Notes);`, calling `SynchronizeCameraLensProtectorModelFits(product.CameraLensProtectorProfile, selectedCompatibleModels)` when `selectedCompatibleModels is not null`, checking non-empty fits, and rebuilding/reassigning the product's `Model` via `GlassModelNaming.Build(..., " Camera Lens Protector")` + `GetOrCreateCategoryAsync("CameraLensProtector")` without mutating any existing shared `Model`.
     - Add `SynchronizeCameraLensProtectorModelFits(CameraLensProtector profile, IReadOnlyCollection<Model> selectedModels)`.
     - Update `GetProductType(Product)` (`if (product.CameraLensProtectorProfile is not null) return "Camera Lens Protector";`) and `CaptureEditableState(Product, string)` (`"Camera Lens Protector" => new { product.CameraLensProtectorProfile!.Notes, ModelIds = product.CameraLensProtectorProfile.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelId).OrderBy(id => id).ToArray() }`).
- Depends on: Stage 1 complete
- Edge cases / error handling:
  - Reject non-phone compatible model IDs (e.g., Cable/Glass/Case models), missing manufacturer/seller, duplicate compatible model IDs on edit (`CompatibleModels`), empty compatible model list, or zero/negative count with field-level `ServiceResult`.
  - Editing compatible phones on one unit of a multi-unit batch moves only that `Product` to the new matching `Model` (find-or-create), leaving sibling products unchanged.
- Tests:
  - `ProductsDataServiceTests.cs`: batch create (including `Buy` transactions + category auto-creation when missing), failure paths (count, price overflow, invalid/non-phone compatible model, missing manufacturer/seller), `GetInventoryRowsAsync("cameralensprotector")` & `"all"`, `GetDetailsAsync(..., "cameralensprotector")` & `"Camera Lens Protector"` (excludes soft-deleted fits), `UpdateProductAsync` (fit add/remove/re-add, notes, model rename isolation, and unchanged returns `Changed == false`).
  - `ProductsDataServiceEditIncludesTests.cs`: add `GetProductForEditAsync_loads_camera_lens_protector_compatible_model_navigation()`.
- Verify: CI green (`Action: #<run> — Success`).
- Done when: All `ProductsDataService` create/read/edit paths and tests pass in CI.
- Risk: HIGH
- Confidence: HIGH

---

## [ ] Step 2.2 — Spec keys, invoice extras, `TransactionsDataService` integration, and Stage 2 validation

- Files:
  - inspect: `Models/Extensions/ProductSpecExtensions.cs`, `Models/Extensions/InvoiceProfileExtensions.cs`, `Services/DataServices/Dal/TransactionsDataService.cs`, `Tests/Models/Extensions/ProductSpecExtensionsTests.cs`, `Tests/Services/DataServices/Dal/TransactionsDataServiceTests.cs`
  - modify: `Models/Extensions/ProductSpecExtensions.cs`, `Models/Extensions/InvoiceProfileExtensions.cs`, `Services/DataServices/Dal/TransactionsDataService.cs`, `Tests/Models/Extensions/ProductSpecExtensionsTests.cs`, `Tests/Services/DataServices/Dal/TransactionsDataServiceTests.cs`
  - do not touch: `Web/*`, `src/MobileShop.Api/*`, `Services/DataServices/Dal/ReportsDataService.cs`
- Symbols: `ProductSpecExtensions.ToSpecKey`, `InvoiceProfileExtensions.GetInvoiceExtras`, `TransactionsDataService.GetSelectableProductsAsync`, `TransactionsDataService.IncludeProductGraph`, `TransactionsDataService.GetProductExtras`
- Current -> Desired:
  - Currently `ToSpecKey` includes `GlassProfile` and `CaseProfile` fit segments, and `TransactionsDataService` lists, loads, and prints invoices for `Glass` and `Case`.
  - Include `CameraLensProtectorProfile` everywhere `Glass`/`Case` are handled for grouping/selling/invoicing.
- Change:
  1. In `Models/Extensions/ProductSpecExtensions.cs` (`ToSpecKey`): add `segments.Add(FitSegment(product.CameraLensProtectorProfile?.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelId)));` before `SecondHandProfile` segment.
  2. In `Models/Extensions/InvoiceProfileExtensions.cs`: add `public static IEnumerable<(string Label, string Value)> GetInvoiceExtras(this CameraLensProtector protector)` yielding `("Notes", protector.Notes)` when `!string.IsNullOrWhiteSpace(protector.Notes)`.
  3. In `Services/DataServices/Dal/TransactionsDataService.cs`:
     - In `GetSelectableProductsAsync(TransactionDirection direction)`: query `cameraLensProtectorRows` where `product.CameraLensProtectorProfile != null && product.Transactions.All(transaction => transaction.Direction != direction)`, projecting `"Camera Lens Protector"`, `SuggestedPrice`, `ManufacturerId/Name`, `ModelId/Name`, and `.Concat(cameraLensProtectorRows)` into the returned list.
     - In `IncludeProductGraph`: add `.Include(t => t.ProductNavigation).ThenInclude(p => p.CameraLensProtectorProfile).ThenInclude(p => p!.ModelFits)`.
     - In `GetProductExtras`: add `if (product.CameraLensProtectorProfile is not null) return product.CameraLensProtectorProfile.GetInvoiceExtras();`.
- Depends on: Step 2.1
- Edge cases / error handling:
  - `ToSpecKey` excludes soft-deleted `ModelFits` (`!fit.IsDeleted`) and `Notes` so units with the same live compatible phones group onto one invoice line regardless of notes or edit history.
  - `TransactionsDataService.RecordSellAsync` / factor generation handles `"Camera Lens Protector"` automatically once selectable rows + `IncludeProductGraph` + `GetProductExtras` are wired; `ReportsDataService` works automatically because `CreateCameraLensProtectorsAsync` creates `Buy` transactions.
- Tests:
  - `ProductSpecExtensionsTests.cs`: verify distinct compatible model IDs give different keys, reversed fit order gives equal keys, soft-deleted fits and notes are ignored.
  - `TransactionsDataServiceTests.cs`: verify `GetSelectableProductsAsync(TransactionDirection.Sell)` lists created Camera Lens Protectors, selling one creates a sell transaction + factor with `ProductType == "Camera Lens Protector"`, and non-empty notes appear in invoice extras.
- Verify:
  - CI green (`Action: #<run> — Success`).
  - Stage 2 validation: All Models, Dal, and Services tests pass; `ApiProductsDataService` has only the single stub addition.
- Done when: Spec grouping, sell selection, invoice factor generation, and Stage 2 tests pass in CI.
- Risk: LOW
- Confidence: HIGH

---

# Stage 3 — Add CameraLensProtector web pages, navigation, edit/details UI, and docs

## [ ] Step 3.1 — `CreateCameraLensProtector` page, JS wiring, Navigation menu, `Products/Index` tab, and tests

- Files:
  - inspect: `Web/Pages/Products/CreateCase.cshtml`, `Web/Pages/Products/CreateCase.cshtml.cs`, `Web/Pages/Products/CreateGlass.cshtml`, `Web/Pages/Products/CreateGlass.cshtml.cs`, `Web/wwwroot/js/create-glass-fits.js`, `Web/Pages/Products/Index.cshtml`, `Web/Pages/Products/Index.cshtml.cs`, `Web/ViewComponents/NavigationMenuViewComponent.cs`, `Tests/Web/Pages/Products/CreateAccessoryModelTests.cs`
  - create: `Web/Pages/Products/CreateCameraLensProtector.cshtml`, `Web/Pages/Products/CreateCameraLensProtector.cshtml.cs`
  - modify: `Web/wwwroot/js/create-glass-fits.js`, `Web/Pages/Products/Index.cshtml`, `Web/Pages/Products/Index.cshtml.cs`, `Web/ViewComponents/NavigationMenuViewComponent.cs`, `Tests/Web/Pages/Products/CreateAccessoryModelTests.cs`
  - do not touch: `Web/Pages/Shared/ProductCreateRegistry.cs`, `Web/Pages/Shared/_ProductCreate*Form.cshtml`, `Web/wwwroot/js/product-create-modal.js`, `src/MobileShop.Api/*`
- Symbols: `CreateCameraLensProtectorModel`, `CreateCameraLensProtector.cshtml`, `create-glass-fits.js`, `Index.cshtml` `tabs`, `IndexModel.GetCategoryName`, `NavigationMenuViewComponent.Invoke`
- Current -> Desired:
  - Currently users can create Cases and Glasses via dedicated Razor Pages with the compatible-phones modal + chip list, and filter Products by type tabs.
  - Provide the same polished create workflow, navigation link, and Products list tab/filter support for Camera Lens Protectors.
- Change:
  1. Create `Web/Pages/Products/CreateCameraLensProtector.cshtml.cs` (`CreateCameraLensProtectorModel(IProductsDataService dataService)`):
     - `[BindProperty] public CreateCameraLensProtectorInputModel Input { get; set; } = new();`
     - `Message`, `[TempData] SuccessMessage`, `Manufacturers`, `SelectedFits`, `FitTemplate`
     - `OnGetAsync`, `OnGetModelsAsync(int manufacturerId)` (filters `"Phone"`), `OnPostCreateManufacturerAsync`, `OnPostCreateModelAsync`
     - `OnPostAsync`: validates `ModelState`, calls `dataService.CreateCameraLensProtectorsAsync(Input)`, surfaces field/general errors while repopulating `Manufacturers` and `SelectedFits`, sets `SuccessMessage = Input.Count == 1 ? "Camera lens protector created successfully." : $"Created {Input.Count} camera lens protector(s) successfully."`, redirects to self.
  2. Create `Web/Pages/Products/CreateCameraLensProtector.cshtml`:
     - Reuses `#productCreateForm`, `_ProductSellerPicker`, compatible-phones modal chip list (`#glassFitList`, `_GlassFitListItem`, `#glassFitTemplate`, `#glassFitEmpty`, `#glassFitValidation`, `#glassFitLive`, `#addCompatiblePhoneModal`), manufacturer selector `#cameraLensProtectorManufacturerSelect` + modal `#addCameraLensProtectorManufacturerModal` + `#saveCameraLensProtectorManufacturerBtn`, pricing section (`create-product-pricing.js`), `Notes` textarea, `Count` input, action bar (`Save camera lens protector`), `_ProductCreateSuccess`, `Model.Message` alert, and `@section Scripts` loading `_ValidationScriptsPartial`, `create-product-pricing.js`, and `create-glass-fits.js` (with `asp-append-version="true"`).
  3. In `Web/wwwroot/js/create-glass-fits.js` (lines 20-21): extend `productManufacturer` and `saveProductManufacturerButton` fallbacks to also match `cameraLensProtectorManufacturerSelect` and `saveCameraLensProtectorManufacturerBtn`.
  4. In `Web/Pages/Products/Index.cshtml`: add `("cameralensprotector", "Camera Lens Protectors", "/Products/CreateCameraLensProtector", "Create camera lens protector")` to `tabs`.
  5. In `Web/Pages/Products/Index.cshtml.cs`: add `"cameralensprotector" => "CameraLensProtector",` to `GetCategoryName()`.
  6. In `Web/ViewComponents/NavigationMenuViewComponent.cs`: add `Link("Add camera lens protector", "Register a new camera lens protector.", "/Products/CreateCameraLensProtector", "nav-subicon-plus")` to the `"products"` sub-items.
- Depends on: Step 2.1
- Edge cases / error handling:
  - Invalid `ModelState` or service validation failure repopulates `SelectedFits` in added order so users do not lose picked compatible phones on postback.
  - Inline manufacturer creation from `#addCameraLensProtectorManufacturerModal` appends to both `#cameraLensProtectorManufacturerSelect` and `#compatiblePhoneManufacturer` without reloading the page.
  - Selecting a manufacturer on the `Camera Lens Protectors` tab in `Products/Index` queries `GetModelsAsync(id, "CameraLensProtector")` so the `ModelId` filter shows Camera Lens Protector models.
- Tests:
  - `CreateAccessoryModelTests.cs`: add `CameraLensProtector_Create_Works()`, `CameraLensProtector_InvalidModelState_RepopulatesDropdownsAndFits()`, and `CameraLensProtector_GetModels_ReturnsPhoneModelsOnly()`.
- Verify: CI green (`Action: #<run> — Success`).
- Done when: Create page, JS wiring, nav item, Index tab/filter, and PageModel tests pass in CI.
- Risk: LOW
- Confidence: HIGH

---

## [ ] Step 3.2 — Details, Edit UI, documentation (`docs/erd.mermaid`, `README.md`), and Stage 3 validation

- Files:
  - inspect: `Web/Pages/Products/Details.cshtml`, `Web/Pages/Products/Details.cshtml.cs`, `Web/Pages/Products/Edit.cshtml`, `Web/Pages/Products/Edit.cshtml.cs`, `Web/Pages/Shared/_ProductEditForm.cshtml`, `docs/erd.mermaid`, `README.md`, `Tests/Web/Pages/Products/EditModelTests.cs`, `Tests/Web/Pages/Products/IndexModelTests.cs`
  - modify: `Web/Pages/Products/Details.cshtml`, `Web/Pages/Products/Details.cshtml.cs`, `Web/Pages/Products/Edit.cshtml`, `Web/Pages/Products/Edit.cshtml.cs`, `Web/Pages/Shared/_ProductEditForm.cshtml`, `docs/erd.mermaid`, `README.md`, `Tests/Web/Pages/Products/EditModelTests.cs`, `Tests/Web/Pages/Products/IndexModelTests.cs`
  - do not touch: `src/MobileShop.Api/*`, `Dal/Migrations/*`
- Symbols: `Details.cshtml` `indexType`, `DetailsModel.OnPostDeleteAsync`, `EditModel.PopulateDropdownsAsync`, `EditModel.MapToEditModel`, `EditModel.GetProductType`, `EditModel.GetProfileNotes`, `_ProductEditForm.cshtml`, `Edit.cshtml` `@section Scripts`, `docs/erd.mermaid`, `README.md`
- Current -> Desired:
  - Currently `Details` and `Edit` render compatible models and notes for `Glass`/`Case`, and `Details.cshtml(.cs)` map multi-word product types to their lowercase tab keys.
  - Render full Details + Edit (using the `Glass` modal chip-list UI + notes) for `"Camera Lens Protector"`, fix multi-word `indexType` redirects, and update `docs/erd.mermaid` and `README.md`.
- Change:
  1. In `Web/Pages/Products/Details.cshtml`:
     - Add `"Camera Lens Protector" => "cameralensprotector",` to `indexType`.
     - Expand compatible-models block `@if (Model.Product.Type is "Case" or "Glass" or "Camera Lens Protector")` and notes block `@if (Model.Product.Type is "Glass" or "Camera Lens Protector")`.
  2. In `Web/Pages/Products/Details.cshtml.cs`:
     - Add `"Camera Lens Protector" => "cameralensprotector",` to `indexType` inside `OnPostDeleteAsync`.
  3. In `Web/Pages/Products/Edit.cshtml.cs`:
     - `PopulateDropdownsAsync`: extend `if (type is "Case" or "Glass")` to `if (type is "Case" or "Glass" or "Camera Lens Protector")`, and extend `if (type == "Glass")` to `if (type is "Glass" or "Camera Lens Protector")` so `SelectedGlassFits` renders.
     - `MapToEditModel`: extend `CompatibleModels` assignment with `?? product.CameraLensProtectorProfile?.ModelFits?.Where(f => !f.IsDeleted).Select(f => f.ModelId).ToList()`.
     - `GetProductType`: add `if (product.CameraLensProtectorProfile != null) return "Camera Lens Protector";`.
     - `GetProfileNotes`: add `"Camera Lens Protector" => product.CameraLensProtectorProfile?.Notes,`.
  4. In `Web/Pages/Shared/_ProductEditForm.cshtml`: extend `@if (Model.Product.Type == "Glass")` to `@if (Model.Product.Type is "Glass" or "Camera Lens Protector")` with dynamic heading `@(Model.Product.Type == "Glass" ? "Glass details" : "Camera Lens Protector details")`.
  5. In `Web/Pages/Products/Edit.cshtml`: extend `@if (Model.Product?.Type == "Glass")` to `@if (Model.Product?.Type is "Glass" or "Camera Lens Protector")` so `create-glass-fits.js` loads for Camera Lens Protector edits.
  6. In `docs/erd.mermaid`: add `CAMERA_LENS_PROTECTOR` and `CAMERA_LENS_PROTECTOR_MODEL_FIT` entities and relationships (`PRODUCT ||--o| CAMERA_LENS_PROTECTOR`, `CAMERA_LENS_PROTECTOR ||--o{ CAMERA_LENS_PROTECTOR_MODEL_FIT`, `MODEL ||--o{ CAMERA_LENS_PROTECTOR_MODEL_FIT`).
  7. In `README.md`: update the Inventory feature bullet to include `camera lens protectors`.
- Depends on: Step 3.1
- Edge cases / error handling:
  - Both `Details.cshtml` ("Back to products") and `Details.cshtml.cs` (`OnPostDeleteAsync` redirect) map `"Camera Lens Protector"` -> `"cameralensprotector"` so links/redirects never land on an invalid `"camera lens protector"` tab query value.
  - Validation failure on `Edit` repopulates `SelectedGlassFits` so previously picked compatible phones remain visible.
- Tests:
  - `EditModelTests.cs`: add Camera Lens Protector edit-get (`SelectedGlassFits`, `Notes`, `CompatibleModels`), edit-post success (updates fits, notes, model name), and invalid edit-post (empty `CompatibleModels` repopulates `SelectedGlassFits`).
  - `IndexModelTests.cs` (or a new `DetailsModelTests` block alongside existing tests): assert `DetailsModel.OnPostDeleteAsync(..., "Camera Lens Protector")` redirects to `/Products/Index` with `type = "cameralensprotector"`.
- Verify:
  - CI green (`Action: #<run> — Success`).
  - Stage 3 validation: Create, Index tab, Details, Edit, Sell/Factor, and docs all match cleanly.
- Done when: Details, Edit, docs, and Stage 3 tests pass in CI.
- Risk: MEDIUM
- Confidence: HIGH

---

# Stage 4 — Add multiple select and bulk soft-delete to the Products list page

## [ ] Step 4.1 — Batch soft-delete service contract, implementation, API stub, and unit tests

- Files:
  - inspect: `Services/DataServices/Interfaces/IProductsDataService.cs`, `Services/DataServices/Dal/ProductsDataService.cs`, `Services/DataServices/Api/ApiProductsDataService.cs`, `Dal/Repo/IBaseRepo.cs`, `Dal/Repo/BaseRepo.cs`, `Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs`
  - modify: `Services/DataServices/Interfaces/IProductsDataService.cs`, `Services/DataServices/Dal/ProductsDataService.cs`, `Services/DataServices/Api/ApiProductsDataService.cs`, `Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs`
  - do not touch: `Dal/Migrations/*`, `Web/*`, `src/MobileShop.Api/*`
- Symbols: `IProductsDataService.SoftDeleteProductsAsync`, `ProductsDataService.SoftDeleteProductsAsync`, `ApiProductsDataService.SoftDeleteProductsAsync`, `IBaseRepo<Product>.CountAsync`, `IBaseRepo<Product>.DeleteRangeAsync`
- Current -> Desired:
  - Currently `IProductsDataService` only exposes `SoftDeleteProductAsync(int productId)` for single-item deletion from `Details`.
  - Add atomic batch soft-delete `SoftDeleteProductsAsync(IReadOnlyCollection<int> productIds)` that preserves all historical transactions/reports and guarantees zero partial deletions on bad input.
- Change:
  1. In `IProductsDataService.cs`: add `Task<ServiceResult> SoftDeleteProductsAsync(IReadOnlyCollection<int> productIds);`.
  2. In `ApiProductsDataService.cs`: add `public Task<ServiceResult> SoftDeleteProductsAsync(IReadOnlyCollection<int> productIds) => throw new NotImplementedException();`.
  3. In `ProductsDataService.cs`: implement `SoftDeleteProductsAsync(IReadOnlyCollection<int> productIds)`:
     - If `productIds is null || productIds.Count == 0`, return `new ServiceResult(false, "Select at least one product to remove.")`.
     - If `productIds.Any(id => id <= 0)`, return `new ServiceResult(false, "Select valid products to remove.")`.
     - `var distinctIds = productIds.Distinct().ToList();`
     - Verify every ID is live: `var liveCount = await products.CountAsync(product => distinctIds.Contains(product.Id));`
       If `liveCount != distinctIds.Count`, return `new ServiceResult(false, "One or more selected products could not be found.")`.
     - Soft-delete in one batch: `var deleted = await products.DeleteRangeAsync(product => distinctIds.Contains(product.Id));`
       If `deleted <= 0`, log warning and return `new ServiceResult(false, "The selected products could not be removed.")`.
     - Log info and return `new ServiceResult(true, null)`.
- Depends on: Stage 3 complete
- Edge cases / error handling:
  - Duplicate IDs in `productIds` deduplicate cleanly and succeed as long as all distinct IDs are valid and live.
  - If any ID in the batch is missing or already soft-deleted (`IsDeleted = true`), `liveCount != distinctIds.Count` aborts before `DeleteRangeAsync` runs — zero partial deletes.
  - Soft-delete sets `Product.IsDeleted = true` only, leaving `Transactions` intact for historical reports and freeing filtered unique `Barcode` values (`IsDeleted = 0`).
- Tests:
  - `ProductsDataServiceTests.cs`:
    - `SoftDeleteProductsAsync_soft_deletes_multiple_products_and_preserves_transactions()` (tests mixed product types including Camera Lens Protector, verifies hidden from `GetInventoryRowsAsync` & `GetDetailsAsync`, `IgnoreQueryFilters()` `IsDeleted == true`, and `Transactions` still present).
    - `SoftDeleteProductsAsync_deduplicates_duplicate_ids()`.
    - `SoftDeleteProductsAsync_rejects_empty_and_non_positive_ids()`.
    - `SoftDeleteProductsAsync_is_atomic_when_any_id_is_missing_or_already_deleted()` (verifies valid sibling in the same request stays `IsDeleted == false`).
- Verify: CI green (`Action: #<run> — Success`).
- Done when: `SoftDeleteProductsAsync` contract, DAL implementation, API stub, and service unit tests pass in CI.
- Risk: MEDIUM
- Confidence: HIGH

---

## [ ] Step 4.2 — `Products/Index` multi-select UI, bulk delete handler, JS/CSS, PageModel tests, and final validation

- Files:
  - inspect: `Web/Pages/Products/Index.cshtml`, `Web/Pages/Products/Index.cshtml.cs`, `Web/Pages/Transactions/Index.cshtml`, `Web/Pages/Shared/_ProductCreateSuccess.cshtml`, `Web/wwwroot/css/surfaces.css`, `Tests/Web/Pages/Products/IndexModelTests.cs`
  - create: `Web/wwwroot/js/products-bulk-select.js`
  - modify: `Web/Pages/Products/Index.cshtml`, `Web/Pages/Products/Index.cshtml.cs`, `Web/wwwroot/css/surfaces.css`, `Tests/Web/Pages/Products/IndexModelTests.cs`
  - do not touch: `Web/Pages/Transactions/*`, `src/MobileShop.Api/*`, `Dal/Migrations/*`
- Symbols: `IndexModel.SelectedProductIds`, `IndexModel.SuccessMessage`, `IndexModel.ErrorMessage`, `IndexModel.OnPostDeleteSelectedAsync`, `Index.cshtml` `#bulkDeleteProductsForm`, `#selectAllProducts`, `#selectedProductsCount`, `#bulkDeleteProductsBtn`, `products-bulk-select.js`, `.bulk-actions-bar`, `.table-select-col`, `IndexModelTests`
- Current -> Desired:
  - Currently `Products/Index` renders a filter `<form method="get">` and a read-only table where deletion requires opening each product's `Details` page one by one.
  - Add accessible row selection + select-all header checkbox, live selected count, enabled-when-selected `"Remove selected"` button with confirmation, and POST handler that soft-deletes all selected products while preserving active filters and sort order.
- Change:
  1. Update `Web/Pages/Products/Index.cshtml.cs`:
     - Add `[TempData] public string? SuccessMessage { get; set; }`, `[TempData] public string? ErrorMessage { get; set; }`, and `[BindProperty] public List<int> SelectedProductIds { get; set; } = [];`.
     - Add `OnPostDeleteSelectedAsync(string? type = null, int? partNumberId = null, string? availability = null, int? manufacturerId = null, int? modelId = null, string? sortBy = null, string? sortDirection = null)`:
       - Build normalized `routeValues` preserving `type` (lowercase or `"all"`), `partNumberId` (when `> 0`), `availability` (`"available"` / `"sold"` / `null`), `manufacturerId` (when `> 0`), `modelId` (when `> 0`), `sortBy` (`NormalizeSortBy(sortBy)`), `sortDirection` (`"desc"` or `"asc"`).
       - Call `var distinctIds = SelectedProductIds.Where(id => id > 0).Distinct().ToList();` and `var result = await dataService.SoftDeleteProductsAsync(SelectedProductIds);`.
       - On failure: set `ErrorMessage = result.Message ?? "The selected products could not be removed.";` and `return RedirectToPage(routeValues);`.
       - On success: set `SuccessMessage = distinctIds.Count == 1 ? "1 product removed." : $"{distinctIds.Count} products removed.";` and `return RedirectToPage(routeValues);`.
  2. Update `Web/Pages/Products/Index.cshtml`:
     - Below `.page-head`, render `<partial name="_ProductCreateSuccess" model="Model.SuccessMessage" />` and `@if (!string.IsNullOrWhiteSpace(Model.ErrorMessage)) { <div class="alert alert-danger" role="alert">@Model.ErrorMessage</div> }`.
     - Keep `<div class="filter-bar"><form method="get">...</form></div>` untouched (no nested forms!).
     - When `Model.Products.Count > 0`, wrap the bulk action bar and `.table-responsive` table inside `<form method="post" asp-page-handler="DeleteSelected" id="bulkDeleteProductsForm">` with `@Html.AntiForgeryToken()` and hidden inputs for active filter/sort values (`type`, `partNumberId`, `availability` using `Model.AvailabilityRoute`, `manufacturerId`, `modelId`, `sortBy`, `sortDirection`).
     - Render `.bulk-actions-bar` above `.table-responsive` with `<span id="selectedProductsCount" class="text-muted">0 selected</span>` and `<button type="submit" id="bulkDeleteProductsBtn" class="btn btn-outline-danger btn-sm" disabled>Remove selected</button>`.
     - Prepend `<th scope="col" class="table-select-col"><input type="checkbox" id="selectAllProducts" class="form-check-input" aria-label="Select all visible products" /></th>` to `<thead><tr>` and `<td class="table-select-col"><input type="checkbox" class="form-check-input js-product-select" name="SelectedProductIds" value="@p.ProductId" aria-label="Select @p.Name (@p.Identifier)" /></td>` to each `<tbody><tr>`.
     - Add `@section Scripts { <script src="~/js/products-bulk-select.js" asp-append-version="true"></script> }`.
  3. Create `Web/wwwroot/js/products-bulk-select.js`:
     - Syncs `#selectAllProducts` (`checked` and `indeterminate` states) with all `.js-product-select` checkboxes, updates `#selectedProductsCount` (`"{n} selected"`), toggles `#bulkDeleteProductsBtn.disabled`, and on `#bulkDeleteProductsForm` `submit` prevents submission when count is 0 or prompts `confirm("Remove " + count + (count === 1 ? " selected product?" : " selected products?"))` (matching `Details.cshtml` line 26 delete confirmation).
  4. Update `Web/wwwroot/css/surfaces.css`: add compact `.bulk-actions-bar` (flex layout, gap, margin-bottom) and `.table-select-col` (fixed narrow column width, centered alignment).
- Depends on: Step 4.1
- Edge cases / error handling:
  - Keeping `#bulkDeleteProductsForm` as a sibling *after* `<div class="filter-bar"><form method="get">...</form></div>` guarantees valid HTML and ensures filter dropdown auto-submits (`onchange="this.form.submit()"`) never trigger POST deletion.
  - With JS disabled, individual row checkboxes still post `SelectedProductIds` cleanly, and server-side validation handles zero selections with an error banner.
  - All existing `IndexModelTests` `OnGetAsync` tests keep passing without breaking constructor signature (`IndexModel(IProductsDataService dataService)` unchanged).
- Tests:
  - `IndexModelTests.cs`:
    - `OnPostDeleteSelectedAsync_CallsServiceSetsSuccessMessageAndPreservesFilters()`
    - `OnPostDeleteSelectedAsync_SingleProductUsesSingularMessage()`
    - `OnPostDeleteSelectedAsync_FailureSetsErrorMessageAndPreservesFilters()`
    - `OnPostDeleteSelectedAsync_EmptySelectionReturnsFailureWithoutSuccessMessage()`
- Verify:
  - CI green (`Action: #<run> — Success`).
  - Stage 4 + Full Final Validation:
    - `git diff --name-only --diff-filter=A 94225f2..HEAD -- src/MobileShop.Dal/Migrations` contains only `20261130100000_AddCameraLensProtectors.cs` and `20261130100000_AddCameraLensProtectors.Designer.cs`.
    - `git diff --name-only 94225f2..HEAD -- src/MobileShop.Api src/MobileShop.Scripts .github` is empty.
    - `MigrationChainTests`, `DatabaseMigratorTests`, `SampleDataSeedTests`, `ProductsDataServiceTests`, `ProductsDataServiceEditIncludesTests`, `ProductSpecExtensionsTests`, `TransactionsDataServiceTests`, `CreateAccessoryModelTests`, `EditModelTests`, and `IndexModelTests` all pass in CI.
    - `graphify update .` executed after code changes; updated `graphify-out/graph.json` committed by name if changed.
- Done when: All 4 stages are implemented, all checks in Global Definition of Done pass in CI, and no unresolved defects remain.
- Risk: MEDIUM
- Confidence: HIGH

---

## Global Definition of Done

- `CameraLensProtector` & `CameraLensProtectorModelFit` entities, EF configurations, `AppDbContext`, snapshot, Designer (`IDENTICAL` to snapshot), additive migration `20261130100000_AddCameraLensProtectors`, and sample-data wiring exist and preserve all pre-existing data across `mobileshop update` (`DatabaseMigrator.Migrate(...)` + `MigrationChainTests`).
- `ProductsDataService`, `TransactionsDataService`, `ProductSpecExtensions`, `InvoiceProfileExtensions`, and `ApiProductsDataService` (stub only) support `CameraLensProtector` end-to-end and batch `SoftDeleteProductsAsync` atomically.
- Web UI supports creating, listing, filtering, inspecting (`Details`), editing (`Edit`), selling, invoicing, and bulk soft-deleting (`Products/Index`) products, with `docs/erd.mermaid` and `README.md` updated.
- No unrelated refactors (`ProductCreateRegistry`, `_ProductCreate*Form`, `product-create-modal.js`, `src/MobileShop.Api`, `GlobalUsings.cs` violations); CI green (`Action: #<run_number> — Success`); `graphify update .` refreshed.
