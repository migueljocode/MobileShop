# Act — Step 2.3 — Power-bank create form takes connector Ids per port

- Commit: `9010dcc` (`refactor(web): create power banks with connector Ids`)
- Verification:
  - `Action: #800 — Success`
  - `grep -n 'CableConnector' src/MobileShop.Models/ViewModels/Web/BindModels/CreatePowerBankInputModel.cs` -> empty
- Limitations: None
- Friction noted: None
- Problems: None
- Status: COMPLETE
