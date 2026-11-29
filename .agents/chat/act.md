# Act — Step 1.1 — Create and seed the Connectors table (migration M1)

- Commit: `a05fc76` (`fix(tests): escape table quotes in MigrationChainTests SQL`, following `a238922` `feat(dal): add the Connectors lookup table`)
- Verification:
  - `Action: #795 — Success`
  - Splice recipe (`20261121100000_AddHeadphones` -> `20261122100000_CreateConnectorsTable`): `IDENTICAL`
- Limitations: None
- Friction noted: Initial commit `a238922` failed CI (#794) due to unescaped SQL quotes in `MigrationChainTests.cs`; fixed in `a05fc76`.
- Problems: None
- Status: COMPLETE
