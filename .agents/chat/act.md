# Act — Step 3.1 — Headphones: Connector becomes ConnectorId (M2 starts here)

- Commit: `96d261e` (`refactor(dal): move headphone connectors into the Connectors lookup`) and `21c5623` (`test(dal): complete headphone connector and migration tests for Step 3.1`)
- Verification:
  - `Action: #804 — Success` (on `21c5623`; `#803` failed on `96d261e` before remaining test updates were committed in `21c5623`)
  - Designer splice check: `IDENTICAL`
  - `grep -rn 'HeadphoneConnector\b' src --include='*.cs' --include='*.cshtml'`: no output
- Limitations: None
- Friction noted: Step 3.1 spanned two commits because the first push omitted five test file updates that were resolved in `21c5623`.
- Problems: None
- Status: COMPLETE
