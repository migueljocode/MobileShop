# Act — Step 4.1 — Delete the enum, the helper and its test; update the ERD

- Commit: `f8ba756` (`refactor(models): remove the CableConnector enum and its helper`)
- Verification:
  - `Action: #809 — Success`
  - Stage 4 validation (b) `grep -rnE 'CableConnector|LegacyConnector' src docs`: (no output)
  - Stage 4 validation (c) `git diff --name-only --diff-filter=A c94ee3c..HEAD -- src/MobileShop.Dal/Migrations`:
    - `src/MobileShop.Dal/Migrations/20261122100000_CreateConnectorsTable.Designer.cs`
    - `src/MobileShop.Dal/Migrations/20261122100000_CreateConnectorsTable.cs`
    - `src/MobileShop.Dal/Migrations/20261123100000_MoveConnectorsToLookupTable.Designer.cs`
    - `src/MobileShop.Dal/Migrations/20261123100000_MoveConnectorsToLookupTable.cs`
  - Stage 4 validation (d) `git diff --name-only c94ee3c..HEAD -- src/MobileShop.Api src/MobileShop.Scripts .github`: (no output)
- Limitations: `graphify` CLI (`graphify update .`) and `pip3` are not installed in this execution container, so `graphify-out/graph.json` was left untouched rather than fabricated.
- Friction noted: None
- Problems: None
- Status: COMPLETE
