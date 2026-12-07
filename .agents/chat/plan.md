# Plan — Stages 1 to 4 — Camera Lens Protector product type + Products list multi-select bulk delete

## How to read this plan

- All four stages are planned upfront at the user's request (2026-12-01). That is a deliberate exception to "active stage only" in `AGENTS.md`. `.agents/TODO.md` holds the four stage lines; the Reviewer ticks them one at a time after the final step of each stage passes Job B.
- The Actor takes the first unstruck step whose dependencies are done and performs **one step per pass**. The first step of a stage starts only after the Reviewer has ticked the previous stage in `.agents/TODO.md`.
- Path shorthands: `Models/` = `src/MobileShop.Models/`, `Dal/` = `src/MobileShop.Dal/`, `Services/` = `src/MobileShop.Services/`, `Web/` = `src/MobileShop.Web/`, `Tests/` = `src/MobileShop.Tests/`, `docs/` = repository `docs/`. Line numbers come from `main` @ `94225f2` and drift as steps land; locate every edit target by symbol.
- **Migration-ready, zero-data-loss invariant (`mobileshop update`):** The last release, `v0.2.2`, contains migrations only up to `20261121100000_AddHeadphones`. `20261122100000_CreateConnectorsTable` and `20261123100000_MoveConnectorsToLookupTable` are on `main` but unreleased; they ship together with `20261130100000_AddCameraLensProtectors` in the single release after Stage 4. A production SQLite database therefore upgrades from `20261121100000_AddHeadphones` through all three migrations in one `context.Database.Migrate()` call, run by `MobileShop.Web --migrate-database` (`DatabaseMigrator.Migrate(...)` creates a verified SQLite backup first). The new migration MUST be strictly additive (`CreateTable` / `CreateIndex` only; foreign keys keep the default `NoAction`), MUST NOT alter, recreate, or drop existing tables/columns/rows, and MUST NOT seed `Categories` rows (`ProductsDataService.GetOrCreateCategoryAsync("CameraLensProtector")` creates the category on demand). Product deletion MUST remain soft-delete (`IsDeleted = true`); no `Transactions` row is ever deleted (Assumption A2 states what removing a sold product does to the transaction views and reports, and how the user is warned).
- **Nothing ships between steps.** One release ships only after Stage 4 finishes. Never tag, release, or mutate a live database during implementation; CI (`dotnet restore`, `dotnet build`, `dotnet test` on `src/MobileShop.slnx`) is the gate.
- **Repository rules (`AGENTS.md` / `.agents/project.md`):**
  - Keep project-wide usings in each project's `GlobalUsings.cs`; keep new/modified feature files free of redundant `using` statements (only EF migrations, `*.Designer.cs`, and `_ViewImports.cshtml` keep local usings).
  - Never touch `src/MobileShop.Api` or `.github/` workflows or `src/MobileShop.Scripts/`. Only add the required `NotImplementedException` stubs to `Services/DataServices/Api/ApiProductsDataService.cs` when `IProductsDataService` gains new methods.
  - Mark dead UI registry files (`Web/Pages/Shared/ProductCreateRegistry.cs`, `Web/Pages/Shared/_ProductCreate*Form.cshtml`, `Web/wwwroot/js/product-create-modal.js`) **OUT OF SCOPE** — do not touch them.
  - Commit with Conventional Commits, no `Co-authored-by`, `git add` named files only (never `-A` or `.`).
  - Graph refresh (Assumption A4): a tool-using Actor runs `graphify update .` once, at the end of the **last step of each stage** (Steps 1.3, 2.2, 3.2, 4.2), and commits the changed `graphify-out/` files by name in a separate `chore(graph): refresh knowledge graph after Stage N` commit, as `94225f2` did. `graphify-out/` is never listed under a step's `Files`. A chatbot Actor skips it (`.agents/chatbot.md`: `check.sh` refreshes and auto-commits the graph).
- **Revision 1 (after Job A `APPROVED WITH CORRECTIONS`):** the two HIGH findings are folded in (Step 1.1 now also updates `Update_from_the_last_release_keeps_every_connector`; the production baseline is `v0.2.2` / `20261121100000_AddHeadphones`, so Step 1.2 is rewritten), together with the cheap MEDIUM/LOW notes. Open decisions and assumptions are listed in *Assumptions & Open Decisions*.
- **Revision 2 (user decision, 2026-12-04):** open decision A2 is resolved: removing a sold product is **warned about, not blocked**. Step 4.1 stays guard-free and pins, with four small tests, the consequences the warning states; Step 4.2 shows one shared warning text (an inline hint plus a stronger confirmation) in the bulk list and on the existing single Remove of a sold product.

## Reviewer Briefing

- **Step 1.1 (`HIGH` risk, `HIGH` confidence):** Adds `CameraLensProtector`, `CameraLensProtectorModelFit`, their EF Core configurations (`DeleteBehavior.NoAction` + SQLite filtered unique index `IsDeleted = 0`), `Product`/`Model`/`AppDbContext` wiring, additive migration `20261130100000_AddCameraLensProtectors`, `AppDbContextModelSnapshot`, and `MigrationChainTests`. Three existing tests go red unless the same step updates what they check: the expected list in `Migrations_are_discovered_in_order`, the snapshot for `Snapshot_matches_the_current_model`, and `Update_from_the_last_release_keeps_every_connector` itself (its `excluded` table set and its `applied[^n]` asserts assume `MoveConnectorsToLookupTable` is the last migration); `Chain_applies_to_an_empty_database` gains assertions for the new tables. The Designer comes from the `splice` recipe.
- **Step 1.2 (`LOW` risk, `HIGH` confidence):** One test in `MigrationChainTests` for the filtered unique index (live duplicate rejected, soft-deleted duplicate allowed) and for `Down` (both tables dropped, other rows intact). The upgrade proof for `mobileshop update` is Step 1.1's extended `Update_from_the_last_release_keeps_every_connector` (v0.2.2 head `20261121100000_AddHeadphones` through the three unreleased migrations) plus the existing `DatabaseMigratorTests.Legacy_migration_database_is_backed_up_before_upgrade`; no `DatabaseMigratorTests` change.
- **Step 2.1 (`HIGH` risk, `HIGH` confidence):** Wires `CameraLensProtector` into `IProductsDataService`, `ProductsDataService` (`EditIncludes`, `GetInventoryRowsAsync`, `GetDetailsAsync`, `CreateCameraLensProtectorsAsync`, `UpdateProductAsync`, `SynchronizeCameraLensProtectorModelFits`, `GetProductType`, `CaptureEditableState`), and `ApiProductsDataService`. Compatible phones are resolved with the existing `ResolveCompatibleCaseModelsAsync` (no third copy). On edit, the product moves to a find-or-created `"CameraLensProtector"` category model (`GlassModelNaming.Build(..., " Camera Lens Protector")`) instead of renaming a shared `Model` row. All `case` arms of the `UpdateProductAsync` switch share one scope, so the copied Glass locals must be renamed.
- **Step 3.2 (`MEDIUM` risk, `HIGH` confidence):** Updates `Details.cshtml(.cs)` `indexType` switch, `Edit.cshtml(.cs)`, `_ProductEditForm.cshtml`, docs, and adds `Tests/Web/Pages/Products/DetailsModelTests.cs` (no `DetailsModel` test exists today). Both `Details.cshtml` and `Details.cshtml.cs` MUST explicitly map `"Camera Lens Protector" => "cameralensprotector"` because their default `_ => ...ToLowerInvariant()` branch keeps the spaces and would break the back link and the delete redirect.
- **Step 4.1 (`MEDIUM` risk, `HIGH` confidence):** Implements `SoftDeleteProductsAsync(IReadOnlyCollection<int> productIds)` atomically: rejects empty/non-positive input and any batch containing a missing or already soft-deleted ID *before* calling `products.DeleteRangeAsync(...)`, so partial deletions cannot occur. It keeps parity with the single delete (`SoftDeleteProductAsync`): no guard for sold products (user decision A2: warn, don't block). It also adds four small consequence tests (`TransactionsDataServiceTests`, `ReportsDataServiceTests`, `HomeDataServiceTests`, `PeopleDataServiceTests`) that pin what a soft-deleted product does to the transaction views and reports, so the warning text of Step 4.2 is proven in CI and not only by code reading.
- **Step 4.2 (`MEDIUM` risk, `HIGH` confidence):** Adds multi-select checkboxes and a bulk delete POST handler to `Products/Index.cshtml(.cs)`. The new `<form method="post">` is a sibling after `<div class="toolbar">` (never nested in the GET filter form) and carries the active filter/sort values as hidden inputs, so the PRG redirect preserves them. It also implements the user's sold-product warning (A2): one shared text, `ProductRemovalMessages.SoldWarning`, appears as an inline hint as soon as the selection contains a sold row (`data-sold` on the row checkbox) and is repeated in a stronger confirmation; the same text guards the existing single Remove on `Products/Details.cshtml` for a sold product. Nothing is blocked.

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
- **Sold-product removal warning (single source of truth, Step 4.2):** one `public const string SoldWarning` in the new static class `MobileShop.Web.Pages.Products.ProductRemovalMessages` (`Web/Pages/Products/ProductRemovalMessages.cs`), used by `Index.cshtml` and `Details.cshtml`; no page and no script hard-codes the text. Exact text (one line):
  > Removing a sold product also hides its transactions: they disappear from the Transactions list (so its factor can no longer be opened), from the home page's recent transactions and from the Profit/Loss report, which changes the totals and the profit shares, and the product vanishes from its customer's and seller's product lists. Nothing is erased from the database, but the app has no way to bring the product back. Make sure before you continue.
  - Each claim is proven by a Step 4.1 consequence test or by code reading (Assumption A2 lists the facts). If a consequence test fails, do not weaken it: stop and report, so the text is corrected instead.
  - The wording around the text is composed where it is shown, because the numbers differ. Bulk list: inline hint headline `"1 selected product is already sold."` / `"{soldCount} selected products are already sold."` followed by `SoldWarning`; confirmation = (`"The selected product is already sold."` or `"{soldCount} of the {count} selected products are already sold."`) + blank line + `SoldWarning` + blank line + `"Remove anyway?"`. Details: the same shape with `"This product is already sold."` as the first line. Unsold removals keep the plain confirmations (`"Remove this product?"`, `"Remove {count} selected product(s)?"`).

## Assumptions & Open Decisions

Labeled so the Actor does not mistake them for settled requirements. None of them blocks Step 1.1.

- **A1 — Shape of the new product type (kept from the original plan):** `CameraLensProtector` follows the `Glass`/`Case` profile pattern: a one-to-one profile with `Notes` (max 500) and a phone-compatibility list (`CameraLensProtectorModelFits`), at least one compatible phone on create and edit, a generated `Model` name per compatible-phone set, and `Count` units per create (each with a `Buy` transaction). No further attributes are added.
- **A2 — Removing a sold product (RESOLVED by the user on 2026-12-04: warn, do not block):** `SoftDeleteProductsAsync` keeps parity with the existing single delete (`SoftDeleteProductAsync(int)` has no guard): it soft-deletes any live product, sold or not. Step 4.2 tells the user what that means before they confirm (text in *Shared Contracts*). What it means comes from code reading plus the EF Core rule for a required navigation under a query filter (the navigation is inner-joined to the filtered table, so rows whose related entity is filtered out disappear; see [Global Query Filters](https://learn.microsoft.com/en-us/ef/core/querying/filters)). Nothing was executed (the planning sandbox has no .NET SDK), which is why Step 4.1 pins the facts with tests.
  - Facts:
    - `Product.IsDeleted = true` is the only change; no `Transactions` row is deleted. Production code never calls `IgnoreQueryFilters` (only `SampleDataInitializer` does) and has no restore path.
    - `Transaction.ProductNavigation` is required and `Product` carries the soft-delete query filter, so every query that goes through it stops seeing the product's transactions (`Buy` and `Sell`): `TransactionsDataService.GetListAsync`, `GetDetailsAsync` and the factor PDFs (the transaction detail and factor pages answer `NotFound`), `HomeDataService.GetRecentTransactionsAsync`, and `ReportsDataService.GetProfitLossRowsAsync`, `GetProfitLossTrendAsync` and `GetProfitLossTotalAsync` (the total and the employee profit shares on `Reports/ProfitLoss` change).
    - The customer and seller detail pages build their product lists from the filtered `Products` table, so the product leaves them.
  - Known inconsistency, left as is and left out of the warning: the people lists count transactions directly (`Transactions.Count(... && !t.IsDeleted)`), so a customer's or seller's count still includes the hidden sale, and `GetEarliestTransactionDateAsync` still sees its date.
  - Unsold products: one that was bought into stock loses its `Buy` transaction from the same views. The user asked for the hint on sold products only, so unsold removals keep the plain confirmation; a follow-up if the user wants the hint for every removal.
  - Reading of the request (labeled assumption): "delete sold product" covers both removal paths, so the same warning guards the bulk list and the existing single Remove on `Products/Details`. If only the bulk list is wanted, drop Step 4.2 change 6.
  - The warning is advisory and client-side (hint + `confirm`); a hand-made POST still deletes, as with today's single delete.
- **A3 — Products list model filter:** `IndexModel.GetCategoryName()` maps `"cameralensprotector"` to `"CameraLensProtector"` (Case-style): the Model dropdown lists the generated camera-lens-protector models of the selected manufacturer, and the existing name-based row filter (`Name.StartsWith(manufacturer)` plus `Name.Contains(model)`) matches them.
- **A4 — Graph refresh cadence:** `AGENTS.md` says to run `graphify update .` after code changes; the repo history refreshes the graph once per stage in a `chore(graph)` commit (`94225f2`). The plan follows that history (see *How to read this plan*). If the user wants a refresh after every step, only the cadence changes.

---

# Stage 1 — Add CameraLensProtector entity, additive migration, and sample-data wiring

## ~~[x] Step 1.1 — CameraLensProtector entity, join entity, EF config, additive migration, snapshot, and chain test~~

- Files:
  - inspect: `Models/Entities/Case.cs`, `Models/Entities/CaseModelFit.cs`, `Models/Entities/Configuration/CaseConfiguration.cs`, `Models/Entities/Configuration/CaseModelFitConfiguration.cs`, `Models/Entities/Product.cs`, `Models/Entities/Model.cs`, `Dal/EfStructures/AppDbContext.cs`, `Dal/Migrations/20260920163656_NormalizeCatalog.cs` (the `Cases` / `CaseModelFits` tables to copy), `Dal/Migrations/20261121100000_AddHeadphones.cs` (file header), `Dal/Migrations/AppDbContextModelSnapshot.cs`, `Tests/Dal/EfStructures/MigrationChainTests.cs`
  - create: `Models/Entities/CameraLensProtector.cs`, `Models/Entities/CameraLensProtectorModelFit.cs`, `Models/Entities/Configuration/CameraLensProtectorConfiguration.cs`, `Models/Entities/Configuration/CameraLensProtectorModelFitConfiguration.cs`, `Dal/Migrations/20261130100000_AddCameraLensProtectors.cs`, `Dal/Migrations/20261130100000_AddCameraLensProtectors.Designer.cs`
  - modify: `Models/Entities/Product.cs`, `Models/Entities/Model.cs`, `Dal/EfStructures/AppDbContext.cs`, `Dal/Migrations/AppDbContextModelSnapshot.cs`, `Tests/Dal/EfStructures/MigrationChainTests.cs`
  - do not touch: `Models/GlobalUsings.cs`, `Dal/GlobalUsings.cs`, `Services/*`, `Web/*`, `Dal/Initialization/*`, `src/MobileShop.Api/*`
- Symbols: `CameraLensProtector`, `CameraLensProtectorModelFit`, `CameraLensProtectorConfiguration`, `CameraLensProtectorModelFitConfiguration`, `Product.CameraLensProtectorProfile`, `Model.CameraLensProtectorFits`, `AppDbContext.CameraLensProtectors`, `AppDbContext.CameraLensProtectorModelFits`, `AddCameraLensProtectors`, `MigrationChainTests.Migrations_are_discovered_in_order`, `MigrationChainTests.Chain_applies_to_an_empty_database`, `MigrationChainTests.Update_from_the_last_release_keeps_every_connector`
- Current -> Desired:
  - Currently `Product` has profiles through `CaseProfile` and `GlassProfile`, `Model` has `CaseFits` and `GlassFits`, and the newest migration on `main` is `20261123100000_MoveConnectorsToLookupTable` (unreleased; the last release, `v0.2.2`, ends at `20261121100000_AddHeadphones`).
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
  6. Update `Dal/Migrations/AppDbContextModelSnapshot.cs` by copying the existing `Case` / `CaseModelFit` blocks and renaming. EF sorts entity types and navigations alphabetically (`Cable` < `CameraLensProtector` < `Case`), so every new block goes immediately before the matching `Case` block:
     - Property blocks (the `Case` block ends with `b.ToTable("Cases")`; the `CaseModelFit` block has `b.HasIndex("CaseId", "ModelId").IsUnique().HasFilter("IsDeleted = 0")` and `b.ToTable("CaseModelFits")`): add `CameraLensProtector` (properties `Id`, `IsDeleted`, `Notes` (`HasMaxLength(500)`), `ProductId`, `TimeStamp`; unique `HasIndex("ProductId")`; `ToTable("CameraLensProtectors")`) and `CameraLensProtectorModelFit` (`Id`, `CameraLensProtectorId`, `IsDeleted`, `ModelId`, `TimeStamp`; `HasIndex("ModelId")`; unique filtered `HasIndex("CameraLensProtectorId", "ModelId")`; `ToTable("CameraLensProtectorModelFits")`).
     - Relationship blocks (the `Case` block uses `.WithOne("CaseProfile")`; the `CaseModelFit` block uses `"CaseNavigation"` / `.WithMany("ModelFits")` and `"ModelNavigation"` / `.WithMany("CaseFits")`): add the same two blocks with `.WithOne("CameraLensProtectorProfile")`, `"CameraLensProtectorNavigation"` / `.WithMany("ModelFits")`, and `.WithMany("CameraLensProtectorFits")`, all `.OnDelete(DeleteBehavior.NoAction)`.
     - Navigation blocks: add `modelBuilder.Entity("MobileShop.Models.Entities.CameraLensProtector", b => { b.Navigation("ModelFits"); });` before the `Case` navigation block; add `b.Navigation("CameraLensProtectorFits");` as the first entry of the `Model` navigation block (before `CaseFits`); add `b.Navigation("CameraLensProtectorProfile");` to the `Product` navigation block between `CableProfile` and `CaseProfile`.
  7. Create `Dal/Migrations/20261130100000_AddCameraLensProtectors.cs` (file header as in `20261121100000_AddHeadphones.cs`: `using Microsoft.EntityFrameworkCore.Migrations;`, `#nullable disable`, the `MobileShop.Dal.Migrations` namespace block, `/// <inheritdoc />`) by copying the `Cases` and `CaseModelFits` `CreateTable`, `CreateIndex`, and `DropTable` calls from `20260920163656_NormalizeCatalog.cs` and renaming. Like `NormalizeCatalog` and `AddHeadphones`, leave `onDelete` out: the default is `ReferentialAction.NoAction`.
     - `Up`:
       - `CreateTable("CameraLensProtectors", ...)` with `Id` (`INTEGER`, `Sqlite:Autoincrement`), `ProductId` (`INTEGER`), `Notes` (`TEXT`, `maxLength: 500`, `nullable: true`), `TimeStamp` (`BLOB`, `rowVersion: true`, `nullable: true`), `IsDeleted` (`INTEGER`), `PK_CameraLensProtectors`, and `FK_CameraLensProtectors_Products_ProductId` (to `Products.Id`).
       - `CreateTable("CameraLensProtectorModelFits", ...)` with `Id`, `CameraLensProtectorId`, `ModelId`, `TimeStamp`, `IsDeleted`, `PK_CameraLensProtectorModelFits`, `FK_CameraLensProtectorModelFits_CameraLensProtectors_CameraLensProtectorId` (to `CameraLensProtectors.Id`), and `FK_CameraLensProtectorModelFits_Models_ModelId` (to `Models.Id`).
       - `CreateIndex("IX_CameraLensProtectors_ProductId", "CameraLensProtectors", "ProductId", unique: true)`.
       - `CreateIndex("IX_CameraLensProtectorModelFits_CameraLensProtectorId_ModelId", "CameraLensProtectorModelFits", new[] { "CameraLensProtectorId", "ModelId" }, unique: true, filter: "IsDeleted = 0")`.
       - `CreateIndex("IX_CameraLensProtectorModelFits_ModelId", "CameraLensProtectorModelFits", "ModelId")`.
     - `Down`: `DropTable("CameraLensProtectorModelFits")` then `DropTable("CameraLensProtectors")`.
  8. Generate `Dal/Migrations/20261130100000_AddCameraLensProtectors.Designer.cs` using the `splice` recipe and verify `IDENTICAL`.
  9. Update the existing `MigrationChainTests.cs` tests that list or inspect the chain:
     - `Migrations_are_discovered_in_order()`: append `"20261130100000_AddCameraLensProtectors"` to the expected list.
     - `Chain_applies_to_an_empty_database()`: assert the new tables' foreign keys (`NO ACTION`) and indexes, mirroring its existing `Headphones` block (`pragma_foreign_key_list` into `ForeignKeyRow`, `pragma_index_list` into `IndexRow`): `CameraLensProtectors` references `Products(Id)` and has `IX_CameraLensProtectors_ProductId` with `IsUnique == 1`; `CameraLensProtectorModelFits` references `CameraLensProtectors(Id)` and `Models(Id)` and has `IX_CameraLensProtectorModelFits_ModelId` and `IX_CameraLensProtectorModelFits_CameraLensProtectorId_ModelId` with `IsUnique == 1`.
  10. Update `MigrationChainTests.Update_from_the_last_release_keeps_every_connector` (it migrates `20261121100000_AddHeadphones` to the head; with a third migration after `AddHeadphones` it fails as written):
     - Add `"CameraLensProtectors"` and `"CameraLensProtectorModelFits"` to its `excluded` set. Without this, `Assert.Equal(beforeTables.Keys..., afterTables.Keys...)` fails: `CaptureAllTables` lists every non-`sqlite_` table, and the two new tables exist only after `Migrate()`.
     - After `_context.Database.Migrate()` assert that both new tables exist and are empty: `Assert.Equal("0", ExecuteScalarString("SELECT COUNT(*) FROM CameraLensProtectors;"))`, and the same for `CameraLensProtectorModelFits`.
     - Replace the applied-migration asserts with `Assert.True(applied.Count >= 3)`, `applied[^3] == "20261122100000_CreateConnectorsTable"`, `applied[^2] == "20261123100000_MoveConnectorsToLookupTable"`, `applied[^1] == "20261130100000_AddCameraLensProtectors"`.
     - Leave every other `Database.Migrate()` test as is: the guard-failure tests throw inside `MoveConnectorsToLookupTable` before the new migration runs, and the `*_down_*` tests migrate to `CreateConnectorsTable` / `MoveConnectorsToLookupTable` explicitly.
- Depends on: none
- Edge cases / error handling:
  - Filtered unique index `IsDeleted = 0` allows removing a fit (`IsDeleted = true`) and later re-adding the same `(CameraLensProtectorId, ModelId)` without unique-constraint failure.
  - All three foreign keys keep the default `ReferentialAction.NoAction` to preserve soft-delete history and prevent cascade deletes.
  - All existing tables (`Products`, `Models`, `Cases`, `Glasses`, `Transactions`, etc.) are untouched in `Up`.
  - `Update_from_the_last_release_keeps_every_connector` is the data-preservation proof for the production path (v0.2.2 head `20261121100000_AddHeadphones` through all three unreleased migrations in one `Migrate()`): with the two new tables excluded, every other table must be identical before and after.
- Tests: `MigrationChainTests.Migrations_are_discovered_in_order`, `MigrationChainTests.Snapshot_matches_the_current_model`, `MigrationChainTests.Chain_applies_to_an_empty_database`, `MigrationChainTests.Update_from_the_last_release_keeps_every_connector`
- Verify: `splice` diff outputs `IDENTICAL`; CI `dotnet build` & `dotnet test` green (`Action: #<run> — Success`)
- Done when: CI is green, `Snapshot_matches_the_current_model` passes with zero relational model diffs, the new tables/indexes/FKs are asserted on an empty-database migration, and `Update_from_the_last_release_keeps_every_connector` passes with the new migration as the head.
- Risk: HIGH
- Confidence: HIGH

---

## ~~[x] Step 1.2 — Filtered unique index and `Down` test for the new tables~~

- Files:
  - inspect: `Tests/Dal/EfStructures/MigrationChainTests.cs` (helpers `ExecuteScalarString` and `HasForeignKeyViolations`; the raw-SQL inserts in `Update_from_the_last_release_keeps_every_connector`)
  - modify: `Tests/Dal/EfStructures/MigrationChainTests.cs`
  - do not touch: `Dal/Migrations/*`, `Dal/Initialization/*`, `Tests/Dal/Initialization/DatabaseMigratorTests.cs`, `src/MobileShop.Scripts/*`
- Symbols: `MigrationChainTests.AddCameraLensProtectors_enforces_the_filtered_unique_index_and_down_drops_both_tables`
- Current -> Desired:
  - Currently nothing exercises the filtered unique index or the `Down` of `20261130100000_AddCameraLensProtectors`; Step 1.1 only asserts that the tables, foreign keys, and indexes exist.
  - The upgrade proof for `mobileshop update` already exists after Step 1.1: `Update_from_the_last_release_keeps_every_connector` (v0.2.2 head `20261121100000_AddHeadphones` through the three unreleased migrations, every other table unchanged, `PRAGMA integrity_check` and foreign keys clean) and `DatabaseMigratorTests.Legacy_migration_database_is_backed_up_before_upgrade` (verified backup before `Migrate()`, independent of which migration is newest). Do not add a second, narrower copy of either.
- Change:
  1. In `MigrationChainTests.cs` add `[Fact] AddCameraLensProtectors_enforces_the_filtered_unique_index_and_down_drops_both_tables()`:
     - `_context.GetService<IMigrator>().Migrate("20261130100000_AddCameraLensProtectors")`.
     - Insert with `_context.Database.ExecuteSqlRaw`, using the minimal columns the existing tests use: one `Manufacturers`, `Categories`, `Models`, and `Products` row; one `CameraLensProtectors (Id, ProductId, Notes, IsDeleted)` row; one live `CameraLensProtectorModelFits (Id, CameraLensProtectorId, ModelId, IsDeleted)` row.
     - A second live fit row for the same `(CameraLensProtectorId, ModelId)` throws (`Assert.ThrowsAny<Exception>`, as the other tests in this file do).
     - Set the first fit row to `IsDeleted = 1`; inserting the same `(CameraLensProtectorId, ModelId)` live row now succeeds.
     - `_context.GetService<IMigrator>().Migrate("20261123100000_MoveConnectorsToLookupTable")`; assert that both new tables are absent from `sqlite_master`, that the `Products` and `Models` rows are still there, that `ExecuteScalarString("PRAGMA integrity_check;")` is `"ok"`, and that `HasForeignKeyViolations()` is `false`.
- Depends on: Step 1.1
- Edge cases / error handling:
  - A soft-deleted fit row (`IsDeleted = 1`) must not block re-adding the same pair; that is the reason for the `IsDeleted = 0` filter.
  - `Down` drops `CameraLensProtectorModelFits` before `CameraLensProtectors`; the `Products`, `Models`, and `Manufacturers` rows survive.
- Tests: the one new test above.
- Verify: CI green (`Action: #<run> — Success`).
- Done when: the new test passes in CI.
- Risk: LOW
- Confidence: HIGH

---

## ~~[x] Step 1.3 — Sample data wiring (non-breaking) and Stage 1 validation~~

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
  - Stage 1 graph refresh per *How to read this plan* (separate `chore(graph)` commit; skipped by chatbot Actors).
- Done when: `SampleDataLoader`/`SampleDataInitializer`/`sample-data.json` compile and pass Stage 1 validation in CI.
- Risk: LOW
- Confidence: HIGH

---

# Stage 2 — Wire CameraLensProtector into services, spec keys, invoices, and API stub

## ~~[x] Step 2.1 — Input model, service contract, `ProductsDataService` CRUD, `ApiProductsDataService` stub, and tests~~

- Files:
  - inspect: `Models/ViewModels/Web/BindModels/CreateCaseInputModel.cs`, `Models/ViewModels/Web/BindModels/EditProductInputModel.cs`, `Models/ViewModels/Web/ProductDetailsViewModel.cs`, `Services/DataServices/Interfaces/IProductsDataService.cs`, `Services/DataServices/Api/ApiProductsDataService.cs`, `Services/DataServices/Dal/ProductsDataService.cs`, `Services/DataServices/Shared/GlassModelNaming.cs`, `Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs`, `Tests/Services/DataServices/Dal/ProductsDataServiceEditIncludesTests.cs`
  - create: `Models/ViewModels/Web/BindModels/CreateCameraLensProtectorInputModel.cs`
  - modify: `Services/DataServices/Interfaces/IProductsDataService.cs`, `Services/DataServices/Api/ApiProductsDataService.cs`, `Services/DataServices/Dal/ProductsDataService.cs`, `Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs`, `Tests/Services/DataServices/Dal/ProductsDataServiceEditIncludesTests.cs`
  - do not touch: `Models/ViewModels/Web/ProductDetailsViewModel.cs` (already has `CompatibleModels` & `Notes`), `Models/ViewModels/Web/BindModels/EditProductInputModel.cs` (already has `CompatibleModels` & `Notes`), `src/MobileShop.Api/*`, `Services/DataServices/Dal/ReportsDataService.cs`, `Web/*`
- Symbols: `CreateCameraLensProtectorInputModel`, `IProductsDataService.CreateCameraLensProtectorsAsync`, `ApiProductsDataService.CreateCameraLensProtectorsAsync`, `ProductsDataService.EditIncludes`, `ProductsDataService.GetInventoryRowsAsync`, `ProductsDataService.GetDetailsAsync`, `ProductsDataService.CreateCameraLensProtectorsAsync`, `ProductsDataService.UpdateProductAsync`, `ProductsDataService.SynchronizeCameraLensProtectorModelFits`, `ProductsDataService.GetProductType`, `ProductsDataService.CaptureEditableState`, `ProductsDataServiceEditIncludesTests`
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
     - `GetDetailsAsync`: add `"cameralensprotector"` to the `if (type is not ("phone" or ... or "case")) return null;` check that follows `type = NormalizeDetailsType(type);` (`NormalizeDetailsType` only strips whitespace and `-` and lowercases, so `"Camera Lens Protector"` already becomes `"cameralensprotector"`; leave it alone). Then add `else if (string.Equals(type, "cameralensprotector", StringComparison.OrdinalIgnoreCase))` after the `case` branch, calling `products.SelectAsync(product => product.Id == id && product.CameraLensProtectorProfile != null, ...)` and returning `ProductDetailsViewModel("Camera Lens Protector", ..., CompatibleModels = product.CameraLensProtectorProfile!.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelNavigation.Name).ToList(), Notes = product.CameraLensProtectorProfile.Notes)`; mirror the `case` branch for every other constructor argument.
     - Add `CreateCameraLensProtectorsAsync(CreateCameraLensProtectorInputModel input)` as a copy of `CreateCasesAsync` with `Case` replaced by `CameraLensProtector` (`new CameraLensProtector { ProductNavigation = product, Notes = NormalizeNote(input.Notes) }`, `new CameraLensProtectorModelFit { CameraLensProtectorNavigation = profile, ModelId = ..., ModelNavigation = ... }`, `product.CameraLensProtectorProfile = profile`):
       - Keep the same validation order and messages: `Count >= 1`, `Price` and `ProfitAmount <= MoneyLimits.MaxRials`, `TryComputeFinishedPrice`, `manufacturers.FindAsync(input.ManufacturerId)`, compatible phones, `ResolvePurchasePartiesAsync(input.SellerId)`, then `GetOrCreateCategoryAsync("CameraLensProtector")` (failure message `"The 'CameraLensProtector' category could not be saved."`).
       - Resolve the compatible phones with the existing `ResolveCompatibleCaseModelsAsync(input.CompatibleModelIds)` as is: its phone-only rule (`CategoryNavigation.Name == "Phone"`), distinct-ID handling, at-least-one rule, messages, and `CompatibleModelIds` field key are exactly what this input model needs. Do not add a third copy and do not rename it (a rename is an unrelated refactor).
       - Compute the model name with `GlassModelNaming.Build(compatibleModels.Select(model => model.Name).ToList(), " Camera Lens Protector")` and find or create the `Model` under `(input.ManufacturerId, category.Id, modelName)`.
       - Build `input.Count` `Product` + profile + fits + `TransactionDirection.Buy` transactions and save them together in one `AddRangeAsync` call (failure message `"The camera lens protector products could not be saved. Check the details and try again."`).
     - Update `UpdateProductAsync`:
       - In the compatible-model block (`List<Model>? selectedCompatibleModels = null; if (actualType is "Case" or "Glass")`) add `or "Camera Lens Protector"`, and extend the `actualType == "Glass"` empty-list rejection to `actualType is "Glass" or "Camera Lens Protector"` (message `"Add at least one compatible phone."` and field `nameof(input.CompatibleModels)` unchanged).
       - In the type `switch` add `case "Camera Lens Protector":` as a copy of `case "Glass":` using `product.CameraLensProtectorProfile!`: set `Notes = NormalizeNote(input.Notes)`; call `SynchronizeCameraLensProtectorModelFits(product.CameraLensProtectorProfile, selectedCompatibleModels)` when `selectedCompatibleModels is not null`; fall back to the profile's live fits when it is null; reject an empty list; build the name with `GlassModelNaming.Build(..., " Camera Lens Protector")`; when it differs from `product.ModelNavigation.Name`, find or create the `Model` under `(product.ModelNavigation.ManufacturerId, category.Id, name)` with `GetOrCreateCategoryAsync("CameraLensProtector")` and reassign `product.ModelId` / `product.ModelNavigation`. Never rename an existing shared `Model`. All `case` arms of this `switch` share one scope, so give the copied locals new names (for example `compatibleProtectorModels`, `protectorModelName`, `protectorCategory`, `protectorModel`); reusing the Glass names does not compile (CS0128).
     - Add `SynchronizeCameraLensProtectorModelFits(CameraLensProtector profile, IReadOnlyCollection<Model> selectedModels)` as a copy of `SynchronizeGlassModelFits` (new fits are `new CameraLensProtectorModelFit { CameraLensProtectorNavigation = profile, ModelId = model.Id, ModelNavigation = model }`).
     - Update `GetProductType(Product)` (`if (product.CameraLensProtectorProfile is not null) return "Camera Lens Protector";`) and `CaptureEditableState(Product, string)` (add the arm `"Camera Lens Protector" => new { product.CameraLensProtectorProfile!.Notes, ModelIds = product.CameraLensProtectorProfile.ModelFits.Where(fit => !fit.IsDeleted).Select(fit => fit.ModelId).OrderBy(id => id).ToArray() }` next to the `"Glass"` arm).
- Depends on: Stage 1 complete
- Edge cases / error handling:
  - Reject non-phone compatible model IDs (e.g., Cable/Glass/Case models), missing manufacturer/seller, duplicate compatible model IDs on edit (`CompatibleModels`), empty compatible model list, or zero/negative count with field-level `ServiceResult`.
  - Editing compatible phones on one unit of a multi-unit batch moves only that `Product` to the new matching `Model` (find-or-create), leaving sibling products unchanged.
- Tests:
  - `ProductsDataServiceTests.cs` (mirror the existing `CreateGlassesAsync_*` tests, `GetInventoryRowsAsync_includes_glass_products_and_supports_glass_filter`, and `UpdateProductAsync_case_uses_phone_model_ids_and_rejects_ineligible_models`): batch create (including `Buy` transactions + category auto-creation when missing), failure paths (count, price overflow, invalid/non-phone compatible model, missing manufacturer/seller), `GetInventoryRowsAsync("cameralensprotector")` & `"all"`, `GetDetailsAsync(..., "cameralensprotector")` & `"Camera Lens Protector"` (excludes soft-deleted fits), `UpdateProductAsync` (fit add/remove/re-add, notes, model rename isolation, and unchanged returns `Changed == false`).
  - `ProductsDataServiceEditIncludesTests.cs`: add `GetProductForEditAsync_loads_camera_lens_protector_compatible_model_navigation()`.
- Verify: CI green (`Action: #<run> — Success`).
- Done when: All `ProductsDataService` create/read/edit paths and tests pass in CI.
- Risk: HIGH
- Confidence: HIGH

---

## ~~[x] Step 2.2 — Spec keys, invoice extras, `TransactionsDataService` integration, and Stage 2 validation~~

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
  - Stage 2 graph refresh per *How to read this plan* (separate `chore(graph)` commit; skipped by chatbot Actors).
- Done when: Spec grouping, sell selection, invoice factor generation, and Stage 2 tests pass in CI.
- Risk: LOW
- Confidence: HIGH

---

# Stage 3 — Add CameraLensProtector web pages, navigation, edit/details UI, and docs

## ~~[x] Step 3.1 — `CreateCameraLensProtector` page, JS wiring, Navigation menu, `Products/Index` tab, and tests~~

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
  1. Create `Web/Pages/Products/CreateCameraLensProtector.cshtml.cs` as a copy of `CreateCase.cshtml.cs` (`CreateCaseModel` becomes `CreateCameraLensProtectorModel(IProductsDataService dataService)`, `CreateCaseInputModel` becomes `CreateCameraLensProtectorInputModel`, `CreateCasesAsync` becomes `CreateCameraLensProtectorsAsync`):
     - `[BindProperty] public CreateCameraLensProtectorInputModel Input { get; set; } = new();`
     - `Message`, `[TempData] SuccessMessage`, `Manufacturers`, `SelectedFits`, `FitTemplate`
     - `OnGetAsync`, `OnGetModelsAsync(int manufacturerId)` (lists `"Phone"` models), `OnPostCreateManufacturerAsync`, `OnPostCreateModelAsync`
     - `OnPostAsync`: validates `ModelState`, calls `dataService.CreateCameraLensProtectorsAsync(Input)`, surfaces field/general errors while repopulating `Manufacturers` and `SelectedFits`, sets `SuccessMessage = Input.Count == 1 ? "Camera lens protector created successfully." : $"Created {Input.Count} camera lens protector(s) successfully."`, redirects to self.
  2. Create `Web/Pages/Products/CreateCameraLensProtector.cshtml` as a copy of `CreateCase.cshtml` (`@model` becomes `MobileShop.Web.Pages.Products.CreateCameraLensProtectorModel`; every user-visible `case` string is reworded for camera lens protectors: page title and heading, the `Case manufacturer` label and its placeholder option, the add-manufacturer button label and modal title, the `Case details` section title, and the `Save case` button) with these id renames: `#caseManufacturerSelect` to `#cameraLensProtectorManufacturerSelect`, `#addCaseManufacturerModal` (and its `-title`) to `#addCameraLensProtectorManufacturerModal`, `#newCaseManufacturerName` to `#newCameraLensProtectorManufacturerName`, `#saveCaseManufacturerBtn` to `#saveCameraLensProtectorManufacturerBtn`. Keep every other id and the `@section Scripts` block exactly as in `CreateCase.cshtml`: `create-glass-fits.js` looks up `#productCreateForm`, `#glassFitList`, `#glassFitTemplate`, `#glassFitEmpty`, `#glassFitValidation`, `#glassFitLive`, `#openCompatiblePhoneModal`, `#addCompatiblePhoneModal`, and the other compatible-phone modal ids by name.
  3. In `Web/wwwroot/js/create-glass-fits.js` (lines 20-21): extend the `||` chains of `productManufacturer` and `saveProductManufacturerButton` with `|| document.getElementById('cameraLensProtectorManufacturerSelect')` and `|| document.getElementById('saveCameraLensProtectorManufacturerBtn')`. The script finds the manufacturer modal's input with `modal.querySelector('input')`, so the input id is free.
  4. In `Web/Pages/Products/Index.cshtml`: add `("cameralensprotector", "Camera Lens Protectors", "/Products/CreateCameraLensProtector", "Create camera lens protector")` to `tabs`.
  5. In `Web/Pages/Products/Index.cshtml.cs`: add `"cameralensprotector" => "CameraLensProtector",` to `GetCategoryName()` (Case-style on purpose, Assumption A3).
  6. In `Web/ViewComponents/NavigationMenuViewComponent.cs`: add `Link("Add camera lens protector", "Register a new camera lens protector.", "/Products/CreateCameraLensProtector", "nav-subicon-plus")` to the `"products"` sub-items.
- Depends on: Step 2.1
- Edge cases / error handling:
  - Invalid `ModelState` or service validation failure repopulates `SelectedFits` in added order so users do not lose picked compatible phones on postback.
  - Inline manufacturer creation from `#addCameraLensProtectorManufacturerModal` appends to both `#cameraLensProtectorManufacturerSelect` and `#compatiblePhoneManufacturer` without reloading the page.
  - Selecting a manufacturer on the `Camera Lens Protectors` tab in `Products/Index` queries `GetModelsAsync(id, "CameraLensProtector")` so the `ModelId` filter shows Camera Lens Protector models.
- Tests:
  - `CreateAccessoryModelTests.cs` (mirror `Case_Create_Works`, `Headphone_InvalidModelState_RepopulatesDropdowns`, and `CreateGlassModelTests.OnPostAsync_redisplay_labels_each_selected_phone_with_its_manufacturer_in_added_order`): add `CameraLensProtector_Create_Works()`, `CameraLensProtector_InvalidModelState_RepopulatesDropdownsAndFits()`, and `CameraLensProtector_GetModels_ReturnsPhoneModelsOnly()`.
- Verify: CI green (`Action: #<run> — Success`).
- Done when: Create page, JS wiring, nav item, Index tab/filter, and PageModel tests pass in CI.
- Risk: LOW
- Confidence: HIGH

---

## ~~[x] Step 3.2 — Details, Edit UI, documentation (`docs/erd.mermaid`, `README.md`), and Stage 3 validation~~

- Files:
  - inspect: `Web/Pages/Products/Details.cshtml`, `Web/Pages/Products/Details.cshtml.cs`, `Web/Pages/Products/Edit.cshtml`, `Web/Pages/Products/Edit.cshtml.cs`, `Web/Pages/Shared/_ProductEditForm.cshtml`, `docs/erd.mermaid`, `README.md`, `Tests/Web/Pages/Products/EditModelTests.cs`, `Tests/Web/Pages/Products/IndexModelTests.cs` (the Moq pattern for a mocked `IProductsDataService`)
  - create: `Tests/Web/Pages/Products/DetailsModelTests.cs`
  - modify: `Web/Pages/Products/Details.cshtml`, `Web/Pages/Products/Details.cshtml.cs`, `Web/Pages/Products/Edit.cshtml`, `Web/Pages/Products/Edit.cshtml.cs`, `Web/Pages/Shared/_ProductEditForm.cshtml`, `docs/erd.mermaid`, `README.md`, `Tests/Web/Pages/Products/EditModelTests.cs`
  - do not touch: `src/MobileShop.Api/*`, `Dal/Migrations/*`
- Symbols: `Details.cshtml` `indexType`, `DetailsModel.OnPostDeleteAsync`, `EditModel.PopulateDropdownsAsync`, `EditModel.MapToEditModel`, `EditModel.GetProductType`, `EditModel.GetProfileNotes`, `_ProductEditForm.cshtml`, `Edit.cshtml` `@section Scripts`, `docs/erd.mermaid`, `README.md`, `DetailsModelTests`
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
  - `DetailsModelTests.cs` (new; no `DetailsModel` test exists today): with a mocked `IProductsDataService` whose `SoftDeleteProductAsync` succeeds, `OnPostDeleteAsync(id, "Camera Lens Protector")` redirects to `/Products/Index` with `type = "cameralensprotector"`.
- Verify:
  - CI green (`Action: #<run> — Success`).
  - Stage 3 validation: Create, Index tab, Details, Edit, Sell/Factor, and docs all match cleanly.
  - Stage 3 graph refresh per *How to read this plan* (separate `chore(graph)` commit; skipped by chatbot Actors).
- Done when: Details, Edit, docs, and Stage 3 tests pass in CI.
- Risk: MEDIUM
- Confidence: HIGH

---

# Stage 4 — Add multiple select and bulk soft-delete to the Products list page

## ~~[x] Step 4.1 — Batch soft-delete service contract, implementation, API stub, and unit tests~~

- Files:
  - inspect: `Services/DataServices/Interfaces/IProductsDataService.cs`, `Services/DataServices/Dal/ProductsDataService.cs`, `Services/DataServices/Api/ApiProductsDataService.cs`, `Dal/Repo/IBaseRepo.cs`, `Dal/Repo/BaseRepo.cs`, `Services/DataServices/Dal/TransactionsDataService.cs`, `Services/DataServices/Dal/ReportsDataService.cs`, `Services/DataServices/Dal/HomeDataService.cs`, `Services/DataServices/Dal/PeopleDataService.cs`, `Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs`
  - modify: `Services/DataServices/Interfaces/IProductsDataService.cs`, `Services/DataServices/Dal/ProductsDataService.cs`, `Services/DataServices/Api/ApiProductsDataService.cs`, `Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs`, `Tests/Services/DataServices/Dal/TransactionsDataServiceTests.cs`, `Tests/Services/DataServices/Dal/ReportsDataServiceTests.cs`, `Tests/Services/DataServices/Dal/HomeDataServiceTests.cs`, `Tests/Services/DataServices/Dal/PeopleDataServiceTests.cs`
  - do not touch: `Dal/Migrations/*`, `Web/*`, `src/MobileShop.Api/*`, and the four data services listed under inspect (the consequence tests only read them)
- Symbols: `IProductsDataService.SoftDeleteProductsAsync`, `ProductsDataService.SoftDeleteProductsAsync`, `ApiProductsDataService.SoftDeleteProductsAsync`, `IBaseRepo<Product>.CountAsync`, `IBaseRepo<Product>.DeleteRangeAsync`
- Current -> Desired:
  - Currently `IProductsDataService` only exposes `SoftDeleteProductAsync(int productId)` for single-item deletion from `Details`.
  - Add atomic batch soft-delete `SoftDeleteProductsAsync(IReadOnlyCollection<int> productIds)` that deletes no `Transactions` rows, keeps parity with the single delete (no sold-product guard: the user decided to warn, not block; Assumption A2), and guarantees zero partial deletions on bad input.
  - Pin, with four small tests, what a soft-deleted product does to the transaction views and reports; these are the claims of the sold-product warning that Step 4.2 shows.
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
  - Soft-delete sets `Product.IsDeleted = true` only: no `Transactions` row changes, and filtered unique `Barcode` values (`IsDeleted = 0`) are freed. Every query that reaches a product through the required `Transaction.ProductNavigation` stops seeing the deleted product's transactions, exactly as with today's single delete (Assumption A2 lists the affected views; the consequence tests below pin them).
- Tests:
  - `ProductsDataServiceTests.cs`:
    - `SoftDeleteProductsAsync_soft_deletes_multiple_products_and_preserves_transactions()` (tests mixed product types including Camera Lens Protector, verifies hidden from `GetInventoryRowsAsync` & `GetDetailsAsync`, `IgnoreQueryFilters()` `IsDeleted == true`, and `Transactions` still present).
    - `SoftDeleteProductsAsync_deduplicates_duplicate_ids()`.
    - `SoftDeleteProductsAsync_rejects_empty_and_non_positive_ids()`.
    - `SoftDeleteProductsAsync_is_atomic_when_any_id_is_missing_or_already_deleted()` (verifies valid sibling in the same request stays `IsDeleted == false`).
  - Consequence tests (one `[Fact]` each, in the existing test class of the service they exercise). Each seeds a sold product (a `Buy` and a `Sell` transaction) with that file's existing helpers and `TestDataHelpers.CreateProduct(Context)`, soft-deletes it by setting `IsDeleted = true` on the tracked `Product` and calling `Context.SaveChanges()`, then asserts that the view no longer shows it:
    - `TransactionsDataServiceTests.GetListAsync_and_GetDetailsAsync_omit_the_transactions_of_a_soft_deleted_product()`: before the delete `GetListAsync("all", 50, false)` has 2 rows; after it, 0 rows, and `GetDetailsAsync(sellId)` and `GetTransactionFactorPdfAsync(sellId)` return `null`.
    - `ReportsDataServiceTests.GetProfitLossRowsAsync_and_total_leave_out_a_soft_deleted_product()`: a kept product (`Buy` 100, `Sell` 350) and a removed one (`Buy` 200, `Sell` 500) in the same month; before the delete `GetProfitLossRowsAsync(null, null)` returns two rows and `GetProfitLossTotalAsync(null, null)` is `550`; after soft-deleting the removed one it returns only the kept product's row and the total is `250`.
    - `HomeDataServiceTests.GetRecentTransactionsAsync_omits_the_transactions_of_a_soft_deleted_product()`: seed with `TestDataHelpers.SeedShopSentinels(Context)` and add the transactions the way the neighbouring `GetRecentTransactionsAsync_orders_limits_and_projects_cards_with_shop_fallback` does; `GetRecentTransactionsAsync()` returns 2 cards before the delete and none after it.
    - `PeopleDataServiceTests.GetCustomerDetailsAsync_and_GetSellerDetailsAsync_omit_a_soft_deleted_product()`: the customer's `Products` (through the `Sell`) and the seller's `Products` (through the `Buy`) each contain the product before the delete and are empty after it. Do not assert the list counts: `GetCustomerRowsAsync` still counts the hidden sale (Assumption A2).
  - If one of these assertions fails, do not edit it to match the result: stop and report the exact conflict (the warning text in *Shared Contracts* is then wrong) and wait for the Planner or the user.
- Verify: CI green (`Action: #<run> — Success`).
- Done when: `SoftDeleteProductsAsync` contract, DAL implementation, API stub, service unit tests, and the four consequence tests pass in CI.
- Risk: MEDIUM
- Confidence: HIGH

---

## ~~[x] Step 4.2 — `Products/Index` multi-select UI, bulk delete handler, sold-product warning, JS/CSS, PageModel tests, and final validation~~

- Files:
  - inspect: `Web/Pages/Products/Index.cshtml`, `Web/Pages/Products/Index.cshtml.cs`, `Web/Pages/Products/Details.cshtml`, `Web/Pages/Products/Details.cshtml.cs`, `Web/Pages/Transactions/Index.cshtml`, `Web/Pages/Shared/_ProductCreateSuccess.cshtml`, `Web/wwwroot/css/surfaces.css`, `Tests/Web/Pages/Products/IndexModelTests.cs`
  - create: `Web/wwwroot/js/products-bulk-select.js`, `Web/Pages/Products/ProductRemovalMessages.cs`
  - modify: `Web/Pages/Products/Index.cshtml`, `Web/Pages/Products/Index.cshtml.cs`, `Web/Pages/Products/Details.cshtml`, `Web/wwwroot/css/surfaces.css`, `Tests/Web/Pages/Products/IndexModelTests.cs`
  - do not touch: `Web/Pages/Transactions/*`, `Web/Pages/Products/Details.cshtml.cs` (the delete handler stays as is), `src/MobileShop.Api/*`, `Dal/Migrations/*`
- Symbols: `IndexModel.SelectedProductIds`, `IndexModel.SuccessMessage`, `IndexModel.ErrorMessage`, `IndexModel.OnPostDeleteSelectedAsync`, `Index.cshtml` `#bulkDeleteProductsForm`, `#selectAllProducts`, `#selectedProductsCount`, `#bulkDeleteProductsBtn`, `products-bulk-select.js`, `.bulk-actions-bar`, `.table-select-col`, `#soldProductsHint`, `#soldProductsHeadline`, `data-sold`, `data-sold-warning`, `ProductRemovalMessages.SoldWarning`, `IndexModelTests`
- Current -> Desired:
  - Currently `Products/Index` renders a filter `<form method="get">` and a read-only table where deletion requires opening each product's `Details` page one by one.
  - Add accessible row selection + select-all header checkbox, live selected count, enabled-when-selected `"Remove selected"` button with confirmation, and POST handler that soft-deletes all selected products while preserving active filters and sort order.
  - Removing a sold product (in bulk or from `Details`) shows the shared warning (Assumption A2; text in *Shared Contracts*) as an inline hint and a stronger confirmation; removing only unsold products keeps the plain confirmation. Nothing is blocked.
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
     - Keep `<div class="toolbar"><form method="get">...</form></div>` untouched (no nested forms).
     - When `Model.Products.Count > 0`, wrap the bulk action bar and the `.table-responsive` table inside `<form method="post" asp-page-handler="DeleteSelected" id="bulkDeleteProductsForm" data-sold-warning="@ProductRemovalMessages.SoldWarning">` (the Form Tag Helper emits the antiforgery token for it; add no explicit `@Html.AntiForgeryToken()`) with hidden inputs for the active filter/sort values (`type`, `partNumberId`, `availability` using `Model.AvailabilityRoute`, `manufacturerId`, `modelId`, `sortBy`, `sortDirection`). The hidden inputs, not the form `action`, carry the filters.
     - Render `.bulk-actions-bar` above `.table-responsive` with `<span id="selectedProductsCount" class="text-muted">0 selected</span>` and `<button type="submit" id="bulkDeleteProductsBtn" class="btn btn-outline-danger btn-sm" disabled>Remove selected</button>`.
     - Directly below `.bulk-actions-bar`, still inside the form and as a block of its own (not inside the flex bar), render `<div id="soldProductsHint" class="alert alert-warning" role="alert" hidden><strong id="soldProductsHeadline"></strong> @ProductRemovalMessages.SoldWarning</div>`. It stays `hidden` until the script finds a checked row with `data-sold="true"`. The text comes from the shared constant only.
     - Prepend `<th scope="col" class="table-select-col"><input type="checkbox" id="selectAllProducts" class="form-check-input" aria-label="Select all visible products" /></th>` to `<thead><tr>` and `<td class="table-select-col"><input type="checkbox" class="form-check-input js-product-select" name="SelectedProductIds" value="@p.ProductId" data-sold="@(p.IsSold ? "true" : "false")" aria-label="Select @p.Name (@p.Identifier)" /></td>` to each `<tbody><tr>`.
     - Add `@section Scripts { <script src="~/js/products-bulk-select.js" asp-append-version="true"></script> }`.
  3. Create `Web/wwwroot/js/products-bulk-select.js`:
     - Syncs `#selectAllProducts` (`checked` and `indeterminate` states) with all `.js-product-select` checkboxes, updates `#selectedProductsCount` (`"{n} selected"`), toggles `#bulkDeleteProductsBtn.disabled`, and on `#bulkDeleteProductsForm` `submit` prevents submission when count is 0 or asks for confirmation with `confirm(...)` (text below; the plain text matches the `Details.cshtml` line 26 delete confirmation).
     - Sold-product rule: `soldCount` is the number of checked `.js-product-select` boxes whose `dataset.sold === "true"`. When `soldCount > 0`, remove `hidden` from `#soldProductsHint` and set `#soldProductsHeadline` to `"1 selected product is already sold."` or `"{soldCount} selected products are already sold."`; when it is `0`, hide the hint again. The `confirm` text on submit: with `soldCount === 0`, `"Remove " + count + (count === 1 ? " selected product?" : " selected products?")`; with `soldCount > 0`, `(count === 1 ? "The selected product is already sold." : soldCount + " of the " + count + " selected products are already sold.") + "\n\n" + form.dataset.soldWarning + "\n\nRemove anyway?"`. Cancel prevents the submit. The warning text is read from `form.dataset.soldWarning`; the script never hard-codes it.
  4. Update `Web/wwwroot/css/surfaces.css` (organised in `BEGIN/END surfaces-*-v1` blocks): at the end of the `surfaces-tables-v1` block add compact `.bulk-actions-bar` (flex layout, gap, margin-bottom) and `.table-select-col` (fixed narrow column width, centered alignment); in the `surfaces-feedback-v1` block, right after `.alert-danger`, add `.alert-warning { border-color: var(--warn); }` (the site's `.alert` is custom-themed and has no warning variant, so without it the hint would get Bootstrap's own yellow border).
  5. Create `Web/Pages/Products/ProductRemovalMessages.cs`: file-scoped `namespace MobileShop.Web.Pages.Products;`, `public static class ProductRemovalMessages` with a one-line XML summary and `public const string SoldWarning = "...";` holding exactly the text from *Shared Contracts*. Only changes 2 and 6 use it. Add no usings: the pages live in the same namespace and `_ViewImports.cshtml` stays untouched.
  6. Update `Web/Pages/Products/Details.cshtml` (single Remove; this reading of the request is Assumption A2): in the existing `@{ ... }` block add `var isSold = Model.Product is not null && Model.Product.OwnerLabel != "Not sold";` and `var removeConfirm = isSold ? "This product is already sold.\n\n" + ProductRemovalMessages.SoldWarning + "\n\nRemove anyway?" : "Remove this product?";`. On the Delete `<form>` replace `onsubmit="return confirm('Remove this product?');"` with `data-confirm="@removeConfirm" onsubmit="return confirm(this.dataset.confirm);"` (Razor HTML-encodes the attribute and `dataset` decodes it, so quotes and apostrophes in the text are safe). Reuse `isSold` in the status chip instead of its inline `"Not sold"` comparison, so the rule lives once. Unsold products keep today's text. `Details.cshtml.cs` is not changed.
- Depends on: Step 4.1
- Edge cases / error handling:
  - Keeping `#bulkDeleteProductsForm` as a sibling *after* `<div class="toolbar"><form method="get">...</form></div>` guarantees valid HTML and ensures filter dropdown auto-submits (`onchange="this.form.submit()"`) never trigger POST deletion.
  - With JS disabled, individual row checkboxes still post `SelectedProductIds` cleanly, and server-side validation handles zero selections with an error banner.
  - The sold-product warning is advisory and client-side, like today's `confirm('Remove this product?')`: with JS disabled (or a hand-made POST) no hint or confirmation appears and the removal still works (Assumption A2).
  - All existing `IndexModelTests` `OnGetAsync` tests keep passing without breaking constructor signature (`IndexModel(IProductsDataService dataService)` unchanged).
  - Side effect (intended): `DetailsModel.OnPostDeleteAsync` already stores `[TempData] SuccessMessage = "Product removed."` and redirects to `/Products/Index`, where nothing reads it today; the new `IndexModel.SuccessMessage` will show it after single deletes too. Mention this in `act.md`.
- Tests:
  - `IndexModelTests.cs`:
    - `OnPostDeleteSelectedAsync_CallsServiceSetsSuccessMessageAndPreservesFilters()`
    - `OnPostDeleteSelectedAsync_SingleProductUsesSingularMessage()`
    - `OnPostDeleteSelectedAsync_FailureSetsErrorMessageAndPreservesFilters()`
    - `OnPostDeleteSelectedAsync_EmptySelectionReturnsFailureWithoutSuccessMessage()`
- Verify:
  - CI green (`Action: #<run> — Success`).
  - `grep -rl "Removing a sold product also hides" src` lists only `src/MobileShop.Web/Pages/Products/ProductRemovalMessages.cs` (the warning text has one source). The hint and the confirmations have no automated UI test in this repo; Job B reads `Index.cshtml`, `products-bulk-select.js`, and `Details.cshtml` against changes 2, 3 and 6.
  - Stage 4 + Full Final Validation:
    - `git diff --name-only --diff-filter=A 94225f2..HEAD -- src/MobileShop.Dal/Migrations` contains only `20261130100000_AddCameraLensProtectors.cs` and `20261130100000_AddCameraLensProtectors.Designer.cs`.
    - `git diff --name-only 94225f2..HEAD -- src/MobileShop.Api src/MobileShop.Scripts .github` is empty.
    - `MigrationChainTests`, `DatabaseMigratorTests`, `SampleDataSeedTests`, `ProductsDataServiceTests`, `ProductsDataServiceEditIncludesTests`, `ProductSpecExtensionsTests`, `TransactionsDataServiceTests`, `CreateAccessoryModelTests`, `EditModelTests`, and `IndexModelTests` all pass in CI.
    - Stage 4 graph refresh per *How to read this plan* (separate `chore(graph)` commit; skipped by chatbot Actors).
- Done when: All 4 stages are implemented, the sold-product warning is in place (bulk list and `Details`), all checks in Global Definition of Done pass in CI, and no unresolved defects remain.
- Risk: MEDIUM
- Confidence: HIGH

---

## Global Definition of Done

- `CameraLensProtector` & `CameraLensProtectorModelFit` entities, EF configurations, `AppDbContext`, snapshot, Designer (`IDENTICAL` to snapshot), additive migration `20261130100000_AddCameraLensProtectors`, and sample-data wiring exist. A database at the last release (`20261121100000_AddHeadphones`) upgrades through all three unreleased migrations with every other table unchanged (`MigrationChainTests.Update_from_the_last_release_keeps_every_connector`), and `DatabaseMigrator.Migrate(...)` takes its verified backup first (`DatabaseMigratorTests.Legacy_migration_database_is_backed_up_before_upgrade`).
- `ProductsDataService`, `TransactionsDataService`, `ProductSpecExtensions`, `InvoiceProfileExtensions`, and `ApiProductsDataService` (stub only) support `CameraLensProtector` end-to-end and batch `SoftDeleteProductsAsync` atomically.
- Web UI supports creating, listing, filtering, inspecting (`Details`), editing (`Edit`), selling, invoicing, and bulk soft-deleting (`Products/Index`) products, with `docs/erd.mermaid` and `README.md` updated. Removing a sold product (in bulk or from `Details`) shows the shared warning `ProductRemovalMessages.SoldWarning` as a hint and a stronger confirmation instead of blocking (Assumption A2).
- No unrelated refactors (`ProductCreateRegistry`, `_ProductCreate*Form`, `product-create-modal.js`, `src/MobileShop.Api`, `GlobalUsings.cs` violations); CI green (`Action: #<run_number> — Success`); the knowledge graph refreshed once per stage (Assumption A4).
- The four consequence tests of Step 4.1 pass in CI, so every claim in the warning text is proven; no open decision remains (A2 was resolved by the user on 2026-12-04).
