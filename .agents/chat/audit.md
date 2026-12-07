# Audit — Job A (re-review): Camera Lens Protector + Products bulk delete plan (Stages 1–4)

**APPROVED**

Reviewed `.agents/chat/plan.md` @ `1640a40` (Revision 1: Job A corrections; Revision 2: the user's sold-product decision) against `main`. `src/` and `.github/` are unchanged since `94225f2`; only `.agents/` documentation moved. The previous verdict was `APPROVED WITH CORRECTIONS` (HIGH-1, HIGH-2); both are resolved and Revision 2 adds no CRITICAL/HIGH finding.

CI evidence: `Action: unavailable` — plan review, nothing was run, and the review sandbox has no .NET SDK and cannot read GitHub Actions runs. Every claim below comes from reading the code and, for EF's behavior, the EF Core docs ([Global Query Filters](https://learn.microsoft.com/en-us/ef/core/querying/filters)).

## Previous HIGH findings — resolved
- **HIGH-1** (Step 1.1 broke `Update_from_the_last_release_keeps_every_connector`): Step 1.1 now has Change 10 and lists the test. The two new tables go into `excluded`, both are asserted to exist and be empty, and the applied-migration asserts become `applied[^3]` / `[^2]` / `[^1]` = M1 / M2 / M3, which matches the test's `CaptureAllTables` comparison and its `applied[^n]` asserts.
- **HIGH-2** (wrong production baseline): the baseline is `v0.2.2` / `20261121100000_AddHeadphones` in *How to read*, Step 1.1, Step 1.2 and the Global DoD. Step 1.2 is one test in `MigrationChainTests.cs` (`AddCameraLensProtectors_enforces_the_filtered_unique_index_and_down_drops_both_tables`); the `DatabaseMigratorTests` duplicate is gone.

## Revision 2 — sold-product warning (A2 resolved: warn, don't block)
The user's decision is implemented as one shared text (`ProductRemovalMessages.SoldWarning`), an inline hint plus a stronger confirmation in the bulk list, the same text on the single Remove of `Products/Details`, no guard in `SoftDeleteProductsAsync`. Checked against the code:
- **Consequences are real.** Soft delete is a global filter (`ModelBuilderExtensions.ApplySoftDeleteForEntities`, called at `AppDbContext.cs` L52). `Transaction.ProductId` is a non-nullable `int` with `ProductNavigation = null!` (required), so every query through it inner-joins the filtered `Products` and drops the product's transactions: `TransactionsDataService.GetListAsync`, `GetDetailsAsync`, both factor PDFs (`Transactions/Details` answers `NotFound`), `HomeDataService.GetRecentTransactionsAsync`, `ReportsDataService.GetProfitLossRowsAsync` / `GetProfitLossTrendAsync`. `GetProfitLossTotalAsync` is the sum of those rows, so the total and the employee shares change. The people detail pages list products from the filtered `Products` table. There is no restore path (no `IsDeleted = false` in production code). Every claim in the warning text holds.
- **Known inconsistency is documented, not hidden:** the people lists count `Transactions.Count(... && !t.IsDeleted)` (`PeopleDataService` L22, L43) and keep counting the hidden sale; `GetEarliestTransactionDateAsync` still sees its date. Both are in A2 and deliberately left out of the warning.
- **Step 4.1 tests prove the text in CI.** Helpers and signatures match the repo (`AddTransaction(product, sellerId, customerId, direction, date, price)`, `GetProfitLossRowsAsync(null, null)`, `GetTransactionFactorPdfAsync` returns `byte[]?`, `GetCustomerDetailsAsync` / `GetSellerDetailsAsync`, `TestDataHelpers.SeedShopSentinels`); the numbers add up (one row per product, profit = sold − bought, 250 + 300 = 550 before, 250 after). If one fails, the plan says to stop and correct the text, never to weaken the test.
- **Step 4.2 anchors exist as quoted:** `Details.cshtml` L26 `onsubmit="return confirm('Remove this product?');"` and the L53 chip comparison `OwnerLabel == "Not sold"` (same rule as the row flag `IsSold`); `Index.cshtml` shares the `MobileShop.Web.Pages.Products` namespace with the new constant. `surfaces.css` styles `.alert` itself but has no warning variant, and the plan adds `.alert-warning { border-color: var(--warn); }` in the right block; Bootstrap's `[hidden]` rule keeps the hint hidden until the script shows it.

## Findings
No CRITICAL or HIGH findings.

## Missing Implementation Details
None.

## MEDIUM (notes, non-blocking)
- The warning text is proven by code reading and the EF docs until Step 4.1 runs in CI; the plan already routes a failing consequence test back to the Planner/user.
- The effect is not limited to sold products: a removed product that was bought into stock loses its `Buy` transaction from the same views (A2 records it). The user asked for the hint on sold products only, so unsold removals keep the plain confirmation.

## LOW (notes)
- The warning is advisory and client-side (hint + `confirm`); a hand-made POST still deletes, like today's single delete.
- Razor and JS have no automated tests in this repo, so Job B must read `Index.cshtml`, `products-bulk-select.js` and `Details.cshtml` against Step 4.2 changes 2, 3 and 6 (the plan says so).
- Covering the single Remove on `Details` is a labeled reading of "delete sold product"; Step 4.2 change 6 drops out cleanly if the user wants the bulk list only.
- The user explicitly asked for the plan update, this audit and the `stage.patch` removal to be committed and pushed (2026-12-04, "Use PAT if needed"). That overrides AGENTS.md "Reviewer never pushes" for this pass only.

## Verified (no change needed)
- Paths: 79 file paths named in the plan; the 13 that do not exist yet are files the plan creates. Symbols: 296 symbol-like tokens; the 72 not found in the repo are all new names the plan introduces (types, migration, tests, locals), none is a wrong reference to existing code.
- Coverage, migration design (additive, `NoAction` FKs, filtered unique index, Designer `splice`), service/UI wiring, graph cadence (A4) and the stage order (schema → services → web → bulk delete) are unchanged from the earlier review and still sound.

Next: Actor — Step 1.1 (`.agents/chat/plan.md`).
