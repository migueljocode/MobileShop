# Audit — Job A — Stages 1 to 4 — Replace the CableConnector enum with a Connectors lookup table

**APPROVED** — covers `plan.md` (all 13 steps, 1.1 to 4.1) and the four stage lines in `TODO.md`. No CRITICAL or HIGH findings. This audit replaces the Stage 1 one: it extends the verdict to Stages 2 to 4 and to the user's answer 'b' (one migration for the three table conversions, one release after Stage 4).

Checked against the code at `c94ee3c` and the scratch proofs (nothing here ran through `dotnet`; CI evidence starts with Step 1.1):
- Shape: 13 `## [ ] Step N — title` headings in order, each with every field of the planner template in order, plus the Reviewer Briefing, the Shared reference and the Global Definition of Done. The Stage 1 file lists add up to the 25 files its validation expects (8 + 6 + 11).
- Coverage: a script compared the 25 files that still name a legacy connector member (the 22 that name `CableConnector`, plus `InvoiceProfileExtensions.cs`, `ProductSpecExtensions.cs` and `Details.cshtml`) with the steps' file lists; none is missing. The only sample data with connectors is the two cables in `sample-data.json` (Step 3.3 edits it). Every reader of `PowerBankPort.Connector` is in Step 3.2; the invoice code reads only headphone and cable connectors (Steps 3.1 and 3.3).
- Test lines: the lines the steps cite in `ProductsDataServiceTests`, `EditModelTests`, `CreateAccessoryModelTests`, `TransactionsDataServiceTests`, `ProductSpecExtensionsTests` and `MigrationChainTests` match the code. `CreateAccessoryModelTests` and `EditModelTests` assert on entity connectors, so they sit in Steps 3.1 to 3.3; the earlier design document left them out, which would have broken the build.
- Migration: the SQL in the Shared reference (guards, backfills, Down) is the SQL of the scratch proof (`post_update_proof.py`, 65 of 65 checks on SQLite 3.53.1), whitespace aside. The merged order (all guards first, then the flips) is new and is covered only by the CI tests of Steps 3.1 to 3.4 (see the MEDIUM notes).
- Answer 'b': two new migrations only. M2 is grown by Steps 3.1 to 3.3, each regenerating its Designer with the splice recipe; Step 3.4, Stage 4 and the Global Definition of Done check that exactly four migration files were added; nothing ships before Stage 4.

Notes (MEDIUM/LOW, no change required):
- MEDIUM: Steps 3.1 to 3.3 rely on EF behaviour that cannot be run here (hand-written migration, hand-edited snapshot, Designer from the splice recipe, SQLite table rebuilds). The IDENTICAL line, the whole-row tests and CI are the gates; the user's rehearsal on a copy is the last one.
- MEDIUM: M2 is incomplete until Step 3.3, so a database migrated with an intermediate commit has only some tables converted. Nothing ships before Stage 4: no `mobileshop update`, no `Migrate()` on a long-lived database before then.
- MEDIUM: a form opened before the release and posted after it sends old enum values that are read as Ids (0 is rejected, 1 to 8 shift by one connector). The design document lists it under Risks; the mitigation is procedural (staff reload open pages), no code handles it.
- MEDIUM: Step 1.2 makes both test bases insert rows. `ProductsDataServiceTests.cs` documents a first-model-build race in the InMemory provider (lines 7 to 14); if it shows up as an intermittent CI failure the plan tells the Actor to report it, not to add retries.
- LOW: Step 1.1 test (c) migrates to M1 explicitly instead of `Database.Migrate()`, so it keeps its meaning once M2 exists.
- LOW: between Stage 2 and each Stage 3 step the dropdowns show the friendlier names while detail pages and invoices still print enum names.
- LOW: the plan carries three small C# snippets (`Connector`, `ConnectorTestData`, `LegacyConnector`) and the verified migration SQL. `planner.md` allows only tiny snippets that pin an interface; these stay because each is short and later steps and tests depend on them, and because the SQL is the part CI cannot prove alone. A Reviewer reading the rule strictly may trim them.
- Role note: the same session wrote the plan and this audit, at the user's request. An independent `review` pass is still possible before the Actor starts.

Next: the Actor, Step 1.1 of `plan.md`.
