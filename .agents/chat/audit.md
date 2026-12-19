# Audit — Job A review of plan.md (Stage 5 / Step 1: bulk clear/re-add + Sell date span)

**APPROVED WITH CORRECTIONS.** One HIGH finding, narrow: the plan's core mechanism ("set the navigation to null = real DELETE") is unproven in this repo and, per EF Core's orphan rules, very likely throws on `SaveChangesAsync` with the current FK config. Same architecture; the Planner only has to pick and specify the deletion mechanism. Static review only (no `dotnet`; EF Core 10.0.12 source/binaries not on this box).

## Findings

### HIGH — Step 1, Change 1–2: nulling the navigation is not a hard delete here, and the plan leaves the real mechanism undecided
- **Location:** plan.md Step 1 "Change" items 1–2 and "Verified in code" bullet 3 ("nulling them deletes the row").
- **Problem:** Both relationships are required (`SecondHand.ProductId` / `Guarantee.ProductId` are non-nullable `int`) and configured `.OnDelete(DeleteBehavior.NoAction)` (`SecondHandConfiguration.cs`, `GuaranteeConfiguration.cs`; snapshot also `NoAction`). EF Core only auto-deletes an orphaned dependent when the required FK is `Cascade`/`ClientCascade` (`InternalEntityEntry.HandleConceptualNulls` selects the "cascade FK" by that behavior). With `NoAction`, severing a required relationship leaves a conceptual-null FK and EF throws `InvalidOperationException: The association between entity types 'Product' and 'SecondHand' ... has been severed ... configure the relationship to use cascade deletes`. This is change-tracker behavior, so InMemory would throw too.
- **Evidence:**
  - Nothing in the repo proves otherwise. The single edit's `product.SecondHandProfile = null` (`ProductsDataService.cs:1851`) is not covered by any test that clears an existing profile (the Headphone edit test at `ProductsDataServiceTests.cs` ~3335–3372 passes `IsSecondHand = true` for a non-device type and never had a profile), and nothing runs it on SQLite. So "mirrors behavior the single edit already has" is an unverified claim; the single edit may have the same latent defect.
  - No hard-delete path exists in the codebase: `grep` of `src` (non-test) finds no `.Remove(`/`EntityState.Deleted`; `BaseRepo.Delete*` all soft-delete (`IsDeleted = true`); `IBaseRepo` exposes neither `Context` nor a remove/ignore-filters API; `ProductsDataService` injects only `IBaseRepo<…>` (no `SecondHand` repo, no `AppDbContext`). Soft delete is the project convention (e.g. model fits at `ProductsDataService.cs:2795`).
  - The plan forbids a migration/snapshot change and any `BaseRepo`/`ModelBuilderExtensions` change, which rules out the two obvious routes (switch FK to `Cascade`/`ClientCascade`, or add a repo hard-delete) without the Planner saying so. As written, the Actor would hit the exception in its own new SQLite test at phase b and have to invent the fix: an architectural decision.
- **Fix (Planner decides, then specifies exactly):** choose one mechanism that works under these constraints and name the exact calls, e.g.
  1. keep soft-delete but make re-add reuse the row: load the soft-deleted profile ignoring the filter (needs a defined, minimal API, since `IBaseRepo` has none) and set `IsDeleted = false` instead of inserting; or
  2. add a minimal hard-delete (new `IBaseRepo` method or a narrow DAL helper) and call it for the profile row, stating the layer, name and the unit-test/DI impact; or
  3. change the FK to `ClientCascade`/`Cascade` with the snapshot (and a migration if `MigrationChainTests` or pending-model checks require it), lifting the "no migration/snapshot" constraint explicitly (Constraints + Files list + Definition of Done, "five files" count).
  Whichever is chosen, say also whether the single edit's `= null` is left alone (OUT OF SCOPE) or corrected, and drop the "nulling deletes the row" claim and the "no `IsDeleted` text remains" Verify check if option 1 is chosen. Lower Confidence to MEDIUM until the SQLite test has shown it.

## MEDIUM
- Plan item 1 (`??=` on an existing second-hand profile) also drops the old `IsDeleted = false` revive for a profile loaded through the include; harmless (filter hides soft-deleted rows), but under option 1 above that branch becomes the point of the fix.
- `ProductsDataServiceTests` ~1302 `IsSecondHand = false` is a create test, not a bulk one; the plan's conditional ("if the `IsSecondHand = false` bulk path is already covered…") resolves to "no": there is no InMemory bulk `IsSecondHand` test, so say "skip" outright.
- Test step (c)/(d) call `CreatePhoneAsync` twice with unique IMEIs; follow `Unpriced_to_sold_lifecycle...` (lines 60–110) for the required input fields, and `CreateService()` (line 5) is a private instance method (usable as described).

## LOW
- Verified as claimed: bulk loader uses `FindTrackedWithIncludesAsync(id, EditIncludes)`; `EditIncludes` has both profile names (lines 40–41); blocks at 2468–2511 with `IsDeleted = true` and two `IsDeleted = false` branches (~2474, ~2502); `UpdateGuarantee && ClearGuarantee` rejection at 2287 (plan says ~2286); `CaptureEditableState` / `hasAnyChange` / "No changes were made." path (2450, 2642) unaffected by either mechanism's null/absent semantics; no `BaseRepo`/DbContext/interceptor converts `Deleted` to soft delete (none overrides `SaveChanges`).
- Sell parts are correct: `Sell.cshtml:13` is `ModelOnly`; line 40 is the Price span (`asp-validation-for="Input.Price"`), line 41 the Date input with no span; `Sell.cshtml.cs` prefixes `ErrorField` with `Input.`; `TransactionsDataService.cs:335–338` returns exactly "The sale date cannot be in the future." with `nameof(SellInputModel.Date)`. `RecordModelTests` helpers (`TestDataHelpers.SeedShopSentinels`, `CreateProduct`, `AddCustomer`, `CreateService`) exist as used. The one-line span fix and its PageModel test are sound.

## Missing Implementation Details
- Exact mechanism (and layer/API signature) for removing the profile row, plus whether `IsDeleted`-hidden legacy rows are handled (A1 stays an assumption).
- Whether "five files" in the Global Definition of Done still holds after the mechanism is chosen (options 2/3 add files).

## Scope / format
One `## [ ] Step 1` header; the single proposed stage is simple and ordered; Risk MEDIUM / Confidence HIGH should become Confidence MEDIUM until the mechanism is fixed. Sell change and tests are in scope and well specified. The SQLite test design (`IgnoreQueryFilters()` row counts across clear → re-add, with `ChangeTracker.Clear()` between phases) would prove the bug (fail before, pass after) and is correct as written.

## Next
Planner: fold the correction into `plan.md` (one correction round), then the Actor.
