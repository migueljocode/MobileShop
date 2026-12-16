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
                "20261123100000_MoveConnectorsToLookupTable",
                "20261130100000_AddCameraLensProtectors",
                "20261216185328_MakeProductAndBuyPricesNullable"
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

        var portForeignKeys = _context.Database
            .SqlQueryRaw<ForeignKeyRow>(
                "SELECT \"table\" AS TargetTable, \"from\" AS FromColumn, \"to\" AS ToColumn, \"on_delete\" AS OnDelete FROM pragma_foreign_key_list('PowerBankPorts')")
            .ToList();
        Assert.Contains(portForeignKeys, fk =>
            fk.TargetTable == "Connectors" && fk.FromColumn == "ConnectorId" && fk.ToColumn == "Id" && fk.OnDelete == "NO ACTION");
        Assert.Contains(portForeignKeys, fk =>
            fk.TargetTable == "PowerBanks" && fk.FromColumn == "PowerBankId" && fk.ToColumn == "Id" && fk.OnDelete == "CASCADE");

        var portIndexes = _context.Database
            .SqlQueryRaw<IndexRow>("SELECT name AS Name, \"unique\" AS IsUnique FROM pragma_index_list('PowerBankPorts')")
            .ToList();
        Assert.Contains(portIndexes, idx => idx.Name == "IX_PowerBankPorts_ConnectorId");
        Assert.Contains(portIndexes, idx => idx.Name == "IX_PowerBankPorts_PowerBankId_PortNumber" && idx.IsUnique == 1);

        var cableForeignKeys = _context.Database
            .SqlQueryRaw<ForeignKeyRow>(
                "SELECT \"table\" AS TargetTable, \"from\" AS FromColumn, \"to\" AS ToColumn, \"on_delete\" AS OnDelete FROM pragma_foreign_key_list('Cables')")
            .ToList();
        Assert.Contains(cableForeignKeys, fk =>
            fk.TargetTable == "Connectors" && fk.FromColumn == "Connector1Id" && fk.ToColumn == "Id" && fk.OnDelete == "NO ACTION");
        Assert.Contains(cableForeignKeys, fk =>
            fk.TargetTable == "Connectors" && fk.FromColumn == "Connector2Id" && fk.ToColumn == "Id" && fk.OnDelete == "NO ACTION");

        var cableIndexes = _context.Database
            .SqlQueryRaw<IndexRow>("SELECT name AS Name, \"unique\" AS IsUnique FROM pragma_index_list('Cables')")
            .ToList();
        Assert.Contains(cableIndexes, idx => idx.Name == "IX_Cables_Connector1Id");
        Assert.Contains(cableIndexes, idx => idx.Name == "IX_Cables_Connector2Id");
        Assert.Contains(cableIndexes, idx => idx.Name == "IX_Cables_ProductId" && idx.IsUnique == 1);
        Assert.Contains("IsDeleted = 0", connectorIndexSql, StringComparison.Ordinal);

        var protectorForeignKeys = _context.Database
            .SqlQueryRaw<ForeignKeyRow>(
                "SELECT \"table\" AS TargetTable, \"from\" AS FromColumn, \"to\" AS ToColumn, \"on_delete\" AS OnDelete FROM pragma_foreign_key_list('CameraLensProtectors')")
            .ToList();
        Assert.Contains(protectorForeignKeys, fk =>
            fk.TargetTable == "Products" && fk.FromColumn == "ProductId" && fk.ToColumn == "Id" && fk.OnDelete == "NO ACTION");

        var protectorIndexes = _context.Database
            .SqlQueryRaw<IndexRow>("SELECT name AS Name, \"unique\" AS IsUnique FROM pragma_index_list('CameraLensProtectors')")
            .ToList();
        Assert.Contains(protectorIndexes, idx => idx.Name == "IX_CameraLensProtectors_ProductId" && idx.IsUnique == 1);

        var protectorFitForeignKeys = _context.Database
            .SqlQueryRaw<ForeignKeyRow>(
                "SELECT \"table\" AS TargetTable, \"from\" AS FromColumn, \"to\" AS ToColumn, \"on_delete\" AS OnDelete FROM pragma_foreign_key_list('CameraLensProtectorModelFits')")
            .ToList();
        Assert.Contains(protectorFitForeignKeys, fk =>
            fk.TargetTable == "CameraLensProtectors" && fk.FromColumn == "CameraLensProtectorId" && fk.ToColumn == "Id" && fk.OnDelete == "NO ACTION");
        Assert.Contains(protectorFitForeignKeys, fk =>
            fk.TargetTable == "Models" && fk.FromColumn == "ModelId" && fk.ToColumn == "Id" && fk.OnDelete == "NO ACTION");

        var protectorFitIndexes = _context.Database
            .SqlQueryRaw<IndexRow>("SELECT name AS Name, \"unique\" AS IsUnique FROM pragma_index_list('CameraLensProtectorModelFits')")
            .ToList();
        Assert.Contains(protectorFitIndexes, idx => idx.Name == "IX_CameraLensProtectorModelFits_ModelId");
        Assert.Contains(protectorFitIndexes, idx => idx.Name == "IX_CameraLensProtectorModelFits_CameraLensProtectorId_ModelId" && idx.IsUnique == 1);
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
            .Include(item => item.Connector1Navigation)
            .Include(item => item.Connector2Navigation)
            .Include(item => item.ProductNavigation)
                .ThenInclude(product => product.ModelNavigation)
                    .ThenInclude(model => model.ManufacturerNavigation)
            .Include(item => item.ProductNavigation)
                .ThenInclude(product => product.ModelNavigation)
                    .ThenInclude(model => model.CategoryNavigation)
            .Single();

        Assert.Equal(ConnectorTestData.UsbC, cable.Connector1Id);
        Assert.Equal(ConnectorTestData.Lightning, cable.Connector2Id);
        Assert.Equal("USB-C", cable.Connector1Navigation.Name);
        Assert.Equal("Lightning", cable.Connector2Navigation.Name);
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

        var restoredConnectors = _context.Database
            .SqlQueryRaw<LegacyCableRow>("SELECT Connector1, Connector2 FROM \"Cables\"")
            .Single();
        Assert.Equal(0, restoredConnectors.Connector1);
        Assert.Equal(2, restoredConnectors.Connector2);
    }

    [Fact]
    public void Headphones_flip_keeps_every_row()
    {
        _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'AudioMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Headphone', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Model H', 0);
            """);
        SeedLegacyHeadphones(modelId: 1, startingProductId: 1);

        _context.Database.Migrate();

        AssertMigratedHeadphones(startingProductId: 1);
    }

    [Theory]
    [InlineData("Headphones", "-1")]
    [InlineData("Headphones", "9")]
    [InlineData("Headphones", "'UsbC'")]
    [InlineData("PowerBankPorts", "-1")]
    [InlineData("PowerBankPorts", "9")]
    [InlineData("PowerBankPorts", "'UsbC'")]
    [InlineData("Cables1", "-1")]
    [InlineData("Cables1", "9")]
    [InlineData("Cables1", "'UsbC'")]
    [InlineData("Cables2", "-1")]
    [InlineData("Cables2", "9")]
    [InlineData("Cables2", "'UsbC'")]
    public void Legacy_connector_guard_rejects_unmapped_values(string target, string badLiteral)
    {
        _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'AudioMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Headphone', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Model H', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES (1, 100, 1, 'bad-row', 0);
            """);

        if (target == "Headphones")
        {
            _context.Database.ExecuteSql(
                $"INSERT INTO Headphones (Id, ProductId, Kind, Connection, NoiseCancelling, Connector, IsDeleted) VALUES (1, 1, 0, 0, 0, {badLiteral}, 0);");
        }
        else if (target == "PowerBankPorts")
        {
            _context.Database.ExecuteSqlRaw("""
                INSERT INTO PowerBanks (Id, ProductId, CapacityMah, MaxWattage, PortCount, Pd, IsDeleted)
                VALUES (1, 1, 10000, 20, 1, 1, 0);
                """);
            _context.Database.ExecuteSql(
                $"INSERT INTO PowerBankPorts (Id, PowerBankId, PortNumber, Connector, IsDeleted) VALUES (1, 1, 1, {badLiteral}, 0);");
        }
        else if (target == "Cables1")
        {
            _context.Database.ExecuteSql(
                $"INSERT INTO Cables (Id, ProductId, Connector1, Connector2, Length, IsDeleted) VALUES (1, 1, {badLiteral}, 0, 1.0, 0);");
        }
        else if (target == "Cables2")
        {
            _context.Database.ExecuteSql(
                $"INSERT INTO Cables (Id, ProductId, Connector1, Connector2, Length, IsDeleted) VALUES (1, 1, 0, {badLiteral}, 1.0, 0);");
        }

        var ex = Assert.ThrowsAny<Exception>(() => _context.Database.Migrate());
        Assert.Contains("abort_unmapped_legacy_connector_value", ex.Message);
        Assert.DoesNotContain("20261123100000_MoveConnectorsToLookupTable", _context.Database.GetAppliedMigrations());

        foreach (var checkTable in new[] { "Headphones", "PowerBankPorts" })
        {
            var columns = _context.Database
                .SqlQuery<string>($"SELECT name AS Value FROM pragma_table_info({checkTable})")
                .ToList();
            Assert.Contains("Connector", columns);
            Assert.DoesNotContain("ConnectorId", columns);
        }

        var cableColumns = _context.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('Cables')")
            .ToList();
        Assert.Contains("Connector1", cableColumns);
        Assert.Contains("Connector2", cableColumns);
        Assert.DoesNotContain("Connector1Id", cableColumns);
        Assert.DoesNotContain("Connector2Id", cableColumns);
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

    [Fact]
    public void PowerBankPorts_flip_keeps_every_row()
    {
        _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'PowerMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'PowerBank', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Bank M', 0);
            """);
        SeedLegacyPowerBankPorts(modelId: 1, startingProductId: 1);

        _context.Database.Migrate();

        AssertMigratedPowerBankPorts();
    }

    [Fact]
    public void PowerBankPorts_down_restores_legacy_column()
    {
        _context.GetService<IMigrator>().Migrate("20261123100000_MoveConnectorsToLookupTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'PowerMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'PowerBank', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Bank M', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES
                (1, 100, 1, 'pb-1', 0),
                (2, 200, 1, 'pb-2', 1);
            INSERT INTO PowerBanks (Id, ProductId, CapacityMah, MaxWattage, PortCount, Pd, IsDeleted) VALUES
                (1, 1, 20000, 65, 2, 1, 0),
                (2, 2, 10000, 20, 1, 0, 1);
            INSERT INTO PowerBankPorts (Id, PowerBankId, PortNumber, ConnectorId, TimeStamp, IsDeleted) VALUES
                (1, 1, 1, 1, X'0102', 0),
                (2, 1, 2, 9, X'0304', 0),
                (3, 2, 1, 3, X'0506', 1);
            """);

        _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable");

        var columns = _context.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('PowerBankPorts')")
            .ToList();
        Assert.Contains("Connector", columns);
        Assert.DoesNotContain("ConnectorId", columns);

        var rows = _context.Database
            .SqlQueryRaw<PowerBankPortLegacyRow>("""
                SELECT Id, PowerBankId, PortNumber, Connector, TimeStamp, IsDeleted
                FROM "PowerBankPorts"
                ORDER BY Id
                """)
            .ToList();

        Assert.Equal(3, rows.Count);
        Assert.Equal((1, 1, 1, 0, false), (rows[0].Id, rows[0].PowerBankId, rows[0].PortNumber, rows[0].Connector, rows[0].IsDeleted));
        Assert.Equal(new byte[] { 0x01, 0x02 }, rows[0].TimeStamp);
        Assert.Equal((2, 1, 2, 8, false), (rows[1].Id, rows[1].PowerBankId, rows[1].PortNumber, rows[1].Connector, rows[1].IsDeleted));
        Assert.Equal(new byte[] { 0x03, 0x04 }, rows[1].TimeStamp);
        Assert.Equal((3, 2, 1, 2, true), (rows[2].Id, rows[2].PowerBankId, rows[2].PortNumber, rows[2].Connector, rows[2].IsDeleted));
        Assert.Equal(new byte[] { 0x05, 0x06 }, rows[2].TimeStamp);
    }

    [Fact]
    public void PowerBankPorts_down_stops_when_connector_id_outside_legacy_range()
    {
        _context.GetService<IMigrator>().Migrate("20261123100000_MoveConnectorsToLookupTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO "Connectors" ("Id", "Name", "IsDeleted") VALUES (10, 'Custom', 0);
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'PowerMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'PowerBank', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Bank M', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES (1, 100, 1, 'pb-10', 0);
            INSERT INTO PowerBanks (Id, ProductId, CapacityMah, MaxWattage, PortCount, Pd, IsDeleted) VALUES (1, 1, 10000, 20, 1, 1, 0);
            INSERT INTO PowerBankPorts (Id, PowerBankId, PortNumber, ConnectorId, IsDeleted) VALUES (1, 1, 1, 10, 0);
            """);

        var ex = Assert.ThrowsAny<Exception>(() => _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable"));
        Assert.Contains("abort_connector_id_outside_legacy_enum_range", ex.Message);
        Assert.Contains("20261123100000_MoveConnectorsToLookupTable", _context.Database.GetAppliedMigrations());
        Assert.Equal(10, _context.Database.SqlQueryRaw<int>("SELECT ConnectorId AS Value FROM \"PowerBankPorts\" WHERE Id = 1").Single());
    }

    [Fact]
    public void Cables_flip_keeps_every_row()
    {
        _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'CableMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Cable', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Cable M', 0);
            """);
        SeedLegacyCables(modelId: 1, startingProductId: 1);

        _context.Database.Migrate();

        AssertMigratedCables(startingProductId: 1);
    }

    [Fact]
    public void Update_from_the_last_release_keeps_every_connector()
    {
        _context.GetService<IMigrator>().Migrate("20261121100000_AddHeadphones");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'ReleaseMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES
                (1, 'Headphone', 0),
                (2, 'PowerBank', 0),
                (3, 'Cable', 0),
                (4, 'Phone', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES
                (1, 1, 1, 'Model H', 0),
                (2, 1, 2, 'Bank M', 0),
                (3, 1, 3, 'Cable M', 0),
                (4, 1, 4, 'Phone X', 0);
            INSERT INTO People (Id, FirstName, LastName, PhoneNumber, Notes, IsDeleted) VALUES
                (1, 'Sara', 'Ahmadi', '09120000001', 'VIP', 0),
                (2, 'Ali', 'Zed', '09120000002', NULL, 0);
            INSERT INTO Customers (Id, PersonId, NationalId, IsDeleted) VALUES
                (1, 1, '1234567890', 0),
                (2, 2, '0987654321', 0);
            """);
        SeedLegacyHeadphones(modelId: 1, startingProductId: 1);
        SeedLegacyPowerBankPorts(modelId: 2, startingProductId: 6);
        SeedLegacyCables(modelId: 3, startingProductId: 8);
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES
                (13, 15000000, 4, 'ph-extra-1', 0),
                (14, 18000000, 4, 'ph-extra-2', 0);
            """);

        var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "__EFMigrationsHistory",
            "Connectors",
            "Headphones",
            "PowerBankPorts",
            "Cables",
            "CameraLensProtectors",
            "CameraLensProtectorModelFits",
        };
        var beforeTables = CaptureAllTables(excluded);
        Assert.NotEmpty(beforeTables["Products"]);
        Assert.NotEmpty(beforeTables["Customers"]);

        _context.Database.Migrate();

        var afterTables = CaptureAllTables(excluded);
        Assert.Equal(beforeTables.Keys.OrderBy(k => k), afterTables.Keys.OrderBy(k => k));
        foreach (var table in beforeTables.Keys)
        {
            Assert.Equal(beforeTables[table], afterTables[table]);
        }

        AssertMigratedHeadphones(startingProductId: 1);
        AssertMigratedPowerBankPorts();
        AssertMigratedCables(startingProductId: 8);

        Assert.Equal("0", ExecuteScalarString("SELECT COUNT(*) FROM CameraLensProtectors;"));
        Assert.Equal("0", ExecuteScalarString("SELECT COUNT(*) FROM CameraLensProtectorModelFits;"));

        var applied = _context.Database.GetAppliedMigrations().ToList();
        Assert.True(applied.Count >= 4);
        Assert.Equal("20261122100000_CreateConnectorsTable", applied[^4]);
        Assert.Equal("20261123100000_MoveConnectorsToLookupTable", applied[^3]);
        Assert.Equal("20261130100000_AddCameraLensProtectors", applied[^2]);
        Assert.Equal("20261216185328_MakeProductAndBuyPricesNullable", applied[^1]);

        Assert.Equal("ok", ExecuteScalarString("PRAGMA integrity_check;"));
        Assert.False(HasForeignKeyViolations());
    }

    [Theory]
    [InlineData("Headphones")]
    [InlineData("PowerBankPorts")]
    [InlineData("Cables")]
    public void Update_stops_when_any_table_has_a_bad_value(string badTable)
    {
        _context.GetService<IMigrator>().Migrate("20261121100000_AddHeadphones");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'ReleaseMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES
                (1, 'Headphone', 0),
                (2, 'PowerBank', 0),
                (3, 'Cable', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES
                (1, 1, 1, 'Model H', 0),
                (2, 1, 2, 'Bank M', 0),
                (3, 1, 3, 'Cable M', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES
                (1, 100, 1, 'hp-1', 0),
                (2, 200, 2, 'pb-1', 0),
                (3, 300, 3, 'cb-1', 0);
            INSERT INTO PowerBanks (Id, ProductId, CapacityMah, MaxWattage, PortCount, Pd, IsDeleted) VALUES
                (1, 2, 10000, 20, 1, 1, 0);
            INSERT INTO Headphones (Id, ProductId, Kind, Connection, NoiseCancelling, Connector, IsDeleted) VALUES
                (1, 1, 0, 0, 0, 0, 0);
            INSERT INTO PowerBankPorts (Id, PowerBankId, PortNumber, Connector, IsDeleted) VALUES
                (1, 1, 1, 1, 0);
            INSERT INTO Cables (Id, ProductId, Connector1, Connector2, Length, IsDeleted) VALUES
                (1, 3, 2, 3, 1.5, 0);
            """);

        if (badTable == "Headphones")
        {
            _context.Database.ExecuteSqlRaw("UPDATE \"Headphones\" SET \"Connector\" = 9 WHERE \"Id\" = 1;");
        }
        else if (badTable == "PowerBankPorts")
        {
            _context.Database.ExecuteSqlRaw("UPDATE \"PowerBankPorts\" SET \"Connector\" = 9 WHERE \"Id\" = 1;");
        }
        else if (badTable == "Cables")
        {
            _context.Database.ExecuteSqlRaw("UPDATE \"Cables\" SET \"Connector2\" = 9 WHERE \"Id\" = 1;");
        }

        var ex = Assert.ThrowsAny<Exception>(() => _context.Database.Migrate());
        Assert.Contains("abort_unmapped_legacy_connector_value", ex.Message);

        var applied = _context.Database.GetAppliedMigrations().ToList();
        Assert.Contains("20261122100000_CreateConnectorsTable", applied);
        Assert.DoesNotContain("20261123100000_MoveConnectorsToLookupTable", applied);

        var headphoneCols = _context.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('Headphones')").ToList();
        Assert.Contains("Connector", headphoneCols);
        Assert.DoesNotContain("ConnectorId", headphoneCols);

        var portCols = _context.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('PowerBankPorts')").ToList();
        Assert.Contains("Connector", portCols);
        Assert.DoesNotContain("ConnectorId", portCols);

        var cableCols = _context.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('Cables')").ToList();
        Assert.Contains("Connector1", cableCols);
        Assert.Contains("Connector2", cableCols);
        Assert.DoesNotContain("Connector1Id", cableCols);
        Assert.DoesNotContain("Connector2Id", cableCols);

        Assert.Equal(badTable == "Headphones" ? 9 : 0,
            _context.Database.SqlQueryRaw<int>("SELECT Connector AS Value FROM \"Headphones\" WHERE Id = 1").Single());
        Assert.Equal(badTable == "PowerBankPorts" ? 9 : 1,
            _context.Database.SqlQueryRaw<int>("SELECT Connector AS Value FROM \"PowerBankPorts\" WHERE Id = 1").Single());
        var cable = _context.Database.SqlQueryRaw<LegacyCableRow>("SELECT Connector1, Connector2 FROM \"Cables\" WHERE Id = 1").Single();
        Assert.Equal(2, cable.Connector1);
        Assert.Equal(badTable == "Cables" ? 9 : 3, cable.Connector2);

        var connectors = _context.Database
            .SqlQueryRaw<ConnectorRow>("SELECT Id, Name FROM \"Connectors\" ORDER BY Id")
            .AsEnumerable()
            .Select(row => (row.Id, row.Name))
            .ToList();
        Assert.Equal(ConnectorTestData.All, connectors);
    }

    private void SeedLegacyHeadphones(int modelId, int startingProductId)
    {
        _context.Database.ExecuteSql($"""
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES
                ({startingProductId}, 100, {modelId}, 'hp-1', 0),
                ({startingProductId + 1}, 200, {modelId}, 'hp-2', 0),
                ({startingProductId + 2}, 300, {modelId}, 'hp-3', 0),
                ({startingProductId + 3}, 400, {modelId}, 'hp-4', 0),
                ({startingProductId + 4}, 500, {modelId}, 'hp-5', 1);
            INSERT INTO Headphones (Id, ProductId, Kind, Connection, NoiseCancelling, Connector, HasMicrophone, Notes, IsDeleted) VALUES
                (1, {startingProductId}, 0, 0, 0, NULL, NULL, 'Null connector', 0),
                (2, {startingProductId + 1}, 1, 1, 1, 0, 1, 'USB-C wired', 0),
                (3, {startingProductId + 2}, 2, 2, 1, 7, 0, 'Jack 3.5', 0),
                (4, {startingProductId + 3}, 0, 1, 0, 8, 1, 'Other plug', 0),
                (5, {startingProductId + 4}, 1, 0, 1, 2, NULL, 'Soft deleted', 1);
            """);
    }

    private void SeedLegacyPowerBankPorts(int modelId, int startingProductId)
    {
        _context.Database.ExecuteSql($"""
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES
                ({startingProductId}, 100, {modelId}, 'pb-1', 0),
                ({startingProductId + 1}, 200, {modelId}, 'pb-2', 1);
            INSERT INTO PowerBanks (Id, ProductId, CapacityMah, MaxWattage, PortCount, Pd, IsDeleted) VALUES
                (1, {startingProductId}, 20000, 65, 9, 1, 0),
                (2, {startingProductId + 1}, 10000, 20, 1, 0, 1);
            INSERT INTO PowerBankPorts (Id, PowerBankId, PortNumber, Connector, TimeStamp, IsDeleted) VALUES
                (1, 1, 1, 0, X'0102', 0),
                (2, 1, 2, 1, X'0304', 0),
                (3, 1, 3, 2, X'0506', 0),
                (4, 1, 4, 3, X'0708', 0),
                (5, 1, 5, 4, X'090A', 0),
                (6, 1, 6, 5, X'0B0C', 0),
                (7, 1, 7, 6, X'0D0E', 0),
                (8, 1, 8, 7, X'0F10', 0),
                (9, 1, 9, 8, X'1112', 0),
                (10, 2, 1, 2, X'1314', 1);
            """);
    }

    private void SeedLegacyCables(int modelId, int startingProductId)
    {
        _context.Database.ExecuteSql($"""
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES
                ({startingProductId}, 100, {modelId}, 'cb-1', 0),
                ({startingProductId + 1}, 200, {modelId}, 'cb-2', 0),
                ({startingProductId + 2}, 300, {modelId}, 'cb-3', 0),
                ({startingProductId + 3}, 400, {modelId}, 'cb-4', 0),
                ({startingProductId + 4}, 500, {modelId}, 'cb-5', 1);
            INSERT INTO Cables (Id, ProductId, Connector1, Connector2, Length, Notes, IsDeleted) VALUES
                (1, {startingProductId}, 0, 1, 1.0, 'USB-C to USB-A', 0),
                (2, {startingProductId + 1}, 2, 3, 1.5, 'Lightning to Micro-USB', 0),
                (3, {startingProductId + 2}, 4, 5, 2.0, 'Mini to B', 0),
                (4, {startingProductId + 3}, 6, 7, 2.5, 'HDMI to Jack', 0),
                (5, {startingProductId + 4}, 8, 0, 3.0, 'Soft deleted cable', 1);
            """);
    }

    private void AssertMigratedHeadphones(int startingProductId)
    {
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
        Assert.Equal((1, startingProductId, 0, 0, false, (int?)null, (string?)null, (bool?)null, "Null connector", false),
            (rows[0].Id, rows[0].ProductId, rows[0].Kind, rows[0].Connection, rows[0].NoiseCancelling, rows[0].ConnectorId, rows[0].ConnectorName, rows[0].HasMicrophone, rows[0].Notes, rows[0].IsDeleted));
        Assert.Equal((2, startingProductId + 1, 1, 1, true, 1, "USB-C", true, "USB-C wired", false),
            (rows[1].Id, rows[1].ProductId, rows[1].Kind, rows[1].Connection, rows[1].NoiseCancelling, rows[1].ConnectorId, rows[1].ConnectorName, rows[1].HasMicrophone, rows[1].Notes, rows[1].IsDeleted));
        Assert.Equal((3, startingProductId + 2, 2, 2, true, 8, "3.5 mm jack", false, "Jack 3.5", false),
            (rows[2].Id, rows[2].ProductId, rows[2].Kind, rows[2].Connection, rows[2].NoiseCancelling, rows[2].ConnectorId, rows[2].ConnectorName, rows[2].HasMicrophone, rows[2].Notes, rows[2].IsDeleted));
        Assert.Equal((4, startingProductId + 3, 0, 1, false, 9, "Other", true, "Other plug", false),
            (rows[3].Id, rows[3].ProductId, rows[3].Kind, rows[3].Connection, rows[3].NoiseCancelling, rows[3].ConnectorId, rows[3].ConnectorName, rows[3].HasMicrophone, rows[3].Notes, rows[3].IsDeleted));
        Assert.Equal((5, startingProductId + 4, 1, 0, true, 3, "Lightning", (bool?)null, "Soft deleted", true),
            (rows[4].Id, rows[4].ProductId, rows[4].Kind, rows[4].Connection, rows[4].NoiseCancelling, rows[4].ConnectorId, rows[4].ConnectorName, rows[4].HasMicrophone, rows[4].Notes, rows[4].IsDeleted));
    }

    private void AssertMigratedPowerBankPorts()
    {
        var rows = _context.Database
            .SqlQueryRaw<PowerBankPortMigratedRow>("""
                SELECT p.Id, p.PowerBankId, p.PortNumber, p.ConnectorId, c.Name AS ConnectorName, p.TimeStamp, p.IsDeleted
                FROM "PowerBankPorts" p
                JOIN "Connectors" c ON c."Id" = p."ConnectorId"
                ORDER BY p.Id
                """)
            .ToList();

        Assert.Equal(10, rows.Count);
        for (var i = 0; i < 9; i++)
        {
            Assert.Equal(i + 1, rows[i].PortNumber);
            Assert.Equal(i + 1, rows[i].ConnectorId);
            Assert.Equal(ConnectorTestData.All[i].Name, rows[i].ConnectorName);
            Assert.Equal(new byte[] { (byte)(2 * i + 1), (byte)(2 * i + 2) }, rows[i].TimeStamp);
            Assert.False(rows[i].IsDeleted);
        }

        Assert.Equal((10, 2, 1, 3, "Lightning", true),
            (rows[9].Id, rows[9].PowerBankId, rows[9].PortNumber, rows[9].ConnectorId, rows[9].ConnectorName, rows[9].IsDeleted));
        Assert.Equal(new byte[] { 0x13, 0x14 }, rows[9].TimeStamp);
    }

    private void AssertMigratedCables(int startingProductId)
    {
        var rows = _context.Database
            .SqlQueryRaw<CableMigratedRow>("""
                SELECT cb.Id, cb.ProductId, cb.Connector1Id, c1.Name AS Connector1Name,
                       cb.Connector2Id, c2.Name AS Connector2Name, cb.Length, cb.Notes, cb.IsDeleted
                FROM "Cables" cb
                JOIN "Connectors" c1 ON c1."Id" = cb."Connector1Id"
                JOIN "Connectors" c2 ON c2."Id" = cb."Connector2Id"
                ORDER BY cb.Id
                """)
            .ToList();

        Assert.Equal(5, rows.Count);
        Assert.Equal((1, startingProductId, 1, "USB-C", 2, "USB-A", 1.0m, "USB-C to USB-A", false),
            (rows[0].Id, rows[0].ProductId, rows[0].Connector1Id, rows[0].Connector1Name, rows[0].Connector2Id, rows[0].Connector2Name, rows[0].Length, rows[0].Notes, rows[0].IsDeleted));
        Assert.Equal((2, startingProductId + 1, 3, "Lightning", 4, "Micro-USB", 1.5m, "Lightning to Micro-USB", false),
            (rows[1].Id, rows[1].ProductId, rows[1].Connector1Id, rows[1].Connector1Name, rows[1].Connector2Id, rows[1].Connector2Name, rows[1].Length, rows[1].Notes, rows[1].IsDeleted));
        Assert.Equal((3, startingProductId + 2, 5, "Mini-USB", 6, "USB-B", 2.0m, "Mini to B", false),
            (rows[2].Id, rows[2].ProductId, rows[2].Connector1Id, rows[2].Connector1Name, rows[2].Connector2Id, rows[2].Connector2Name, rows[2].Length, rows[2].Notes, rows[2].IsDeleted));
        Assert.Equal((4, startingProductId + 3, 7, "HDMI", 8, "3.5 mm jack", 2.5m, "HDMI to Jack", false),
            (rows[3].Id, rows[3].ProductId, rows[3].Connector1Id, rows[3].Connector1Name, rows[3].Connector2Id, rows[3].Connector2Name, rows[3].Length, rows[3].Notes, rows[3].IsDeleted));
        Assert.Equal((5, startingProductId + 4, 9, "Other", 1, "USB-C", 3.0m, "Soft deleted cable", true),
            (rows[4].Id, rows[4].ProductId, rows[4].Connector1Id, rows[4].Connector1Name, rows[4].Connector2Id, rows[4].Connector2Name, rows[4].Length, rows[4].Notes, rows[4].IsDeleted));
    }

    private Dictionary<string, List<string>> CaptureAllTables(HashSet<string> excluded)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        _context.Database.OpenConnection();
        try
        {
            var connection = _context.Database.GetDbConnection();
            var tableNames = new List<string>();
            using (var listCmd = connection.CreateCommand())
            {
                listCmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name;";
                using var reader = listCmd.ExecuteReader();
                while (reader.Read())
                {
                    var name = reader.GetString(0);
                    if (!excluded.Contains(name))
                    {
                        tableNames.Add(name);
                    }
                }
            }

            foreach (var table in tableNames)
            {
                var rows = new List<string>();
                using var rowCmd = connection.CreateCommand();
                rowCmd.CommandText = $"SELECT * FROM \"{table}\" ORDER BY rowid;";
                using var reader = rowCmd.ExecuteReader();
                while (reader.Read())
                {
                    var cols = new string[reader.FieldCount];
                    for (var i = 0; i < reader.FieldCount; i++)
                    {
                        cols[i] = reader.IsDBNull(i)
                            ? "<NULL>"
                            : reader.GetValue(i) is byte[] bytes
                                ? Convert.ToHexString(bytes)
                                : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
                    }
                    rows.Add(string.Join("|", cols));
                }
                result[table] = rows;
            }
        }
        finally
        {
            _context.Database.CloseConnection();
        }
        return result;
    }

    private string? ExecuteScalarString(string sql)
    {
        _context.Database.OpenConnection();
        try
        {
            using var cmd = _context.Database.GetDbConnection().CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToString(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
        }
        finally
        {
            _context.Database.CloseConnection();
        }
    }

    private bool HasForeignKeyViolations()
    {
        _context.Database.OpenConnection();
        try
        {
            using var cmd = _context.Database.GetDbConnection().CreateCommand();
            cmd.CommandText = "PRAGMA foreign_key_check;";
            using var reader = cmd.ExecuteReader();
            return reader.Read();
        }
        finally
        {
            _context.Database.CloseConnection();
        }
    }

    [Fact]
    public void Cables_down_restores_legacy_column()
    {
        _context.GetService<IMigrator>().Migrate("20261123100000_MoveConnectorsToLookupTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'CableMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Cable', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Cable M', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES
                (1, 100, 1, 'cb-1', 0),
                (2, 200, 1, 'cb-2', 1);
            INSERT INTO Cables (Id, ProductId, Connector1Id, Connector2Id, Length, Notes, IsDeleted) VALUES
                (1, 1, 1, 9, 1.5, 'Active cable', 0),
                (2, 2, 3, 2, 2.0, 'Deleted cable', 1);
            """);

        _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable");

        var columns = _context.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('Cables')")
            .ToList();
        Assert.Contains("Connector1", columns);
        Assert.Contains("Connector2", columns);
        Assert.DoesNotContain("Connector1Id", columns);
        Assert.DoesNotContain("Connector2Id", columns);

        var rows = _context.Database
            .SqlQueryRaw<CableLegacyFullRow>("""
                SELECT Id, ProductId, Connector1, Connector2, Length, Notes, IsDeleted
                FROM "Cables"
                ORDER BY Id
                """)
            .ToList();

        Assert.Equal(2, rows.Count);
        Assert.Equal((1, 1, 0, 8, 1.5m, "Active cable", false),
            (rows[0].Id, rows[0].ProductId, rows[0].Connector1, rows[0].Connector2, rows[0].Length, rows[0].Notes, rows[0].IsDeleted));
        Assert.Equal((2, 2, 2, 1, 2.0m, "Deleted cable", true),
            (rows[1].Id, rows[1].ProductId, rows[1].Connector1, rows[1].Connector2, rows[1].Length, rows[1].Notes, rows[1].IsDeleted));
    }

    [Theory]
    [InlineData(10, 1)]
    [InlineData(1, 10)]
    public void Cables_down_stops_when_connector_id_outside_legacy_range(int c1Id, int c2Id)
    {
        _context.GetService<IMigrator>().Migrate("20261123100000_MoveConnectorsToLookupTable");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO "Connectors" ("Id", "Name", "IsDeleted") VALUES (10, 'Custom', 0);
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'CableMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Cable', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Cable M', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES (1, 100, 1, 'cb-10', 0);
            """);
        _context.Database.ExecuteSql(
            $"INSERT INTO Cables (Id, ProductId, Connector1Id, Connector2Id, Length, IsDeleted) VALUES (1, 1, {c1Id}, {c2Id}, 1.0, 0);");

        var ex = Assert.ThrowsAny<Exception>(() => _context.GetService<IMigrator>().Migrate("20261122100000_CreateConnectorsTable"));
        Assert.Contains("abort_connector_id_outside_legacy_enum_range", ex.Message);
        Assert.Contains("20261123100000_MoveConnectorsToLookupTable", _context.Database.GetAppliedMigrations());
        Assert.Equal(c1Id, _context.Database.SqlQueryRaw<int>("SELECT Connector1Id AS Value FROM \"Cables\" WHERE Id = 1").Single());
        Assert.Equal(c2Id, _context.Database.SqlQueryRaw<int>("SELECT Connector2Id AS Value FROM \"Cables\" WHERE Id = 1").Single());
    }

    [Fact]
    public void AddCameraLensProtectors_enforces_the_filtered_unique_index_and_down_drops_both_tables()
    {
        _context.GetService<IMigrator>().Migrate("20261130100000_AddCameraLensProtectors");
        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'LensMaker', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Phone', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'Phone 16', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES (1, 2500000, 1, 'lp-1', 0);
            INSERT INTO CameraLensProtectors (Id, ProductId, Notes, IsDeleted) VALUES (1, 1, 'Sapphire ring', 0);
            INSERT INTO CameraLensProtectorModelFits (Id, CameraLensProtectorId, ModelId, IsDeleted) VALUES (1, 1, 1, 0);
            """);

        Assert.ThrowsAny<Exception>(() => _context.Database.ExecuteSqlRaw(
            "INSERT INTO CameraLensProtectorModelFits (Id, CameraLensProtectorId, ModelId, IsDeleted) VALUES (2, 1, 1, 0);"));

        _context.Database.ExecuteSqlRaw(
            "UPDATE CameraLensProtectorModelFits SET IsDeleted = 1 WHERE Id = 1;");
        _context.Database.ExecuteSqlRaw(
            "INSERT INTO CameraLensProtectorModelFits (Id, CameraLensProtectorId, ModelId, IsDeleted) VALUES (2, 1, 1, 0);");

        _context.GetService<IMigrator>().Migrate("20261123100000_MoveConnectorsToLookupTable");

        var remainingTables = _context.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type = 'table' AND name IN ('CameraLensProtectors', 'CameraLensProtectorModelFits')")
            .ToList();
        Assert.Empty(remainingTables);
        Assert.Equal("1", ExecuteScalarString("SELECT COUNT(*) FROM Products WHERE Id = 1;"));
        Assert.Equal("1", ExecuteScalarString("SELECT COUNT(*) FROM Models WHERE Id = 1;"));
        Assert.Equal("ok", ExecuteScalarString("PRAGMA integrity_check;"));
        Assert.False(HasForeignKeyViolations());
    }

    [Fact]
    public void Nullable_product_and_buy_prices_migration_allows_null_and_rejects_negative()
    {
        _context.Database.Migrate();

        _context.Database.ExecuteSqlRaw("""
            INSERT INTO Manufacturers (Id, Name, IsDeleted) VALUES (1, 'Apple', 0);
            INSERT INTO Categories (Id, Name, IsDeleted) VALUES (1, 'Phone', 0);
            INSERT INTO Models (Id, ManufacturerId, CategoryId, Name, IsDeleted) VALUES (1, 1, 1, 'iPhone 16', 0);
            INSERT INTO People (Id, FirstName, LastName, PhoneNumber, IsDeleted) VALUES (1, 'Seller', 'One', '09120000001', 0), (2, 'Customer', 'Two', '09120000002', 0);
            INSERT INTO Sellers (Id, PersonId, EntityType, IsDeleted) VALUES (1, 1, 0, 0);
            INSERT INTO Customers (Id, PersonId, NationalId, IsDeleted) VALUES (1, 2, '0012345678', 0);
            INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES (1, NULL, 1, 'unpriced-1', 0);
            INSERT INTO Transactions (Id, Date, SellerId, CustomerId, ProductId, FinishedPrice, Direction, IsDeleted)
                VALUES (1, '2026-12-01 10:00:00', 1, 1, 1, NULL, 0, 0);
            """);

        Assert.Equal(1, _context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM Products WHERE Id = 1 AND Price IS NULL").Single());
        Assert.Equal(1, _context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM Transactions WHERE Id = 1 AND FinishedPrice IS NULL").Single());

        Assert.ThrowsAny<Exception>(() => _context.Database.ExecuteSqlRaw(
            "INSERT INTO Products (Id, Price, ModelId, Barcode, IsDeleted) VALUES (2, -1, 1, 'neg-1', 0);"));
        Assert.ThrowsAny<Exception>(() => _context.Database.ExecuteSqlRaw(
            "INSERT INTO Transactions (Id, Date, SellerId, CustomerId, ProductId, FinishedPrice, Direction, IsDeleted) VALUES (2, '2026-12-01 10:00:00', 1, 1, 1, -1, 0, 0);"));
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

    private sealed class PowerBankPortMigratedRow
    {
        public int Id { get; set; }
        public int PowerBankId { get; set; }
        public int PortNumber { get; set; }
        public int ConnectorId { get; set; }
        public string ConnectorName { get; set; } = string.Empty;
        public byte[]? TimeStamp { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class PowerBankPortLegacyRow
    {
        public int Id { get; set; }
        public int PowerBankId { get; set; }
        public int PortNumber { get; set; }
        public int Connector { get; set; }
        public byte[]? TimeStamp { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class CableMigratedRow
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public int Connector1Id { get; set; }
        public string Connector1Name { get; set; } = string.Empty;
        public int Connector2Id { get; set; }
        public string Connector2Name { get; set; } = string.Empty;
        public decimal Length { get; set; }
        public string? Notes { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class CableLegacyFullRow
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public int Connector1 { get; set; }
        public int Connector2 { get; set; }
        public decimal Length { get; set; }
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
