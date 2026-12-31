# Review — plan.md, Stages 1-12 (commit `e07ece4`)

The bug audit that was in this file (MS-001 to MS-059) is at `git show 51ceb5b:.agents/chat/audit.md`.

## Findings

### HIGH 1 — Step 32 would empty the list filters for ten product types
- **Location:** Step 32; `ProductsDataService.GetInventoryRowsAsync` (line 496), typed rows ~569-587.
- **Problem:** the step says to add `ManufacturerId`/`ModelId`. Both already exist on `ProductListItemViewModel`, and only the phone, Apple ID and generic projections set them. Filtering by id would hide every tablet, watch, laptop, cable, charger, power bank, drive, headphone, case and lens protector.
- **Evidence:** the typed `AddRange` projections set neither id.
- **Fix:** set both ids in every projection, then filter by id. Test filtering a tablet by manufacturer and model.

### HIGH 2 — Step 7 can pass CI while breaking the owner's rule
- **Location:** Step 7; `DistributionCalculator.Calculate`.
- **Problem:** the calculator starts with `employees.Where(e => e.IsActive)`, and the step never says to drop that pre-filter ("keep the active-total checks"). No listed test has an employee who is inactive now but worked on the sale date.
- **Evidence:** MS-055 requires exactly those people to get their share.
- **Fix:** use `IsActive` only for the active-total check; add that test.

### HIGH 3 — Steps 7 and 30 cannot pass CI within their listed files
- **Location:** Steps 7 and 30.
- **Problem:** changed signatures break tests that are not listed, so the Actor must edit unlisted files or stop.
- **Evidence:** `ProfitLossTests.cs` mocks `GetDistributionRowsAsync(long)` (lines 18, 546); `PeopleDataService` is built in `CustomersModelTests`, `DetailsAndCreateModelTests` and `SellersModelTests`.
- **Fix:** add those files to the two steps.

### MEDIUM
- Step 19: the existing check rejects a part number of another model before it can be cleared. When the model changes, drop the posted part number instead. Also name how to list a category's models (loop the manufacturers with `GetModelsAsync`).
- Step 20: `IncludeProductGraph` does not load `PowerBankProfile.Ports`, so adding ports to `ToSpecKey` would do nothing.
- Step 31: the Sell picker has its own matcher (`TransactionsDataService.SearchSelectableProductsAsync`) that stays unnormalised. Converting every text input would also rewrite Apple ID passwords and security answers, which are text inputs.
- Step 47: `DistributionRow` is declared in `DistributionCalculator.cs`, so moving the namespace also touches `IReportsDataService`, `ReportsDataService`, `ApiReportsDataService`, `ProfitLoss.cshtml.cs` and two test files. List them.
- Step 48: `ValidateCredentialsAsync` returns `bool`, so "use the username returned by validation" is impossible. Return `Task<string?>` and list the interface, service, API stub, Login page and `AccountDataServiceTests`.

### LOW
- Step 11: there is no explicit `ProductId` index today; say "add", not "keep".
- Step 22: print Instagram as "@" plus the value without a leading "@"; a profile may already have one.
- Steps 28-29: add the new view-model fields as `init` properties (both are positional records).
- Step 35: the national-ID rule also applies on edit, so old records that don't match must be corrected on their next edit.
- Step 36: the pre-rollback backup must not replace `INST_LAST_BACKUP`.
- Step 44: put the deleted count in `ServiceResult.Message`; don't change the signature.
- Header: state that buying back a sold phone (MS-040) is not planned.

## Missing Implementation Details
Only those named above (Steps 7, 19, 30, 47, 48).

## Status
`APPROVED WITH CORRECTIONS`
