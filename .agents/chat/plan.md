# Plan — Stage 1 — Add the Connectors lookup table, seeded and readable

## Reviewer Briefing
- Phase: replace the `CableConnector` enum with a `Connectors` lookup table in four stages (see `TODO.md`). This plan is Stage 1 only: add and seed the table. Nothing that reads the enum changes, no stored data is touched, and the only API-side edit is the one stub the interface forces (`project.md` allows it because this plan names it). Stages 2 to 4 are planned when they start. Line numbers below are from `c94ee3c`; find each site by symbol.
- Step 1 is the only MEDIUM-risk, MEDIUM-confidence step: a hand-written migration, a hand-edited snapshot and a Designer built with the splice recipe, because there is no local `dotnet` and CI is the only gate. Check M1 operation by operation (CreateTable like `Cpus`, unique partial index, seed `Sql`, Down = DropTable), that the seed carries the friendlier names, that M1 sorts after `20261121100000_AddHeadphones`, and that `act.md` shows the recipe's diff printing IDENTICAL. `Snapshot_matches_the_current_model` gates the snapshot only; it does not read the Designer.
- Steps 2 and 3 are LOW risk and copy the existing Cpu/Gpu pattern (`ProcessInsert`, `GetCpusAsync`). Step 2 has MEDIUM confidence because it edits the two shared test base classes (27 test classes derive from them directly, one of them the intermediate base `BaseRepoTests<TEntity, TRepo>`) and a note in `ProductsDataServiceTests.cs` mentions a first-model-build race in the InMemory provider (see its edge cases).
- Facts checked against `c94ee3c` while planning: development databases are built with `EnsureCreated` + `SeedIfEmpty` (they get connectors from `sample-data.json`, not from M1); neither test base runs migrations; `IProductsDataService` has exactly two implementers (Dal and Api); `ProductsDataService` is built by hand in exactly the eight test files named in Step 3.
- User decisions: friendlier names are DECIDED (2026-11-26): they are the seed names below, and the old enum names survive only as the C# constant names in `ConnectorTestData`. 'One migration one release' (same day) is an ASSUMPTION to confirm, not a decision: it can mean each migration ships in its own release, or the three table conversions merge into one migration released once after Stage 4, or one migration for everything. Stage 1 is identical under the first two and does not depend on the answer (M1 only creates and seeds `Connectors`). The third cannot be built step by step because `Snapshot_matches_the_current_model` needs M1 from the first commit. Stage 3's title in `TODO.md` is neutral for this reason; its shape is confirmed with the user before Stage 3 is planned.

## [ ] Step 1 — Create and seed the Connectors table (migration M1)
- Files: inspect (patterns to copy): `src/MobileShop.Models/Entities/Cpu.cs`, `src/MobileShop.Models/Entities/Configuration/ManufacturerConfiguration.cs`, `src/MobileShop.Dal/Migrations/20261008023227_AddCpuGpuLookups.cs`, `src/MobileShop.Dal/Migrations/20260920163656_NormalizeCatalog.cs`, `src/MobileShop.Dal/Migrations/20261121100000_AddHeadphones.cs` and its `.Designer.cs`. Create 5: `src/MobileShop.Models/Entities/Connector.cs`, `src/MobileShop.Models/Entities/Configuration/ConnectorConfiguration.cs`, `src/MobileShop.Dal/Migrations/20261122100000_CreateConnectorsTable.cs`, `src/MobileShop.Dal/Migrations/20261122100000_CreateConnectorsTable.Designer.cs`, `src/MobileShop.Tests/Dal/BaseClass/ConnectorTestData.cs`. Modify 3: `src/MobileShop.Dal/EfStructures/AppDbContext.cs`, `src/MobileShop.Dal/Migrations/AppDbContextModelSnapshot.cs`, `src/MobileShop.Tests/Dal/EfStructures/MigrationChainTests.cs`. Do not touch anything else: not `CableConnector.cs`, not the Cable, Headphone or PowerBankPort entities or configurations, not `src/MobileShop.Api`, not `src/MobileShop.Web`.
- Symbols: `Connector`, `ConnectorConfiguration`, `AppDbContext.Connectors`, `CreateConnectorsTable`, `ConnectorTestData` (constants `UsbC = 1` to `Other = 9`, `All`, `Seed(AppDbContext)`), `MigrationChainTests.Migrations_are_discovered_in_order`, `MigrationChainTests.Chain_applies_to_an_empty_database`.
- Current -> Desired: the nine connector kinds exist only as the C# enum `CableConnector` (stored as integers 0 to 8). Afterwards a migrated database has the table `Connectors` with nine rows (Id = old stored value + 1, name from the table below), and nothing reads it yet.
- Change (do these in order; the Designer is built last because it copies the snapshot):
  1. `Connector.cs`, like `Cpu.cs` without the `Laptops` collection (no inverse collections):
     ```csharp
     namespace MobileShop.Models.Entities;

     [Table("Connectors")]
     public class Connector : BaseEntity
     {
         [Required, StringLength(100)]
         public string Name { get; set; } = string.Empty;
     }
     ```
  2. `ConnectorConfiguration.cs` in `Models/Entities/Configuration`: `public class ConnectorConfiguration : IEntityTypeConfiguration<Connector>` whose `Configure` holds only the `HasIndex(...).IsUnique().HasFilter("IsDeleted = 0")` statement and its comment, copied from `ManufacturerConfiguration` (leave out its `HasMany`). `AppDbContext` picks it up through `ApplyConfigurationsFromAssembly`.
  3. `AppDbContext.cs`: add `public virtual DbSet<Connector> Connectors => Set<Connector>();` after the `Gpus` line (25), under `// lookups`.
  4. `AppDbContextModelSnapshot.cs`: add one entity block, between the `Color` block (ends line 283) and the `Cpu` block (starts line 285). Copy the `Manufacturer` block (lines 623 to 649) and change only the type string to `"MobileShop.Models.Entities.Connector"` and `ToTable("Manufacturers")` to `ToTable("Connectors")`. Keep `Name` as required with `HasMaxLength(100)` and the `HasIndex("Name").IsUnique().HasFilter("IsDeleted = 0")` lines. Nothing else in the snapshot changes: `Connector` has no navigations, so the relationship section near line 1639 gets no entry.
  5. `20261122100000_CreateConnectorsTable.cs`, hand-written (do not run `dotnet ef migrations add`). File header and class shape as in `20261121100000_AddHeadphones.cs` (`using Microsoft.EntityFrameworkCore.Migrations;`, `#nullable disable`, `namespace MobileShop.Dal.Migrations { /// <inheritdoc /> public partial class CreateConnectorsTable : Migration ... }`). `Up`, in this order: (a) `CreateTable` named `Connectors` with the columns of `Cpus` in `AddCpuGpuLookups.cs` lines 11 to 21 (`Id` int autoincrement, `Name` TEXT max 100 not null, `TimeStamp` BLOB `rowVersion: true, nullable: true`, `IsDeleted` bool) and `table.PrimaryKey("PK_Connectors", x => x.Id)`; (b) `CreateIndex(name: "IX_Connectors_Name", table: "Connectors", column: "Name", unique: true, filter: "IsDeleted = 0")`, as `IX_Manufacturers_Name` in `20260920163656_NormalizeCatalog.cs` lines 557 to 562; (c) `migrationBuilder.Sql("""...""")` with the seed below, verbatim. `Down`: `migrationBuilder.DropTable(name: "Connectors")`.
     ```sql
     INSERT INTO "Connectors" ("Id", "Name", "IsDeleted") VALUES
         (1, 'USB-C', 0), (2, 'USB-A', 0), (3, 'Lightning', 0), (4, 'Micro-USB', 0), (5, 'Mini-USB', 0),
         (6, 'USB-B', 0), (7, 'HDMI', 0), (8, '3.5 mm jack', 0), (9, 'Other', 0);
     ```
     | Id | Name | Old enum member (stored value) |
     |---|---|---|
     | 1 | USB-C | UsbC (0) |
     | 2 | USB-A | UsbA (1) |
     | 3 | Lightning | Lightning (2) |
     | 4 | Micro-USB | MicroUsb (3) |
     | 5 | Mini-USB | UsbMini (4) |
     | 6 | USB-B | UsbB (5) |
     | 7 | HDMI | Hdmi (6) |
     | 8 | 3.5 mm jack | Jack35 (7) |
     | 9 | Other | Other (8) |
  6. `20261122100000_CreateConnectorsTable.Designer.cs`: build it with this recipe, run from `src/MobileShop.Dal/Migrations` after the snapshot edit is saved. The Designer's model body must equal the snapshot's; the recipe copies the snapshot body into a copy of the previous Designer, and the last line is the check. It must print `IDENTICAL`; if it prints a diff, fix the snapshot or rerun the recipe, never edit the Designer by hand.
     ```bash
     splice() {  # usage: splice <previous id_Name> <new id_Name>
       PREV=$1; NEW=$2
       { awk '{print} /pragma warning disable 612, 618/{exit}' $PREV.Designer.cs | sed -e '/Migration(/s/'$PREV'/'$NEW'/' -e 's/partial class '${PREV#*_}'/partial class '${NEW#*_}'/'
         awk '/pragma warning disable 612, 618/{f=1;next} /pragma warning restore 612, 618/{f=0} f' AppDbContextModelSnapshot.cs
         awk '/pragma warning restore 612, 618/{f=1} f' $PREV.Designer.cs
       } > $NEW.Designer.cs
     }
     body() { awk '/pragma warning disable 612, 618/{f=1;next} /pragma warning restore 612, 618/{f=0} f' $1; }
     splice 20261121100000_AddHeadphones 20261122100000_CreateConnectorsTable
     diff <(body 20261122100000_CreateConnectorsTable.Designer.cs) <(body AppDbContextModelSnapshot.cs) && echo IDENTICAL
     ```
  7. `ConnectorTestData.cs` (namespace `MobileShop.Tests.Dal.BaseClass`, already a global using in the test project). The constants keep the old enum member names so later tests read the same; `All` pairs each Id with its friendlier name; `Seed` adds the nine `Connector` rows with explicit Ids, calls `SaveChanges()`, then `context.ChangeTracker.Clear()` so the seeded rows are not tracked (a tracked connector would let EF fix up a navigation and hide a missing `Include` in later stages):
     ```csharp
     public static class ConnectorTestData
     {
         public const int UsbC = 1, UsbA = 2, Lightning = 3, MicroUsb = 4, UsbMini = 5, UsbB = 6, Hdmi = 7, Jack35 = 8, Other = 9;

         public static readonly IReadOnlyList<(int Id, string Name)> All =
         [
             (UsbC, "USB-C"), (UsbA, "USB-A"), (Lightning, "Lightning"), (MicroUsb, "Micro-USB"), (UsbMini, "Mini-USB"),
             (UsbB, "USB-B"), (Hdmi, "HDMI"), (Jack35, "3.5 mm jack"), (Other, "Other")
         ];

         public static void Seed(AppDbContext context) { /* add, SaveChanges, ChangeTracker.Clear() */ }
     }
     ```
  8. `MigrationChainTests.cs`: see Tests.
- Depends on: nothing.
- Edge cases / error handling: no `HasData`: the seed lives in the migration with explicit Ids 1 to 9, so the autoincrement continues at 10 for rows users add later. `Connector` is a short name: write `MobileShop.Models.Entities.Connector` only where the compiler reports a clash (none found at `c94ee3c`). Do not add navigations, foreign keys or any change to the Cable, Headphone and PowerBankPort tables: they move in Stage 3. A database made by `EnsureCreated` gets the new table from the model but no rows (Step 2 covers that).
- Tests (`MigrationChainTests`): (a) `Migrations_are_discovered_in_order`: append `"20261122100000_CreateConnectorsTable"` after `"20261121100000_AddHeadphones"` (line 40). (b) `Chain_applies_to_an_empty_database`: add asserts after the existing ones: the rows of `Connectors` read back ordered by Id equal `ConnectorTestData.All`, and `SELECT sql AS Value FROM sqlite_master WHERE type = 'index' AND name = 'IX_Connectors_Name'` contains `UNIQUE` and `IsDeleted = 0`. (c) New `Connectors_migration_leaves_stored_data_alone`, in the style of `Headphone_migration_keeps_existing_rows` (line 123): migrate to `"20261121100000_AddHeadphones"` with `_context.GetService<IMigrator>().Migrate(...)`, insert the same raw-SQL fixture rows (manufacturer, category, model, product and a cable with `Connector1 = 0`, `Connector2 = 2`, lines 127 to 134), call `_context.Database.Migrate()`, then assert by raw SQL that the cable still reads 0 and 2, that `Products` and `Cables` keep one row each, and that `Connectors` equals `ConnectorTestData.All`; then migrate back to `"20261121100000_AddHeadphones"` and assert that the `Connectors` table is gone (`SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Connectors'` is 0) and the cable still reads 0 and 2. `Snapshot_matches_the_current_model` needs no edit; it fails if the snapshot block is wrong.
- Verify: CI is green on the pushed commit; record `Action: #<run_number> — Success` in `act.md`. Run the recipe from `src/MobileShop.Dal/Migrations` and paste its final line (`IDENTICAL`) into `act.md`.
- Done when: CI green; the recipe printed IDENTICAL; M1 sorts last (test a); the chain tests (b) and (c) and `Snapshot_matches_the_current_model` pass; only the eight files above changed (plus this heading and `act.md`). Suggested commit: `feat(dal): add the Connectors lookup table`.
- Risk: MEDIUM
- Confidence: MEDIUM

## [ ] Step 2 — Seed the development and test databases
- Files: modify 6: `src/MobileShop.Dal/Initialization/SampleDataLoader.cs`, `src/MobileShop.Dal/Initialization/SampleDataInitializer.cs`, `src/MobileShop.Dal/Initialization/sample-data.json`, `src/MobileShop.Tests/Dal/BaseClass/RepoTestBase.cs`, `src/MobileShop.Tests/Dal/BaseClass/SqliteRepoTestBase.cs`, `src/MobileShop.Tests/Dal/Initialization/SampleDataSeedTests.cs`. Do not touch anything else (`ClearData` stays unchanged, as it does for Cpus and Gpus).
- Symbols: `SampleDataSet.Connectors`, `SampleDataLoader.Load`, `SampleDataInitializer.SeedData`, `SampleDataInitializer.ProcessInsert` (local function), `ConnectorTestData.Seed`, `SampleDataSeedTests.Development_startup_recreates_and_seeds_database_with_expected_counts`, `SampleDataSeedTests.SeedFreshDatabase`.
- Current -> Desired: databases built by `EnsureCreated` (the development database through `DatabaseInitializer.InitializeForDevelopment`, and both test base classes) have the `Connectors` table but no rows. Afterwards the sample data seeds the nine rows and both test base classes seed them too.
- Change:
  1. `sample-data.json`: add a `"connectors"` array right after the `"colors"` array, nine objects in the same layout as `colors` (`"id"` and `"name"`, one property per line), with the Ids and names of the seed table in Step 1. The array must exist: `SampleDataLoader.Load` reads each array with `root.GetProperty(...)`, which throws when the property is missing.
  2. `SampleDataLoader.cs`: add `public List<Connector> Connectors { get; init; } = [];` to `SampleDataSet` (after `Colors`, line 11) and `Connectors = Deserialize<Connector>(root, "connectors"),` to `Load()` (after the `Colors` line, line 60).
  3. `SampleDataInitializer.cs`: in `SeedData`, add `ProcessInsert(context, context.Connectors, data.Connectors);` immediately before the `Cables` line (76).
  4. `RepoTestBase.cs`: in the constructor, call `ConnectorTestData.Seed(Context);` right after `Context = new AppDbContext(options);`. `SqliteRepoTestBase.cs`: call it right after `Context.Database.EnsureCreated();`.
- Depends on: Step 1.
- Edge cases / error handling: neither test base runs migrations, so without this no connector row exists when Stage 2 validates an Id. `ProcessInsert` returns early on a non-empty table, so `ClearAndReseedDatabase` (which does not clear `Connectors`) and `DropAndCreateDatabase` (which uses `Migrate()`, so M1 has already seeded) never duplicate rows. `ProductsDataServiceTests.cs` describes a first-time model-build race in the InMemory provider and forces its catalog tests to run serially; the base constructors now do one `SaveChanges()`, which triggers that first build earlier, not more often. If CI shows an intermittent 'entity type not found' style failure after this step, do not add retries, delays or `[Collection]` attributes on your own: report it under Problems and stop.
- Tests: in `SampleDataSeedTests`, `Development_startup_recreates_and_seeds_database_with_expected_counts` also asserts `Assert.Equal(9, context.Connectors.Count());`, and a new fact (for example `Seeded_connectors_match_the_shared_list`) builds the database with `SeedFreshDatabase()` (which uses `EnsureCreated` + `SeedIfEmpty`, so the rows really come from `sample-data.json`) and asserts that the `Connectors` rows ordered by Id equal `ConnectorTestData.All`. Together with Step 1's chain test this ties the migration seed, `sample-data.json` and the test helper to one list.
- Verify: CI is green on the pushed commit; record `Action: #<run_number> — Success` in `act.md`.
- Done when: CI green and both contract checks pass. Suggested commit: `feat(dal): seed connectors for development and tests`.
- Risk: LOW
- Confidence: MEDIUM

## [ ] Step 3 — Add GetConnectorsAsync to the data service
- Files: modify 11: `src/MobileShop.Services/DataServices/Interfaces/IProductsDataService.cs`, `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs`, `src/MobileShop.Services/DataServices/Api/ApiProductsDataService.cs`, and the eight test files that build `ProductsDataService` by hand: `src/MobileShop.Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs` (also the new cases), `src/MobileShop.Tests/Services/DataServices/Dal/ProductsDataServiceEditIncludesTests.cs`, and under `src/MobileShop.Tests/Web/Pages/Products/`: `CreateAppleIdModelTests.cs`, `CreateGlassModelTests.cs`, `CreatePhoneModelTests.cs`, `CreateDeviceModelTests.cs`, `EditModelTests.cs`, `CreateAccessoryModelTests.cs`. Do not touch anything else (the API stub is the only API-side edit this plan allows).
- Symbols: `IProductsDataService.GetConnectorsAsync()`, the `ProductsDataService` primary constructor, `ProductsDataService.GetConnectorsAsync()`, `ApiProductsDataService.GetConnectorsAsync()`, `DropdownOptionViewModel(int Id, string Name)`.
- Current -> Desired: nothing can read the connector list. Afterwards the service returns the live connectors in Id order, the way `GetCpusAsync` returns CPUs.
- Change:
  1. `IProductsDataService.cs`: add `Task<IReadOnlyList<DropdownOptionViewModel>> GetConnectorsAsync();` after `GetGpusAsync` (line 39).
  2. `ProductsDataService.cs`: add `IBaseRepo<Connector> connectors,` to the primary constructor after `IBaseRepo<Gpu> gpus,` (line 26), before the logger. Add `/// <inheritdoc />` and `public async Task<IReadOnlyList<DropdownOptionViewModel>> GetConnectorsAsync()` right after `GetGpusAsync` (lines 429 to 435), with the same shape as `GetCpusAsync` (line 422) but `.OrderBy(connector => connector.Id)` and `new DropdownOptionViewModel(connector.Id, connector.Name)`.
  3. `ApiProductsDataService.cs`: after `GetGpusAsync` (lines 36 to 37) add `GetConnectorsAsync` as one stub with the same body: `=> throw new NotImplementedException("ApiProductsDataService is not implemented yet.");`.
  4. In each of the eight test files, insert `new BaseRepo<Connector>(Context)` as the argument after `new BaseRepo<Gpu>(Context)` (the next argument is `NullLogger<ProductsDataService>.Instance`). Sites: `ProductsDataServiceEditIncludesTests.cs:22`, `ProductsDataServiceTests.cs:38`, `CreateAccessoryModelTests.cs:16` (one line), `CreateAppleIdModelTests.cs:34`, `CreateDeviceModelTests.cs:6` (one long line), `CreateGlassModelTests.cs:25`, `CreatePhoneModelTests.cs:30`, `EditModelTests.cs:27`.
- Depends on: Step 2 (the new tests rely on `RepoTestBase` seeding the connectors).
- Edge cases / error handling: no DI change: `IBaseRepo<>` is registered as an open generic (`src/MobileShop.Services/ServiceCollectionExtensions.cs`, line 65). The list leaves out soft-deleted rows through the global query filter. `IProductsDataService` has exactly two implementers (Dal and Api); tests that mock the interface with Moq (`IndexModelTests`) need no change.
- Tests: new cases in `ProductsDataServiceTests` (it derives from `RepoTestBase`, so the nine connectors are already seeded): `GetConnectorsAsync` returns the nine `ConnectorTestData.All` rows as `DropdownOptionViewModel` in Id order; after marking the connector with Id 4 soft-deleted (`IsDeleted = true`, `SaveChanges()`) it returns eight rows and none has Id 4.
- Verify: this is the last step, so it runs the full validation of the Global Definition of Done. CI is green on the pushed commit (all tests, not only the new ones); record `Action: #<run_number> — Success` in `act.md`. Also record in `act.md`: the result of `git diff --stat <commit that added this plan>..HEAD` (it must list only the 25 files named in Steps 1 to 3, plus `.agents/chat/plan.md` and `.agents/chat/act.md`), and the result of `git diff --stat <commit that added this plan>..HEAD -- src/MobileShop.Web src/MobileShop.Api src/MobileShop.Models/Enums` (it must be empty).
- Done when: CI green on the final commit; the two recorded checks hold; the new cases pass. Suggested commit: `feat(services): expose the connector list`.
- Risk: LOW
- Confidence: HIGH

## Global Definition of Done
- Steps 1 to 3 are committed and pushed, one commit each, with each heading struck in this file; CI is green after each, and the final run is cited with its run number.
- A database migrated to HEAD has the table `Connectors` with Ids 1 to 9 and the friendlier names, and the partial unique index `IX_Connectors_Name` (`IsDeleted = 0`). A database built by `EnsureCreated` plus the sample seed has the same nine rows (from `sample-data.json`), and both test base classes seed them.
- `IProductsDataService.GetConnectorsAsync()` returns the live connectors in Id order on the Dal service; the API service has its one forced stub.
- Unchanged: stored data, the `CableConnector` enum, the Cable, Headphone and PowerBankPort entities and tables, `src/MobileShop.Web`, `src/MobileShop.Api`. `Snapshot_matches_the_current_model` and every existing test pass.
- Evidence on record in `act.md` for the Reviewer: the CI run numbers, the recipe's `IDENTICAL` line (Step 1) and the two `git diff --stat` checks (Step 3).
