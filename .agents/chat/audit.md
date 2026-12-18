# Audit — full implementation review of plan.md (Steps 1–8, `aa48095..98c3e15`)

**FAIL — Step 5.** One HIGH finding. The Actor can fix it directly; no replanning is needed. Static review only: no `dotnet` was run, so CI is the only build/test evidence.

## Findings

### HIGH — Step 5: bulk clear soft-deletes guarantee and second-hand rows, so re-adding fails
- **Location:** `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs`, `BulkUpdateProductsAsync`, lines ~2470–2511.
- **Problem:** `ClearGuarantee` and `IsSecondHand = false` set `IsDeleted = true` on the profile row. The plan says "removes `GuaranteeProfile`", and single edit hard-deletes (`product.SecondHandProfile = null`, line 1851). No `EntityState.Deleted` to soft-delete conversion exists in `src`.
- **Evidence:**
  - `ModelBuilderExtensions.cs` applies a global `!IsDeleted` query filter to every `BaseEntity`, so the include loads `null` for the soft-deleted row.
  - Setting the guarantee or second-hand status again therefore runs `GuaranteeProfile ??= new Guarantee{...}` / `SecondHandProfile = new SecondHand{...}`, inserting a second row.
  - `Guarantees.ProductId` and `SecondHands.ProductId` are plain unique indexes (`AppDbContextModelSnapshot.cs` lines 628 and 1106), so the insert should throw `DbUpdateException` (HTTP 500).
  - The `IsDeleted = false` revive branches (lines ~2474 and ~2502) are unreachable.
  - The clear test (`ProductsDataServiceTests` ~4495) only asserts `Null` through the same filter, and those tests run on InMemory, which does not enforce unique indexes.
- **Fix (Actor, one step):**
  1. In `BulkUpdateProductsAsync`, replace the two soft-deletes with `product.SecondHandProfile = null;` and `product.GuaranteeProfile = null;`.
  2. Delete the dead `IsDeleted = false` branches.
  3. Add a clear-then-re-add test (guarantee and second-hand) in `ProductsDataServiceSqliteTests` on real SQLite.
  4. Fold in the Sell date regression below, since it is a one-line Razor change.

## MEDIUM
- **Step 4 regression, future sale date shows no message.** `Sell.cshtml.cs` maps `ErrorField` to `Input.<Field>`. `RecordSellAsync` returns `nameof(SellInputModel.Date)` for a future date (`TransactionsDataService.cs:338`), but `Sell.cshtml` has no `asp-validation-for="Input.Date"` span and the summary is `ModelOnly` (line 13). Fix: add the span.
- Bulk-edit tests cover only Phone, Glass, PowerBank and Cable. Tablet, SmartWatch, Laptop, AppleId, Charger, PortableStorage, Headphone, Case and CameraLensProtector are untested, and nothing asserts Apple ID password and answers stay untouched.
- Bulk selection travels as `?ids=...` (model-binding cap 1024 items, URL length). Products are loaded one by one with ~30 includes each, and `OnPostAsync` loads them twice (`ProductsDataService.cs` ~2064 and ~2257).
- `UpdateProductAsync` (`ProductsDataService.cs:1829–1831`) sets `latestBuy.FinishedPrice = input.PaidPrice` whenever a Buy row exists, so a missing `PaidPrice` wipes it. The Edit form is safe (it disables the input only when there is no Buy), but nothing tests it.
- Reports count an unpriced Buy as cost 0, so selling it books the full sale price as profit. This matches the plan's "coalesce to 0L", but nothing in the UI flags those rows.

## LOW
- `Pages/Index.cshtml:160` still uses `.ToIrr()` (blank for null instead of "Not priced"); factor totals silently count null lines as 0.
- `EditModel` stores the service's `PaidPrice` error under the bare key `PaidPrice`, which no validation span matches (shown only in the summary), and the test locks that in. Eight Create pages (Cable, Charger, Headphone, Laptop, PortableStorage, PowerBank, SmartWatch, Tablet) have no `Input.Price` validation span (pre-existing).
- `products-bulk-select.js:93-99`: with a null `event.submitter` (older Safari), "Edit selected" also shows the delete confirm.
- `20261216185328_MakeProductAndBuyPricesNullable.Down()` turns NULL prices into 0, so unpriced rows would become free and sellable. The plan calls the migration forward-only and nothing tests `Down()`.
- Narrow tests:
  - PDF tests do not assert the "Not priced" text.
  - The legacy upgrade test does not assert pre-upgrade `notnull = 1` or that the filtered unique Barcode index survives the table rebuild.
  - Nothing covers a soft-deleted Buy being ignored or the Date/Id tiebreak.
  - The Sell-selection test covers 4 of 13 types and the profit-without-paid rejection 2 of 7 paths, although the code is correct for all.
- `GetProductsForBulkEditAsync` rejects ids `<= 0` instead of ignoring them (plan says "deduplicates positive IDs"). Direct `?ids=0` errors cleanly.

## Verified correct
- **Step 1:** `long?` entities and view models; check constraints keep their names and allow `IS NULL`; Designer matches snapshot; migration is ordered after `20261130100000`; `MigrationChainTests` lists it last; `ReportsDataService` coalesces in memory (no EF translation risk); PDF invoice and factor null branches exist.
- **Step 2:**
  - All 13 inputs are `long?`; all 7 purchase paths use `TryResolvePurchasePrices` with the plan's semantics.
  - `UpdateProductAsync` writes `product.Price` directly and picks the latest non-deleted Buy (Date desc, Id desc).
  - `GetSelectableProductsAsync(Sell)` filters `Price != null` for all 13 types.
  - `RecordSellAsync` guards use the exact messages and `ErrorField` names.
- **Steps 3–4:** the pricing JS never overwrites the other price in separate mode; `site.js` and `controls.css` scoping; Edit, Details and Create pages (all 13 optional-price); Sell price is `[Required]` and `required`; `"0"` autofills.
- **Steps 5–6:** all validation completes before any mutation, with a single `SaveChangesAsync` and the "No changes were made." path; mixed types, cross-model part numbers and unique fields handled; Apple ID password stays plaintext; all 13 types handled; `RedirectToPage` with encoded values (no open redirect); button, hint and JS enabling match the plan.
- **Step 7:** the lifecycle tests run on real temp SQLite and cover all six listed points; the upgrade fixture is a real pre-nullable DB (`AddCameraLensProtectors`); `-wal`/`-shm` cleanup is in `Dispose`; no vacuous asserts.
- **Step 8 and project rules:**
  - `src/MobileShop.Api` untouched (only the two `NotImplementedException` stubs in `ApiProductsDataService`).
  - `sample-data.json` untouched.
  - No redundant `using`s in changed production files.
  - No tracked `.db`/`.patch`/bin/obj.
  - All 24 commits use Conventional Commits.
  - Every step heading is struck and `TODO.md` is fully ticked.
  - `graph.json` `built_at_commit` is `a534abd`, with no `src` changes after it.

## CI evidence
Taken from the public Actions page and matched to commits by title, not by `head_sha` through the API.
- Step 1 (`4addf81`): `Action: #841 — Success`
- Step 2 (`c3326a8`): `Action: #842 — Success`
- Step 3 (`3136565`): `Action: #843 — Success`
- Steps 4–7 (`6a2270b`, `b1bacbc`, `9b9630c`, `d103d3d`): `Action: unavailable`. These commits have no run of their own; `#844` (Stage 2 sign-off) and `#845` (Stage 3 sign-off) were Cancelled.
- Step 8 (`8f5d768`): `Action: #846 — Success` (762 passed per `act.md`, not independently confirmed). It covers the cumulative tree; `98c3e15` is docs-only.

## Next
Planner: `reopen` for a one-step fix plan (HIGH above plus the Sell date span), then Actor, then Job B. Stage sign-offs for Stages 3 and 4 are premature until it passes.
