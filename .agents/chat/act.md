# Act — Step 3.3 — Cables: Connector1 and Connector2 become keys (M2 completed)

- Commit: `c6c2c67` (`refactor(dal): move cable connectors into the Connectors lookup`)
- Verification:
  - `Action: #806 — Success`
  - Designer splice check: `IDENTICAL`
  - `grep -rln 'LegacyConnector.TryFromId\|LegacyConnector.ToId' src --include=*.cs --include=*.cshtml`:
    - `src/MobileShop.Tests/Models/Enums/LegacyConnectorTests.cs`
- Limitations: None
- Friction noted: None
- Problems: None
- Status: COMPLETE
