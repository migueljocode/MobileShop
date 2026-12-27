# Plan — Stage 1 — Wrong item, wrong price and accidental submits (MS-046, MS-050, MS-027)

## Requirements, Constraints & Assumptions
- **Source:** `audit.md` MS-046 (HIGH), MS-050 (HIGH), MS-027 (MEDIUM). The owner asked (2026-12-27) for the whole audit to be planned in stages; this file details Stage 1 only.
- **Functional:**
  1. "Details" in the Second-hand list opens the item that was clicked.
  2. On Edit and Bulk Edit, a profit amount or percent never changes Finished price unless Paid price has a value.
  3. Enter submits a form only from its fields. Links, buttons and dropdowns keep their own Enter action, Enter in a create-customer/seller dialog creates that person, and Enter with open search results never submits.
- **Constraints:** no entity, migration or server-side price/sale logic change; Create pages keep their profit rules (they mirror the server); no new packages or JS test tooling; no CSS change; `src/MobileShop.Api` and `sample-data.json` untouched.
- **Verified in code (planner inspected):**
  - `SecondHand.cshtml:41` passes `product.EntityId`. Phone details load with `phone.ProductId == id` (`ProductsDataService.GetDetailsAsync`); `Products/Index` already links with `ProductId`. Tablet, watch and laptop rows have equal ids; phone rows do not.
  - `create-product-pricing.js`: in separate mode, `updateFromAmount()` (line 88) writes `Math.max(0, (isNaN(price) ? 0 : price) + amount)` (line 97) and fires `change`, which `BulkEdit.cshtml` turns into "Apply finished price" (~208-226). `updateFromPercent()` already leaves Finished price alone without a paid price.
  - `BulkEdit.cshtml` renders an empty Paid price when values differ (`BulkContext.PaidPrice.IsMixed`) and a disabled one when a product has no purchase (`!AllHaveBuyTransaction`). This form and `Edit.cshtml` have `data-separate-pricing`; both load the script with `asp-append-version`.
  - `site.js:275-311` (global `keydown`) clicks the form's first submit button on every Enter except textarea, contenteditable, date fields and `.modal`. It ignores `defaultPrevented`, so the combobox control (a `button`, `combobox.js:191`) and links submit the form. `Logout.cshtml` has its Cancel link inside the form.
  - `site.js` `wireComboboxKeys` (line 37) handles Enter only when an option is highlighted (115-122), so otherwise the form submits. `person-picker.js` and `product-picker.js` use it.
  - `_PersonPicker.cshtml` renders the create dialog (`[data-person-modal]`, `[data-person-save]`) inside the Sell and create-product forms, so Enter in its inputs submits the outer form. `_Layout.cshtml` loads `person-picker.js`.
- **Assumption (A1):** nothing relies on Enter on a link or button submitting a form. Not proven by test (there are no JS tests); Step 3's manual checks cover the main pages.

## Roadmap notes (for planning later stages)
The stages are in `TODO.md`, added at the owner's request.
- **Stage 2:** owner: profit = sell − buy, counted in the sale's period; unsold stock shows no loss. Owner: a past period's split includes only people employed then (needs an employee leaving date and a migration). Use Jalali periods with the Saturday week start (`JalaliDateExtensions.StartOfJalaliWeek`).
- **Stage 3:** owner: sales are reversible, for returns and for mistakes. Decide new `Transaction` fields vs reversal rows; reports must honour them, the product becomes sellable again, and the MS-001 unique index covers active sales only.
- **Stage 4:** removal frees the IMEI/email; removed customers and sellers keep their history; IMEI2 unique; model uniqueness includes the category (migration).
- **Stage 5:** model change in single edit; clearable optional fields; duplicate barcode/IMEI as field errors; guarantee visible; bulk guarantee applies only filled fields.
- **Stage 6:** owner: one note per whole factor. Confirm before planning: typed when downloading the factor and not stored (assumption). Also the sale date per line, IMEIs, guarantee, shop-profile fields, wording by direction, separate totals; remove the unused invoice path.
- **Stage 7:** check the customer and reject the shop as buyer; picker label; redirect after sale; whitelist `direction`; factor `take` window; purchase date; no sale before purchase.
- **Stages 8-11:** as titled, from `audit.md`. Stage 11 also renames the "Rial" money names to Toman and updates the money line in `project.md` (MS-003).
- **Not planned:** MS-045 (open owner question) and the buy-back part of MS-040.

## Reviewer Briefing
- **Step 2 (MEDIUM risk):** changes when the script writes Finished price on Edit and Bulk Edit; confirm Create mode is untouched.
- **Step 3 (MEDIUM risk, MEDIUM confidence):** the new Enter rule applies to every form. There is no JS test runner, so it is proven by the manual checks; check that no page needs Enter on a button or link to submit.
- **Step 1 (LOW):** one attribute plus a service test. The test cannot render Razor, so check the attribute in the diff.
- The stages were added to `TODO.md` before this review (owner request); please also check their order and coverage.

## [ ] Step 1 — Open the right item from the second-hand list (MS-046)
- Files: inspect: `src/MobileShop.Web/Pages/Products/SecondHand.cshtml`, `src/MobileShop.Services/DataServices/Dal/ProductsDataService.cs` (`GetSecondHandRowsAsync`, `GetDetailsAsync` phone branch), `src/MobileShop.Tests/Services/DataServices/Dal/ProductsDataServiceTests.cs` (~385-405), `src/MobileShop.Tests/Dal/BaseClass/TestDataHelpers.cs`; modify: `SecondHand.cshtml`, `ProductsDataServiceTests.cs`; create: none; do not touch: `ProductsDataService.cs`, `Details.cshtml(.cs)`, `Products/Index.cshtml`.
- Symbols: the Details link in `SecondHand.cshtml`, `ProductListItemViewModel.ProductId`, `IProductsDataService.GetSecondHandRowsAsync`, `GetDetailsAsync(int id, string type)`.
- Current -> Desired: the link passes `EntityId` (`Phone.Id`) -> it passes `ProductId`, like `Products/Index`.
- Change: line 41: `asp-route-id="@product.EntityId"` -> `asp-route-id="@product.ProductId"`. Nothing else in the view. Commit: `fix(products): open the right item from the second-hand list`.
- Depends on: none.
- Edge cases: rows with equal ids (tablet, watch, laptop) behave as before.
- Tests: add `[Fact] GetSecondHandRowsAsync_ProductId_opens_the_same_phone_when_ids_differ` after `GetSecondHandRowsAsync_only_returns_second_hand_products`: call `TestDataHelpers.CreateProduct(Context)` once (a product with no phone, so the ids drift), create a second product, add a `SecondHand` (TestPeriodDays 3, UsedDurationDays 1) and a `Phone` (`TestDataHelpers.GenerateImei()`) for it and save. Assert the single row has `EntityId != ProductId` and `(await _service.GetDetailsAsync(row.ProductId, "phone"))!.IMEI1` equals the phone's IMEI.
- Verify: CI green with `Action: #<run_number> — Success`; the view diff is exactly one attribute.
- Done when: the link uses `ProductId` and the new test passes in CI.
- Risk: LOW
- Confidence: HIGH

## [ ] Step 2 — Never build a selling price without a paid price (MS-050)
- Files: inspect: `src/MobileShop.Web/wwwroot/js/create-product-pricing.js`, `src/MobileShop.Web/Pages/Products/BulkEdit.cshtml` (price fields, toggle script), `Edit.cshtml`; modify: `create-product-pricing.js`, `BulkEdit.cshtml`; create: none; do not touch: Create pages, input models, services, `site.js`.
- Symbols: `updateFromAmount()` (separate-pricing branch), `Model.BulkContext.AllHaveBuyTransaction`, `Model.BulkContext.PaidPrice.IsMixed`.
- Current -> Desired: in separate mode an empty paid price counts as 0, so Finished price becomes the profit -> Finished price stays as it is until there is a paid price.
- Change:
  1. `updateFromAmount()`: replace the body of the `if (isSeparateMode)` block with
     ```js
     if (isNaN(amount) || isNaN(price)) {
         percentEl.value = '';
         return;
     }
     percentEl.value = price > 0 ? (amount / price * 100).toFixed(2) : '';
     const finished = Math.max(0, price + amount);
     setFinishedDisplay(finished, true);
     return;
     ```
     The Create-mode code below it is unchanged.
  2. `BulkEdit.cshtml`, inside the Profit amount `col-md-3`, after its input group:
     ```razor
     @if (!Model.BulkContext.AllHaveBuyTransaction || Model.BulkContext.PaidPrice.IsMixed)
     {
         <span class="form-text text-muted">Profit needs one paid price. If paid prices differ, set the finished price directly.</span>
     }
     ```
  Commit: `fix(web): keep the finished price when the paid price is unknown`.
- Depends on: none.
- Edge cases: paid price 0 is a real value (finished = amount, percent blank); after one paid price is typed in bulk, profit works; clearing it afterwards keeps the last finished price; the percent path is unchanged.
- Tests: none (no JS test runner, no server change).
- Verify: CI green; manual (owner, `dotnet run --project src/MobileShop.Web`): (a) bulk edit two items bought at different prices and type 500000 in Profit amount: Finished price does not change, "Apply finished price" stays unticked, the hint shows; (b) then type 1000000 in Paid price and 500000 in Profit amount: Finished price is 1 500 000 and ticked; (c) single Edit of an unpriced item: a profit amount does not change Finished price.
- Done when: an empty paid price never changes Finished price on Edit or Bulk Edit.
- Risk: MEDIUM
- Confidence: HIGH

## [ ] Step 3 — Enter submits only from form fields (MS-027)
- Files: inspect: `src/MobileShop.Web/wwwroot/js/site.js` (`wireComboboxKeys`, global `keydown` ~275-311), `combobox.js` (~178-200), `person-picker.js`, `product-picker.js`, `Pages/Shared/_PersonPicker.cshtml`, `Pages/Account/Logout.cshtml`; modify: `site.js`, `person-picker.js`; create: none; do not touch: `combobox.js`, `product-picker.js`, `jalali-datepicker.js`, `create-glass-fits.js`, any `.cshtml`.
- Symbols: the global Enter `keydown` listener, `window.wireComboboxKeys` Enter branch, the person picker's `modal` and `saveButton`.
- Current -> Desired: Enter on a link, button or dropdown saves the form and Enter in a create-person dialog submits the outer form -> only `input` and `select` fields submit, controls keep their own action, and the dialog creates the person.
- Change:
  1. Global listener: first line `if (event.key !== 'Enter' || event.defaultPrevented) return;`. Replace the textarea and contenteditable checks with
     ```js
     if (!target.matches('input, select')) return;
     if (['button', 'submit', 'reset', 'image', 'file'].includes(target.type)) return;
     ```
     Keep the date-field, `.modal`, form, submit-button and disabled checks and the click. Update the comment: Enter submits only from form fields.
  2. `wireComboboxKeys`, Enter branch: replace `if (activeIndex < 0) return;` with
     ```js
     if (activeIndex < 0) {
         if (isOpen) event.preventDefault();
         return;
     }
     ```
  3. `person-picker.js`, after the `saveButton` click listener:
     ```js
     modal.addEventListener('keydown', function (event) {
         if (event.key !== 'Enter' || event.target.tagName !== 'INPUT') return;
         event.preventDefault();
         if (!saveButton.disabled) saveButton.click();
     });
     ```
  Commit: `fix(web): submit on Enter only from form fields`.
- Depends on: none.
- Edge cases: textareas (including dialog Notes) keep new lines; date fields and other modals behave as before; forms whose submit button is outside them (`form="..."`, Sell and create pages) still submit on Enter in a text field (browser default).
- Tests: none (no JS test runner).
- Verify: CI green; manual (owner): (a) product Edit: Enter on Cancel leaves without saving; (b) Enter on the Color dropdown opens or selects without saving; (c) Enter in a text field still saves; (d) Logout: Enter on Cancel does not log out; (e) Sell: in Create customer, Enter in First name creates or shows a dialog error, and records no sale; (f) Sell: Enter while search results are open records no sale. Then the full stage check: CI green for all stage commits, and the manual results of Steps 2 and 3 written in `act.md`.
- Done when: the six checks behave as described and CI is green.
- Risk: MEDIUM
- Confidence: MEDIUM

## Global Definition of Done
- Steps 1-3 each committed (Conventional Commits) with green CI (`Action: #<run_number> — Success`).
- Only the listed files changed, plus this file's step headings and `act.md`.
- The manual checks of Steps 2 and 3 passed, or are recorded as pending the owner in `act.md`.
- MS-046, MS-050 and MS-027 no longer reproduce; no known unresolved HIGH/CRITICAL issues.
