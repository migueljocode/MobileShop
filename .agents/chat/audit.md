# Audit — Job A — Stage 1 — Add the Connectors lookup table, seeded and readable

**APPROVED** — covers `plan.md` (Steps 1 to 3) and the four stage lines now in `TODO.md`. No CRITICAL or HIGH findings.

Checked against the code at `c94ee3c` (nothing was run; CI evidence starts with Step 1):
- Every file, symbol and line number the plan cites exists as described: the `Gpus` DbSet, the snapshot's Color, Cpu and Manufacturer blocks (the Manufacturer block is exactly Id, IsDeleted, Name, TimeStamp, so it is a valid template), the `Cpus` CreateTable and the `IX_Manufacturers_Name` index in the old migrations, the sample-data seed sites, the three data-service files, and the eight hand-built `ProductsDataService` test sites, each followed by the logger argument.
- `IProductsDataService` has exactly two implementers (Dal and Api); `IBaseRepo<>` is an open generic, so no DI change. `IndexModelTests` mocks the interface with Moq and needs no change.
- Development databases use `EnsureCreated` + `SeedIfEmpty`, so the `connectors` array in `sample-data.json` (Step 2) is required; `DropAndCreateDatabase` uses `Migrate()`, so M1's seed fills the table first and `ProcessInsert` skips it.
- `DatabaseMigrator` compares schemas only for databases with no migration history. A database with history takes the pending-migration path (verified backup, then `Migrate()`), so the new table needs no installer change.
- The four stages are simple, in dependency order, and nothing is missing.

Notes (MEDIUM/LOW, no change required):
- MEDIUM: Step 1 relies on EF behaviour that cannot be run here (hand-written migration, hand-edited snapshot, Designer from the splice recipe). The recipe's IDENTICAL line and CI are the gates.
- MEDIUM: Step 2 makes both test bases insert rows. `ProductsDataServiceTests.cs` documents a first-model-build race in the InMemory provider; if it shows up as an intermittent CI failure the plan tells the Actor to report it, not to add retries.
- MEDIUM: 'One migration one release' is unconfirmed (see the Reviewer Briefing in `plan.md`). Stage 1 is identical under every reading; confirm with the user before Stage 3 is planned.
- LOW: after Stage 2 the dropdowns show the friendlier names while detail pages and invoices still print enum names until Stage 3 converts each table (listed under Risks in the design doc).
- Role note: the same session wrote the plan and this audit, at the user's request. An independent `review` pass is still possible before the Actor starts.

Next: the Actor, Step 1 of `plan.md`.
