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
                "20261122100000_CreateConnectorsTable",
                "20261123100000_MoveConnectorsToLookupTable"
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

        var headphoneForeignKeys = _context.Database
            .SqlQueryRaw<ForeignKeyRow>(
                "SELECT \"table\" AS TargetTable, \"from\" AS FromColumn, \"to\" AS ToColumn, \"on_delete\" AS OnDelete FROM pragma_foreign_key_list('Headphones')")
            .ToList();
        Assert.Contains(headphoneForeignKeys, fk =>
            fk.TargetTable == "Connectors" && fk.FromColumn == "ConnectorId" && fk.ToColumn == "Id" && fk.OnDelete == "NO ACTION");

        var headphoneIndexes = _context.Database
            .SqlQueryRaw<IndexRow>("SELECT name AS Name, \"unique\" AS IsUnique FROM pragma_index_list('Headphones')")
            .ToList();
        Assert.Contains(headphoneIndexes, idx => idx.Name == "IX_Headphones_ConnectorId");
        Assert.Contains(headphoneIndexes, idx => idx.Name == "IX_Headphones_ProductId" && idx.IsUnique == 1);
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

    [Fact]
    public void Headphones_flip_keeps_every_row()
    {
        _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'AudioMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Headphone', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Model H', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES
                (1, 100, 1, 'hp-1', 0),
                (2, 200, 1, 'hp-2', 0),
                (3, 300, 1, 'hp-3', 0),
                (4, 400, 1, 'hp-4', 0),
                (5, 500, 1, 'hp-5', 1);
            INSERT INTO Headphones (Id, ProductId, Kind, Connection, NoiseCancelling, Connector, HasMicrophone, Notes, IsDeleted) VALUES
                (1, 1, 0, 0, 0, NULL, NULL, 'Null connector', 0),
                (2, 2, 1, 1, 1, 0, 1, 'USB-C wired', 0),
                (3, 3, 2, 2, 1, 7, 0, 'Jack 3.5', 0),
                (4, 4, 0, 1, 0, 8, 1, 'Other plug', 0),
                (5, 5, 1, 0, 1, 2, NULL, 'Soft deleted', 1);
            """);

        _context.Database.Migrate();

        var rows = _context.Database
            .SqlQueryRaw<HeadphoneMigratedRow>("""
                SELECT h.Id, h.ProductId, h.Kind, h.Connection, h.NoiseCancelling,
                       h.ConnectorId, c.Name AS ConnectorName, h.HasMicrophone, h.Notes, h.IsDeleted
                FROM "Headphones" h
                LEFT JOIN "Connectors" c ON c."Id" = h."ConnectorId"
                ORDER BY h.Id
                """)
            .ToList();

        Assert.Equal(5, rows.Count);
        Assert.Equal((1, 1, 0, 0, false, (int?)null, (string?)null, (bool?)null, "Null connector", false),
            (rows[0].Id, rows[0].ProductId, rows[0].Kind, rows[0].Connection, rows[0].NoiseCancelling, rows[0].ConnectorId, rows[0].ConnectorName, rows[0].HasMicrophone, rows[0].Notes, rows[0].IsDeleted));
        Assert.Equal((2, 2, 1, 1, true, 1, "USB-C", true, "USB-C wired", false),
            (rows[1].Id, rows[1].ProductId, rows[1].Kind, rows[1].Connection, rows[1].NoiseCancelling, rows[1].ConnectorId, rows[1].ConnectorName, rows[1].HasMicrophone, rows[1].Notes, rows[1].IsDeleted));
        Assert.Equal((3, 3, 2, 2, true, 8, "3.5 mm jack", false, "Jack 3.5", false),
            (rows[2].Id, rows[2].ProductId, rows[2].Kind, rows[2].Connection, rows[2].NoiseCancelling, rows[2].ConnectorId, rows[2].ConnectorName, rows[2].HasMicrophone, rows[2].Notes, rows[2].IsDeleted));
        Assert.Equal((4, 4, 0, 1, false, 9, "Other", true, "Other plug", false),
            (rows[3].Id, rows[3].ProductId, rows[3].Kind, rows[3].Connection, rows[3].NoiseCancelling, rows[3].ConnectorId, rows[3].ConnectorName, rows[3].HasMicrophone, rows[3].Notes, rows[3].IsDeleted));
        Assert.Equal((5, 5, 1, 0, true, 3, "Lightning", (bool?)null, "Soft deleted", true),
            (rows[4].Id, rows[4].ProductId, rows[4].Kind, rows[4].Connection, rows[4].NoiseCancelling, rows[4].ConnectorId, rows[4].ConnectorName, rows[4].HasMicrophone, rows[4].Notes, rows[4].IsDeleted));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("9")]
    [InlineData("'UsbC'")]
    public void Legacy_connector_guard_rejects_unmapped_values(string badLiteral)
    {
        _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'AudioMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Headphone', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Model H', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES (1, 100, 1, 'hp-bad', 0);
            """);
        _context.Database.ExecuteSqlRaw(
            $"INSERT INTO Headphones (Id, ProductId, Kind, Connection, NoiseCancelling, Connector, IsDeleted) VALUES (1, 1, 0, 0, 0, {badLiteral}, 0);");

        var ex = Assert.ThrowsAny<Exception>(() => _context.Database.Migrate());
        Assert.Contains("abort_unmapped_legacy_connector_value", ex.Message);
        Assert.DoesNotContain("20261123100000_MoveConnectorsToLookupTable", _context.Database.GetAppliedMigrations());

        var columns = _context.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('Headphones')")
            .ToList();
        Assert.Contains("Connector", columns);
        Assert.DoesNotContain("ConnectorId", columns);
    }

    [Fact]
    public void Connector_flip_stops_when_a_seed_row_is_missing()
    {
        _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'AudioMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Headphone', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Model H', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES (1, 100, 1, 'hp-1', 0);
            INSERT INTO Headphones (Id, ProductId, Kind, Connection, NoiseCancelling, Connector, IsDeleted) VALUES (1, 1, 0, 0, 0, 0, 0);
            DELETE FROM "Connectors" WHERE "Id" = 5;
            """);

        var ex = Assert.ThrowsAny<Exception>(() => _context.Database.Migrate());
        Assert.Contains("abort_connector_seed_rows_missing", ex.Message);
        Assert.DoesNotContain("20261123100000_MoveConnectorsToLookupTable", _context.Database.GetAppliedMigrations());

        var columns = _context.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('Headphones')")
            .ToList();
        Assert.Contains("Connector", columns);
        Assert.DoesNotContain("ConnectorId", columns);
        Assert.Equal(0, _context.Database.SqlQueryRaw<int>("SELECT Connector AS Value FROM \"Headphones\" WHERE Id = 1").Single());
    }

    [Fact]
    public void Connector_flip_ignores_a_renamed_seed_row()
    {
        _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'AudioMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Headphone', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Model H', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES (1, 100, 1, 'hp-1', 0);
            INSERT INTO Headphones (Id, ProductId, Kind, Connection, NoiseCancelling, Connector, IsDeleted) VALUES (1, 1, 0, 0, 0, 0, 0);
            UPDATE "Connectors" SET "Name" = 'USB Type-C' WHERE "Id" = 1;
            """);

        _context.Database.Migrate();

        Assert.Contains("20261123100000_MoveConnectorsToLookupTable", _context.Database.GetAppliedMigrations());
        Assert.Equal(1, _context.Database.SqlQueryRaw<int>("SELECT ConnectorId AS Value FROM \"Headphones\" WHERE Id = 1").Single());
    }

    [Fact]
    public void Headphones_down_restores_legacy_column()
    {
        _context.GetService<IMigrator>().Migrate("20261123100000_MoveConnectorsToLookupTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'AudioMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Headphone', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Model H', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES
                (1, 100, 1, 'hp-1', 0),
                (2, 200, 1, 'hp-2', 0),
                (3, 300, 1, 'hp-3', 0),
                (4, 400, 1, 'hp-4', 0),
                (5, 500, 1, 'hp-5', 1);
            INSERT INTO Headphones (Id, ProductId, Kind, Connection, NoiseCancelling, ConnectorId, HasMicrophone, Notes, IsDeleted) VALUES
                (1, 1, 0, 0, 0, NULL, NULL, 'Null connector', 0),
                (2, 2, 1, 1, 1, 1, 1, 'USB-C wired', 0),
                (3, 3, 2, 2, 1, 8, 0, 'Jack 3.5', 0),
                (4, 4, 0, 1, 0, 9, 1, 'Other plug', 0),
                (5, 5, 1, 0, 1, 3, NULL, 'Soft deleted', 1);
            """);

        _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable");

        var columns = _context.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('Headphones')")
            .ToList();
        Assert.Contains("Connector", columns);
        Assert.DoesNotContain("ConnectorId", columns);

        var rows = _context.Database
            .SqlQueryRaw<HeadphoneLegacyRow>("""
                SELECT Id, ProductId, Kind, Connection, NoiseCancelling, Connector, HasMicrophone, Notes, IsDeleted
                FROM "Headphones"
                ORDER BY Id
                """)
            .ToList();
        Assert.Equal(5, rows.Count);
        Assert.Null(rows[0].Connector);
        Assert.Equal(0, rows[1].Connector);
        Assert.Equal(7, rows[2].Connector);
        Assert.Equal(8, rows[3].Connector);
        Assert.Equal(2, rows[4].Connector);
        Assert.True(rows[4].IsDeleted);
        Assert.Equal("Soft deleted", rows[4].Notes);
    }

    [Fact]
    public void Headphones_down_stops_when_connector_id_outside_legacy_range()
    {
        _context.GetService<IMigrator>().Migrate("20261123100000_MoveConnectorsToLookupTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO "Connectors" ("Id", "Name", "IsDeleted") VALUES (10, 'Custom', 0);
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'AudioMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Headphone', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Model H', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES (1, 100, 1, 'hp-10', 0);
            INSERT INTO Headphones (Id, ProductId, Kind, Connection, NoiseCancelling, ConnectorId, IsDeleted) VALUES (1, 1, 0, 0, 0, 10, 0);
            """);

        var ex = Assert.ThrowsAny<Exception>(() => _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable"));
        Assert.Contains("abort_connector_id_outside_legacy_enum_range", ex.Message);
        Assert.Contains("20261123100000_MoveConnectorsToLookupTable", _context.Database.GetAppliedMigrations());
        Assert.Equal(10, _context.Database.SqlQueryRaw<int>("SELECT ConnectorId AS Value FROM \"Headphones\" WHERE Id = 1").Single());
    }

    private sealed class ForeignKeyRow
    {
        public string TargetTable { get; set; } = string.Empty;
        public string FromColumn { get; set; } = string.Empty;
        public string ToColumn { get; set; } = string.Empty;
        public string OnDelete { get; set; } = string.Empty;
    }

    private sealed class IndexRow
    {
        public string Name { get; set; } = string.Empty;
        public int IsUnique { get; set; }
    }

    private sealed class HeadphoneMigratedRow
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public int Kind { get; set; }
        public int Connection { get; set; }
        public bool NoiseCancelling { get; set; }
        public int? ConnectorId { get; set; }
        public string? ConnectorName { get; set; }
        public bool? HasMicrophone { get; set; }
        public string? Notes { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class HeadphoneLegacyRow
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public int Kind { get; set; }
        public int Connection { get; set; }
        public bool NoiseCancelling { get; set; }
        public int? Connector { get; set; }
        public bool? HasMicrophone { get; set; }
        public string? Notes { get; set; }
        public bool IsDeleted { get; set; }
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
