# Act — Step 1.3 — Add GetConnectorsAsync to the data service

- Commit: `3adc99b` (`feat(services): expose the connector list`)
- Verification:
  - `Action: #797 — Success`
  - Stage 1 validation (b) `git diff --stat c94ee3c..HEAD -- . ':!.agents' ':!graphify-out'`:
```
src/MobileShop.Dal/EfStructures/AppDbContext.cs    |    1 +
 .../Initialization/SampleDataInitializer.cs        |    1 +
 .../Initialization/SampleDataLoader.cs             |    2 +
 src/MobileShop.Dal/Initialization/sample-data.json |   38 +
 ...0261122100000_CreateConnectorsTable.Designer.cs | 1782 ++++++++++++++++++++
 .../20261122100000_CreateConnectorsTable.cs        |   49 +
 .../Migrations/AppDbContextModelSnapshot.cs        |   28 +
 .../Configuration/ConnectorConfiguration.cs        |   12 +
 src/MobileShop.Models/Entities/Connector.cs        |    8 +
 .../DataServices/Api/ApiProductsDataService.cs     |    3 +
 .../DataServices/Dal/ProductsDataService.cs        |    9 +
 .../Interfaces/IProductsDataService.cs             |    1 +
 .../Dal/BaseClass/ConnectorTestData.cs             |   33 +
 src/MobileShop.Tests/Dal/BaseClass/RepoTestBase.cs |    1 +
 .../Dal/BaseClass/SqliteRepoTestBase.cs            |    1 +
 .../Dal/EfStructures/MigrationChainTests.cs        |   74 +-
 .../Dal/Initialization/SampleDataSeedTests.cs      |   16 +
 .../Dal/ProductsDataServiceEditIncludesTests.cs    |    1 +
 .../DataServices/Dal/ProductsDataServiceTests.cs   |   24 +
 .../Pages/Products/CreateAccessoryModelTests.cs    |    2 +-
 .../Web/Pages/Products/CreateAppleIdModelTests.cs  |    1 +
 .../Web/Pages/Products/CreateDeviceModelTests.cs   |    2 +-
 .../Web/Pages/Products/CreateGlassModelTests.cs    |    1 +
 .../Web/Pages/Products/CreatePhoneModelTests.cs    |    1 +
 .../Web/Pages/Products/EditModelTests.cs           |    1 +
 25 files changed, 2089 insertions(+), 3 deletions(-)
```
  - Stage 1 validation (c) `git diff --stat c94ee3c..HEAD -- src/MobileShop.Web src/MobileShop.Api src/MobileShop.Models/Enums`: `(empty)`
  - Stage 1 validation (d) Step 1.1 splice recipe: `IDENTICAL`
- Limitations: None
- Friction noted: None
- Problems: None
- Status: COMPLETE
