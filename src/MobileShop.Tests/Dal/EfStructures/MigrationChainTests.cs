namespace MobileShop.Tests.Dal.EfStructures;

public class MigrationChainTests : IDisposable
{
    private readonly string _databaseFile =
        Path.Combine(Path.GetTempPath(), $"mobileshop-migration-chain-{Guid.NewGuid():N}.db");

    private readonly AppDbContext _context;

    public MigrationChainTests()
    {
        var connectionString = $"Data Source={_databaseFile};Pooling=False";
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connectionString)
            .Options;

        _context = new AppDbContext(options);
    }

    [Fact]
    public void Migrations_are_discovered_in_order()
    {
        var migrations = _context.GetService<IMigrationsAssembly>().Migrations.Keys.ToArray();

        Assert.Equal(
            new[]
            {
                "20260912135945_Initial",
                "20260914132708_AddPhoneColor",
                "20260920163656_NormalizeCatalog",
                "20260923232224_AddEmployeeEntity",
                "20261001161450_AddPartNumber",
                "20261002060000_UseIntegerRialMoney",
                "20261004090000_WidenMoneyToLong",
                "20261006215821_AddPowerBankPortsAndPhoneSimSupport",
                "20261008023227_AddCpuGpuLookups",
                "20261104100000_AddAppleIdSecurityAnswers",
                "20261107120000_SeedZoneMobileShopParty",
                "20261119153500_AddShopProfile",
                "20261121100000_AddHeadphones",
                "20261122100000_CreateConnectorsTable"
            },
            migrations);
    }

    [Fact]
    public void Snapshot_matches_the_current_model()
    {
        var migrationsAssembly = _context.GetService<IMigrationsAssembly>();
        var snapshot = migrationsAssembly.ModelSnapshot;
        Assert.NotNull(snapshot);

        var runtimeInitializer = _context.GetService<IModelRuntimeInitializer>();
        var snapshotModel = runtimeInitializer.Initialize(snapshot!.Model, designTime: true);
        var snapshotRelationalModel = snapshotModel.GetRelationalModel();

        var currentRelationalModel =
            _context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

        var differ = _context.GetService<IMigrationsModelDiffer>();
        Assert.False(differ.HasDifferences(snapshotRelationalModel, currentRelationalModel));
    }

    [Fact]
    public void Chain_applies_to_an_empty_database()
    {
        _context.Database.Migrate();

        Assert.Empty(_context.Database.GetPendingMigrations());

        var migrationHistoryCount = _context.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM \"__EFMigrationsHistory\"")
            .Single();

        Assert.Equal(_context.GetService<IMigrationsAssembly>().Migrations.Count, migrationHistoryCount);

        Assert.Equal(
            "INTEGER",
            _context.Database
                .SqlQueryRaw<string>(
                    "SELECT type AS Value FROM pragma_table_info('Products') WHERE name = 'Price'")
                .Single());

        Assert.Equal(
            "INTEGER",
            _context.Database
                .SqlQueryRaw<string>(
                    "SELECT type AS Value FROM pragma_table_info('Transactions') WHERE name = 'FinishedPrice'")
                .Single());

        var constraints = _context.Database
            .SqlQueryRaw<string>(
                "SELECT sql AS Value FROM sqlite_master WHERE type = 'table' AND name IN ('Products', 'Transactions')")
            .ToList();

        Assert.Contains(constraints, sql => sql.Contains("CK_Products_Price_NonNegative", StringComparison.Ordinal));
        Assert.Contains(constraints, sql => sql.Contains("CK_Transactions_FinishedPrice_NonNegative", StringComparison.Ordinal));

        var connectors = _context.Database
            .SqlQueryRaw<ConnectorRow>("SELECT Id, Name FROM \"Connectors\" ORDER BY Id")
            .AsEnumerable()
            .Select(row => (row.Id, row.Name))
            .ToList();
        Assert.Equal(ConnectorTestData.All, connectors);

        var connectorIndexSql = _context.Database
            .SqlQueryRaw<string>(
                "SELECT sql AS Value FROM sqlite_master WHERE type = 'index' AND name = 'IX_Connectors_Name'")
            .Single();
        Assert.Contains("UNIQUE", connectorIndexSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IsDeleted = 0", connectorIndexSql, StringComparison.Ordinal);
    }

    [Fact]
    public void Cpu_and_gpu_names_are_preserved_when_laptop_catalog_is_migrated()
    {
        _context.GetService<IMigrator>().Migrate("20261006215821_AddPowerBankPortsAndPhoneSimSupport");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'Test', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Laptop', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Test Laptop', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES (1, 100, 1, 'laptop001', 0);
            INSERT INTO Laptops (Id, Cpu, Gpu, DisplaySize, Notes, ProductId, IsDeleted)
                VALUES (1, 'Core i7', 'RTX 4070', 16, NULL, 1, 0);
            """);

        _context.Database.Migrate();

        var laptop = _context.Laptops
            .Include(item => item.CpuNavigation)
            .Include(item => item.GpuNavigation)
            .Single();
        Assert.Equal("Core i7", laptop.CpuNavigation.Name);
        Assert.Equal("RTX 4070", laptop.GpuNavigation!.Name);
    }

    [Fact]
    public void Headphone_migration_keeps_existing_rows()
    {
        _context.GetService<IMigrator>().Migrate("20261119153500_AddShopProfile");

        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'TestMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Cable', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Test Cable', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES (1, 250000, 1, 'cable001', 0);
            INSERT INTO Cables (Id, ProductId, Connector1, Connector2, Length, Notes, IsDeleted)
                VALUES (1, 1, 0, 2, 1.5, 'Braided', 0);
            """);

        _context.Database.Migrate();

        var cable = _context.Cables
            .Include(item => item.ProductNavigation)
                .ThenInclude(product => product.ModelNavigation)
                    .ThenInclude(model => model.ManufacturerNavigation)
            .Include(item => item.ProductNavigation)
                .ThenInclude(product => product.ModelNavigation)
                    .ThenInclude(model => model.CategoryNavigation)
            .Single();

        Assert.Equal(CableConnector.UsbC, cable.Connector1);
        Assert.Equal(CableConnector.Lightning, cable.Connector2);
        Assert.Equal(1.5m, cable.Length);
        Assert.Equal("Braided", cable.Notes);
        Assert.Equal(250000L, cable.ProductNavigation.Price);
        Assert.Equal("cable001", cable.ProductNavigation.Barcode);
        Assert.Equal("Test Cable", cable.ProductNavigation.ModelNavigation.Name);
        Assert.Equal("TestMaker", cable.ProductNavigation.ModelNavigation.ManufacturerNavigation.Name);
        Assert.Equal("Cable", cable.ProductNavigation.ModelNavigation.CategoryNavigation.Name);

        Assert.Empty(_context.Headphones.ToList());
        var applied = _context.Database.GetAppliedMigrations();
        Assert.Contains("20261121100000_AddHeadphones", applied);
    }

    [Fact]
    public void Connectors_migration_leaves_stored_data_alone()
    {
        _context.GetService<IMigrator>().Migrate("20261121100000_AddHeadphones");

        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'TestMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Cable', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Test Cable', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES (1, 250000, 1, 'cable001', 0);
            INSERT INTO Cables (Id, ProductId, Connector1, Connector2, Length, Notes, IsDeleted)
                VALUES (1, 1, 0, 2, 1.5, 'Braided', 0);
            """);

        _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable");

        var cableConnectors = _context.Database
            .SqlQueryRaw<LegacyCableRow>("SELECT Connector1, Connector2 FROM \"Cables\"")
            .Single();
        Assert.Equal(0, cableConnectors.Connector1);
        Assert.Equal(2, cableConnectors.Connector2);
        Assert.Equal(1, _context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM \"Products\"").Single());
        Assert.Equal(1, _context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM \"Cables\"").Single());

        var connectors = _context.Database
            .SqlQueryRaw<ConnectorRow>("SELECT Id, Name FROM \"Connectors\" ORDER BY Id")
            .AsEnumerable()
            .Select(row => (row.Id, row.Name))
            .ToList();
        Assert.Equal(ConnectorTestData.All, connectors);

        _context.GetService<IMigrator>().Migrate("20261121100000_AddHeadphones");

        var tableCount = _context.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = 'Connectors'")
            .Single();
        Assert.Equal(0, tableCount);

        var restoredCableConnectors = _context.Database
            .SqlQueryRaw<LegacyCableRow>("SELECT Connector1, Connector2 FROM \"Cables\"")
            .Single();
        Assert.Equal(0, restoredCableConnectors.Connector1);
        Assert.Equal(2, restoredCableConnectors.Connector2);
    }

    private sealed class ConnectorRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class LegacyCableRow
    {
        public int Connector1 { get; set; }
        public int Connector2 { get; set; }
    }

    public void Dispose()
    {
        _context.Dispose();

        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            var file = _databaseFile + suffix;
            if (!File.Exists(file))
            {
                continue;
            }

            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
                // Best-effort cleanup only.
            }
        }

        GC.SuppressFinalize(this);
    }
}
