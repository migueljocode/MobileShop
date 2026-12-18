# Plan — Fix Step 5 bulk-clear soft-delete regression and Sell future-date message

## Proposed stages
(Fix on top of the completed Stages 1–4; goes into `TODO.md` unchecked only after the Reviewer approves this plan.)
- [ ] Stage 5 — Fix bulk clear/re-add of Guarantee and Second-hand profiles and show the Sell future-date error

## Requirements, Constraints & Assumptions
- **Source:** `audit.md` (full review of Steps 1–8, `aa48095..98c3e15`) = FAIL on Step 5, one HIGH, no replanning of earlier steps. This plan fixes only that HIGH plus the cheap MEDIUM Sell date regression the audit asks to fold in. Everything else in `audit.md` (other MEDIUM/LOW notes) is OUT OF SCOPE.
- **Functional (HIGH):** `ProductsDataService.BulkUpdateProductsAsync` must remove a Guarantee / Second-hand profile exactly as the single edit does (`UpdateProductAsync` sets `product.SecondHandProfile = null`, a real delete of the dependent row), so the profile can be set again afterwards.
- **Functional (MEDIUM):** a future sale date rejected by `TransactionsDataService.RecordSellAsync` (`ErrorField = nameof(SellInputModel.Date)`) must show its message on the Sell page next to the Date field.
- **Constraints:** no migration or snapshot change (the unique indexes on `Guarantees.ProductId` / `SecondHands.ProductId` stay); no change to `BaseRepo`, `ModelBuilderExtensions` or the global `!IsDeleted` query filter; no `EntityState.Deleted` → soft-delete conversion; `src/MobileShop.Api` and `sample-data.json` untouched; Apple ID passwords stay plaintext (not touched here); no production code outside the two files listed in the step.
- **Verified in code (planner inspected):**
  - `ProductsDataService.cs` ~2468–2510 soft-deletes (`IsDeleted = true`) the second-hand and guarantee rows, and has two `IsDeleted = false` revive branches (~2474, ~2502). The global filter hides soft-deleted rows, so the include loads `null` and re-adding runs `new SecondHand{...}` / `??= new Guarantee{...}`, inserting a second row against the unique `ProductId` index.
  - Single edit at ~1838–1852 already does `product.SecondHandProfile ??= new SecondHand{ProductId, TestPeriodDays = 30, UsedDurationDays = 0}` and `product.SecondHandProfile = null`.
  - `EditIncludes` (line 34) contains `"SecondHandProfile"` and `"GuaranteeProfile"`, and the bulk loader uses `FindTrackedWithIncludesAsync(id, EditIncludes)`, so both navigations are tracked and nulling them deletes the row.
  - The service already rejects `UpdateGuarantee && ClearGuarantee` together (~2286: "Cannot both update and clear guarantee in the same request.", `ErrorField = ClearGuarantee`). Keep it; the old plan's "ClearGuarantee wins" wording is dropped.
  - `Sell.cshtml` line 13 summary is `ModelOnly`; line 41 (`Input.Date`) has no `asp-validation-for` span; `Sell.cshtml.cs` already maps `ErrorField` to `Input.<Field>` (lines 27–31).
  - Existing InMemory clear test: `ProductsDataServiceTests` ~4495–4505 ("Clear guarantee removes GuaranteeProfile cleanly"). InMemory does not enforce unique indexes, so only the SQLite test can prove re-adding.
- **Assumption (A1):** bulk edit has not been used on real data, so no `Guarantees` / `SecondHands` rows soft-deleted by the buggy code exist outside dev databases. No cleanup migration is planned. If such rows exist, a re-add would still hit the unique index; report it, do not invent a data fix.

## Reviewer Briefing
- **Step 1 (MEDIUM risk, HIGH confidence):** a small edit to one existing method, mirroring behavior the single edit already has; the risk is only that nulling the navigation must produce a real `DELETE`, which the new SQLite test proves (InMemory cannot).
- The SQLite test must assert on `IgnoreQueryFilters()` row counts. An assertion through the filtered `Include` would pass even with the bug (this is how the existing test missed it).
- The Sell change is one Razor span plus one PageModel test; no behavior change in the service.
- A1 (no soft-deleted legacy rows) is an assumption, not verified against any production DB.

## [ ] Step 1 — Hard-delete cleared profiles in bulk edit, add re-add SQLite tests, show the Sell date error
- Files: inspect: `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs` (`BulkUpdateProductsAsync`, `UpdateProductAsync` ~1838–1852, `EditIncludes`), `src/MobileShop.Tests/Services/DataServices/Dal/ProductsDataServiceSqliteTests.cs` (`CreateService`, `Unpriced_to_sold_lifecycle...` for seeding style), `src/MobileShop.Tests/Dal/BaseClass/SqliteRepoTestBase.cs`, `src/MobileShop.Tests/Web/Pages/Transactions/RecordModelTests.cs` (existing `Sell_OnPost_*` tests for `CreateService`, `AddCustomer`, `TestDataHelpers`); modify: `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs`, `src/MobileShop.Web/Pages/Transactions/Sell.cshtml`, `src/MobileShop.Tests/Services/DataServices/Dal/ProductsDataServiceSqliteTests.cs`, `src/MobileShop.Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs`, `src/MobileShop.Tests/Web/Pages/Transactions/RecordModelTests.cs`; create: none; do not touch: migrations/snapshot, `BaseRepo.cs`, `ModelBuilderExtensions.cs`, `src/MobileShop.Api`, `sample-data.json`, any `.js`/`.css`, `TransactionsDataService.cs`, `Sell.cshtml.cs`.
- Symbols: `ProductsDataService.BulkUpdateProductsAsync` (blocks `if (isDeviceType && input.UpdateIsSecondHand)` and `if (supportsColorAndGuarantee)`), `SecondHand`, `Guarantee`, `Product.SecondHandProfile`, `Product.GuaranteeProfile`, `SellModel`, `SellInputModel.Date`, `AppDbContext.SecondHands`, `AppDbContext.Guarantees`.
- Current -> Desired:
  - Current: `IsSecondHand = false` and `ClearGuarantee` set `profile.IsDeleted = true`; the `true`/update branches try `IsDeleted = false` (unreachable because the filter hides soft-deleted rows), so re-adding inserts a second row and throws `DbUpdateException` on SQLite. Sell shows no message for a future date.
  - Desired: clearing deletes the row (like the single edit), setting again creates exactly one row, and the Sell page shows "The sale date cannot be in the future." next to the Date field.
- Change:
  1. In the second-hand block: when `input.IsSecondHand!.Value` is true, replace the whole `if/else` with `product.SecondHandProfile ??= new SecondHand { ProductId = product.Id, TestPeriodDays = 30, UsedDurationDays = 0 };` (an existing profile is left unchanged, exactly as the single edit does); `else` branch becomes `product.SecondHandProfile = null;` (no null check needed, assigning null to an absent profile is a no-op).
  2. In the guarantee block: `if (input.ClearGuarantee) product.GuaranteeProfile = null;` and in the `else if (input.UpdateGuarantee)` branch delete the `if (product.GuaranteeProfile is not null) product.GuaranteeProfile.IsDeleted = false;` lines, keeping `??= new Guarantee { ProductId = product.Id, StartDate = DateTime.Today }` and the field assignments unchanged.
  3. Leave every other line of the method unchanged, including the `UpdateGuarantee && ClearGuarantee` rejection (~2286) and the single `SaveChangesAsync` / "No changes were made." path.
  4. `Sell.cshtml` line 41: add `<span asp-validation-for="Input.Date" class="text-danger"></span>` directly after the Date `<input ... />`, same pattern as the Price span on line 40. No other markup change.
- Depends on: none.
- Edge cases / error handling:
  - Clearing a profile that does not exist: no-op, still `Succeeded` with `Changed = false`. `Changed` is computed by comparing `CaptureEditableState` snapshots (~2450 / ~2642), which read `SecondHandProfile is { IsDeleted: false }` and `GuaranteeProfile is { IsDeleted: false }`; a null navigation reads as absent, so do not alter `CaptureEditableState` or the change detection.
  - `UpdateGuarantee` on a product that already has a guarantee updates the existing row (no new row).
  - Rows already soft-deleted by the old code are out of scope (assumption A1).
  - Sell: only the display changes; the service message and `ErrorField` mapping already exist.
- Tests:
  - `ProductsDataServiceSqliteTests` (real SQLite, `SqliteRepoTestBase`, `CreateService()`): add `Bulk_clear_then_re_add_guarantee_and_second_hand_succeeds_on_sqlite`. Seed shop sentinels, one supplier, manufacturer, phone category/model, and create two phones with `CreatePhoneAsync` (unique IMEIs; follow the existing lifecycle test's seeding). Then, on the two phone product ids with `Type = "Phone"`:
    a. bulk `UpdateGuarantee = true` (+ corporation, expiry) → assert `Context.Guarantees.IgnoreQueryFilters().Count(g => ids.Contains(g.ProductId)) == 2`;
    b. bulk `ClearGuarantee = true` → assert the same count is `0` (row really deleted, not soft-deleted);
    c. bulk `UpdateGuarantee = true` again → assert `Succeeded` and the count is `2` (no `DbUpdateException`);
    d. same three-phase sequence for `UpdateIsSecondHand = true / false / true` against `Context.SecondHands.IgnoreQueryFilters()` (counts 2 → 0 → 2);
    e. call `Context.ChangeTracker.Clear()` between phases so each phase reloads from the database.
  - `ProductsDataServiceTests` (~4495–4505): after the existing clear assertions add `Assert.False(await Context.Guarantees.IgnoreQueryFilters().AnyAsync(g => g.ProductId == phoneA.ProductId || g.ProductId == phoneB.ProductId));` so the InMemory test also pins hard delete. If the `IsSecondHand = false` bulk path is already covered in this class, add the same `IgnoreQueryFilters` assertion for `Context.SecondHands`; otherwise skip (the SQLite test covers it).
  - `RecordModelTests`: add `Sell_OnPost_future_date_adds_the_error_under_Input_Date` — seed like `Sell_OnPost_records_transaction_and_reports_success_message`, post with `Date = DateTime.Today.AddDays(2)`; assert `PageResult`, `Assert.False(model.ModelState.IsValid)`, `ModelState` contains key `"Input.Date"` with the message "The sale date cannot be in the future.", and `Context.Transactions` is empty.
- Verify: CI green (`Action: #<run_number> — Success`) with build 0 warnings/errors and all tests passing. Diff checks: no `IsDeleted` text remains in `BulkUpdateProductsAsync`'s second-hand/guarantee blocks (`git diff` shows only those blocks changed in `ProductsDataService.cs`); `Sell.cshtml` diff is exactly one added line; no file outside the Files list changed; `git status` shows no `.db`/`.patch`/`bin`/`obj`.
- Done when: bulk clear removes the profile row on SQLite, re-setting succeeds with exactly one row per product, the existing bulk tests still pass, the future-date message appears under `Input.Date`, and CI is green.
- Risk: MEDIUM
- Confidence: HIGH

## Global Definition of Done
- The Step 1 fix is in one Conventional Commits commit (e.g. `fix(products): hard-delete cleared guarantee and second-hand profiles in bulk edit`), pushed by the Actor; no files other than the five in Step 1 changed (plus `graphify-out` only if the Actor's `graphify update .` changes it, committed as the project does).
- Clear-then-re-add of Guarantee and Second-hand profiles is proven on real SQLite via `IgnoreQueryFilters()` row counts.
- Sell shows the future-date error beside the Date field.
- CI green with a cited `Action: #<run_number>`; no known unresolved HIGH/CRITICAL issues. The Reviewer then runs Job B on Step 1 and signs off Stages 3 and 4 plus this stage.
