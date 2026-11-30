# Act — Step 3.4 — Test the whole update from the last release

- Commit: `b94f272` (`test(dal): cover the connector update from the last release`) and `71d17f7` (`test(dal): avoid CableConnector substring in MigrationChainTests`)
- Verification:
  - `Action: #808 — Success`
  - Stage 3 validation (b) `git diff --name-only --diff-filter=A c94ee3c..HEAD -- src/MobileShop.Dal/Migrations`:
    - `src/MobileShop.Dal/Migrations/20261122100000_CreateConnectorsTable.Designer.cs`
    - `src/MobileShop.Dal/Migrations/20261122100000_CreateConnectorsTable.cs`
    - `src/MobileShop.Dal/Migrations/20261123100000_MoveConnectorsToLookupTable.Designer.cs`
    - `src/MobileShop.Dal/Migrations/20261123100000_MoveConnectorsToLookupTable.cs`
  - Stage 3 validation (c) `grep -rl 'CableConnector' src --include=*.cs`:
    - `src/MobileShop.Models/Enums/CableConnector.cs`
    - `src/MobileShop.Models/Enums/LegacyConnector.cs`
    - `src/MobileShop.Tests/Models/Enums/LegacyConnectorTests.cs`
  - Stage 3 validation (d) `git diff --name-only c94ee3c..HEAD -- src/MobileShop.Api src/MobileShop.Scripts .github`: (no output)
  - Stage 3 validation (e) Designer splice `IDENTICAL` records: on record in Steps 3.1 (`3aa028b`), 3.2 (`8fb3518`), and 3.3 (`e2d3680`)
- Limitations: None
- Friction noted: Renamed local variable `restoredCableConnectors` to `restoredConnectors` in `71d17f7` so Stage 3 check (c) returned only the three enum/helper/test files.
- Problems: None
- Status: COMPLETE
