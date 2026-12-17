namespace MobileShop.Tests.Dal.Initialization;


public sealed class DatabaseMigratorTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), $"mobileshop-migrator-{Guid.NewGuid():N}");

    public DatabaseMigratorTests()
    {
        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void Fresh_database_is_created_and_migrated_without_backup()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);

        var result = DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance);

        Assert.Equal(DatabaseMigrationStatus.Created, result.Status);
        Assert.Null(result.BackupPath);
        Assert.Equal(CurrentMigrationCount(context), Scalar<long>(context, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\""));
        Assert.Empty(BackupFiles());
    }

    [Fact]
    public void Empty_database_file_is_created_and_migrated_without_backup()
    {
        var databaseFile = DatabaseFile();
        File.WriteAllBytes(databaseFile, Array.Empty<byte>());
        using var context = CreateContext(databaseFile);
        var result = DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance);
        Assert.Equal(DatabaseMigrationStatus.Created, result.Status);
        Assert.Null(result.BackupPath);
        Assert.Equal(CurrentMigrationCount(context), Scalar<long>(context, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\""));
        Assert.Empty(BackupFiles());
    }

    [Fact]
    public void Current_database_is_up_to_date_without_a_new_backup()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);

        DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance);
        var result = DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance);

        Assert.Equal(DatabaseMigrationStatus.UpToDate, result.Status);
        Assert.Null(result.BackupPath);
        Assert.Empty(BackupFiles());
    }

    [Fact]
    public void Legacy_migration_database_is_backed_up_before_upgrade()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);

        context.Database.Migrate("20261001161450_AddPartNumber");

        var result = DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance);

        Assert.Equal(DatabaseMigrationStatus.Upgraded, result.Status);
        Assert.NotNull(result.BackupPath);
        Assert.True(File.Exists(result.BackupPath));
        Assert.Empty(context.Database.GetPendingMigrations());

        using var backup = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={result.BackupPath};Pooling=False");
        backup.Open();
        Assert.Equal(
            "decimal(18,2)",
            Scalar<string>(backup, "SELECT type FROM pragma_table_info('Products') WHERE name = 'Price'"));
        Assert.Equal(
            5L,
            Scalar<long>(backup, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\""));
        Assert.Equal(CurrentMigrationCount(context), Scalar<long>(context, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\""));
    }

    [Fact]
    public void Ensure_created_database_is_baselined_after_verified_backup()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);

        context.Database.EnsureCreated();
        context.Database.ExecuteSqlRaw(
            "INSERT INTO \"People\" (\"FirstName\", \"LastName\", \"PhoneNumber\", \"Notes\", \"IsDeleted\") VALUES ('Legacy', 'Owner', '000', 'kept', 0)");

        var result = DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance);

        Assert.Equal(DatabaseMigrationStatus.Baselined, result.Status);
        Assert.NotNull(result.BackupPath);
        Assert.True(File.Exists(result.BackupPath));
        Assert.Equal(CurrentMigrationCount(context), Scalar<long>(context, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\""));
        Assert.Equal(
            "kept",
            Scalar<string>(context, "SELECT \"Notes\" FROM \"People\" WHERE \"FirstName\" = 'Legacy'"));
    }

    [Fact]
    public void Ensure_created_database_with_extra_column_is_refused_without_writes()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);

        context.Database.EnsureCreated();
        context.Database.ExecuteSqlRaw("ALTER TABLE \"People\" ADD COLUMN \"Unexpected\" TEXT");

        var exception = Assert.Throws<InvalidOperationException>(
            () => DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance));

        Assert.Contains("does not match the current model", exception.Message, StringComparison.Ordinal);
        Assert.Equal(0L, Scalar<long>(context, "SELECT COUNT(*) FROM sqlite_master WHERE name = '__EFMigrationsHistory'"));
        Assert.Equal(
            1L,
            Scalar<long>(context, "SELECT COUNT(*) FROM pragma_table_info('People') WHERE name = 'Unexpected'"));
        Assert.Empty(BackupFiles());
    }

    [Fact]
    public void Ensure_current_creates_a_missing_database()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);

        var created = DatabaseMigrator.EnsureCurrent(context);

        Assert.True(created);
        Assert.True(File.Exists(databaseFile));
        Assert.Equal(CurrentMigrationCount(context), Scalar<long>(context, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\""));
        Assert.Empty(BackupFiles());
    }

    [Fact]
    public void Ensure_current_migrates_an_existing_empty_database_file()
    {
        var databaseFile = DatabaseFile();
        File.WriteAllBytes(databaseFile, Array.Empty<byte>());
        using var context = CreateContext(databaseFile);

        var created = DatabaseMigrator.EnsureCurrent(context);

        Assert.True(created);
        Assert.Equal(CurrentMigrationCount(context), Scalar<long>(context, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\""));
        Assert.Empty(BackupFiles());
    }

    [Fact]
    public void Ensure_current_refuses_a_database_without_history()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);

        context.Database.EnsureCreated();

        var exception = Assert.Throws<InvalidOperationException>(
            () => DatabaseMigrator.EnsureCurrent(context));

        Assert.Contains("--migrate-database", exception.Message, StringComparison.Ordinal);
        Assert.Equal(
            0L,
            Scalar<long>(context, "SELECT COUNT(*) FROM sqlite_master WHERE name = '__EFMigrationsHistory'"));
    }

    [Fact]
    public void Ensure_current_refuses_pending_migrations()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);

        context.Database.Migrate("20261001161450_AddPartNumber");

        var exception = Assert.Throws<InvalidOperationException>(
            () => DatabaseMigrator.EnsureCurrent(context));

        Assert.Contains("--migrate-database", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Ensure_current_allows_a_current_database_without_writes()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);

        DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance);

        var created = DatabaseMigrator.EnsureCurrent(context);

        Assert.False(created);
        Assert.Empty(BackupFiles());
        Assert.Empty(context.Database.GetPendingMigrations());
    }

    [Fact]
    public void BackupVerified_creates_a_verified_backup_of_a_migrated_database()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);
        DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance);

        var backupPath = DatabaseMigrator.BackupVerified(context);

        Assert.Single(BackupFiles());
        Assert.Equal(BackupFiles()[0], backupPath);
        Assert.True(File.Exists(backupPath));

        using var backup = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={backupPath};Pooling=False");
        backup.Open();
        Assert.Equal("ok", Scalar<string>(backup, "PRAGMA integrity_check;"));
    }

    [Fact]
    public void BackupVerified_throws_when_database_file_does_not_exist()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);

        var exception = Assert.Throws<FileNotFoundException>(
            () => DatabaseMigrator.BackupVerified(context));

        Assert.Contains(databaseFile, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Ensure_current_refuses_missing_database_in_published_layout()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);

        var exception = Assert.Throws<InvalidOperationException>(
            () => DatabaseMigrator.EnsureCurrent(context, publishedLayout: true));

        Assert.Contains("MobileShop.Web --migrate-database", exception.Message, StringComparison.Ordinal);
        Assert.Contains("MOBILESHOP_DATA_DIRECTORY", exception.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(databaseFile));
    }

    [Fact]
    public void Ensure_current_uses_published_and_development_pending_migration_messages()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);
        context.Database.Migrate("20261001161450_AddPartNumber");

        var devException = Assert.Throws<InvalidOperationException>(
            () => DatabaseMigrator.EnsureCurrent(context, publishedLayout: false));
        var publishedException = Assert.Throws<InvalidOperationException>(
            () => DatabaseMigrator.EnsureCurrent(context, publishedLayout: true));

        Assert.Contains("dotnet run --project src/MobileShop.Web -- --migrate-database", devException.Message, StringComparison.Ordinal);
        Assert.Contains("MobileShop.Web --migrate-database (or: mobileshop update)", publishedException.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("dotnet run", publishedException.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Ensure_current_refuses_unknown_applied_migration_and_names_newest_backup()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);
        DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance);
        context.Database.ExecuteSqlRaw(
            "INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('99990101000000_FutureMigration', '10.0.0')");

        var olderBackup = $"{databaseFile}.20260101000000.bak";
        var newerBackup = $"{databaseFile}.20260201000000.bak";
        File.WriteAllBytes(olderBackup, Array.Empty<byte>());
        File.WriteAllBytes(newerBackup, Array.Empty<byte>());

        var exception = Assert.Throws<InvalidOperationException>(
            () => DatabaseMigrator.EnsureCurrent(context, publishedLayout: true));

        Assert.Contains("newer MobileShop", exception.Message, StringComparison.Ordinal);
        Assert.Contains("99990101000000_FutureMigration", exception.Message, StringComparison.Ordinal);
        Assert.Contains(newerBackup, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Ensure_current_refuses_unknown_applied_migration_with_none_found_when_no_backup_exists()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);
        DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance);
        context.Database.ExecuteSqlRaw(
            "INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('99990101000000_FutureMigration', '10.0.0')");

        var exception = Assert.Throws<InvalidOperationException>(
            () => DatabaseMigrator.EnsureCurrent(context));

        Assert.Contains("newer MobileShop", exception.Message, StringComparison.Ordinal);
        Assert.Contains("none found", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Migrate_refuses_unknown_applied_migration_without_creating_backup()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);
        DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance);
        context.Database.ExecuteSqlRaw(
            "INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('99990101000000_FutureMigration', '10.0.0')");

        var exception = Assert.Throws<InvalidOperationException>(
            () => DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance));

        Assert.Contains("newer MobileShop", exception.Message, StringComparison.Ordinal);
        Assert.Contains("99990101000000_FutureMigration", exception.Message, StringComparison.Ordinal);
        Assert.Empty(BackupFiles());
    }

    [Fact]
    public void NewestBackup_returns_newest_backup_by_filename_or_null()
    {
        var databaseFile = DatabaseFile();
        Assert.Null(DatabaseMigrator.NewestBackup(databaseFile));

        var olderBackup = $"{databaseFile}.20260101000000.bak";
        var newerBackup = $"{databaseFile}.20260201000000.bak";
        File.WriteAllBytes(olderBackup, Array.Empty<byte>());
        File.WriteAllBytes(newerBackup, Array.Empty<byte>());

        Assert.Equal(newerBackup, DatabaseMigrator.NewestBackup(databaseFile));
    }

    [Fact]
    public void V030_database_with_employees_and_inventory_upgrades_cleanly_without_data_loss()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);
        context.Database.Migrate("20261130100000_AddCameraLensProtectors");

        var activePerson = new Person
        {
            FirstName = "Ali",
            LastName = "Ahmadi",
            PhoneNumber = "09120000010",
            Notes = "Active employee",
        };
        var inactivePerson = new Person
        {
            FirstName = "Sara",
            LastName = "Karimi",
            PhoneNumber = "09120000011",
            Notes = "Former employee",
        };
        var sellerPerson = new Person
        {
            FirstName = "Reza",
            LastName = "Supplier",
            PhoneNumber = "09120000012",
        };
        var customerPerson = new Person
        {
            FirstName = "Mina",
            LastName = "Buyer",
            PhoneNumber = "09120000013",
        };
        context.People.AddRange(activePerson, inactivePerson, sellerPerson, customerPerson);
        context.SaveChanges();

        var activeEmployee = new Employee
        {
            PersonId = activePerson.Id,
            SharePercent = 35,
            HireDate = new DateTime(2025, 4, 1, 0, 0, 0, DateTimeKind.Utc),
            IsActive = true,
            Notes = "Sales lead",
        };
        var inactiveEmployee = new Employee
        {
            PersonId = inactivePerson.Id,
            SharePercent = 0,
            HireDate = new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            IsActive = false,
            Notes = "Inactive staff",
        };
        context.Employees.AddRange(activeEmployee, inactiveEmployee);

        var manufacturer = new Manufacturer { Name = "Apple" };
        var category = new Category { Name = "Phone" };
        context.Manufacturers.Add(manufacturer);
        context.Categories.Add(category);
        context.SaveChanges();

        var model = new Model
        {
            ManufacturerId = manufacturer.Id,
            CategoryId = category.Id,
            Name = "iPhone 16 Pro",
            ModelNumber = "A3293",
        };
        context.Models.Add(model);
        context.SaveChanges();

        var product = new Product
        {
            ModelId = model.Id,
            Barcode = "BC-V030-001",
            Price = 85_000_000L,
        };
        context.Products.Add(product);
        context.SaveChanges();

        var phone = new Phone
        {
            ProductId = product.Id,
            IMEI1 = "123456789012345",
            IMEI2 = "123456789012346",
            SupportsDualSim = true,
            SupportsEsim = true,
            Notes = "Preserved across upgrade",
        };
        var seller = new Seller
        {
            PersonId = sellerPerson.Id,
            EntityType = SellerEntityType.Real,
        };
        var customer = new Customer
        {
            PersonId = customerPerson.Id,
            NationalId = "0011223344",
        };
        context.Phones.Add(phone);
        context.Sellers.Add(seller);
        context.Customers.Add(customer);
        context.SaveChanges();

        context.Transactions.Add(new Transaction
        {
            Date = new DateTime(2025, 5, 10, 12, 0, 0, DateTimeKind.Utc),
            SellerId = seller.Id,
            CustomerId = customer.Id,
            ProductId = product.Id,
            FinishedPrice = 84_500_000L,
            Direction = TransactionDirection.Sell,
        });
        context.SaveChanges();

        var migrateResult = DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance);
        Assert.True(
            migrateResult.Status is DatabaseMigrationStatus.UpToDate or DatabaseMigrationStatus.Upgraded);

        using var verifyContext = CreateContext(databaseFile);
        var created = DatabaseMigrator.EnsureCurrent(verifyContext, publishedLayout: true);
        Assert.False(created);
        Assert.Empty(verifyContext.Database.GetPendingMigrations());

        Assert.Equal(4, verifyContext.People.IgnoreQueryFilters().Count());
        Assert.Equal(2, verifyContext.Employees.IgnoreQueryFilters().Count());
        Assert.Single(verifyContext.Employees.Where(e => e.IsActive && e.SharePercent == 35));
        Assert.Single(verifyContext.Employees.Where(e => !e.IsActive && e.SharePercent == 0));
        Assert.Single(verifyContext.Products.Where(p => p.Barcode == "BC-V030-001" && p.Price == 85_000_000L));
        Assert.Single(verifyContext.Phones.Where(p => p.IMEI1 == "123456789012345" && p.Notes == "Preserved across upgrade"));
        Assert.Single(verifyContext.Transactions.Where(t => t.FinishedPrice == 84_500_000L && t.Direction == TransactionDirection.Sell));
    }

    [Fact]
    public void PreNullable_database_upgrades_cleanly_preserving_prices_and_allowing_null_prices()
    {
        var databaseFile = DatabaseFile();
        using var context = CreateContext(databaseFile);
        context.Database.Migrate("20261130100000_AddCameraLensProtectors");

        var person = new Person { FirstName = "Legacy", LastName = "Party", PhoneNumber = "09120000099" };
        context.People.Add(person);
        context.SaveChanges();
        var seller = new Seller { PersonId = person.Id, EntityType = SellerEntityType.Real };
        var customer = new Customer { PersonId = person.Id, NationalId = "1112223334" };
        var manufacturer = new Manufacturer { Name = "Apple" };
        var category = new Category { Name = "Charger" };
        context.Sellers.Add(seller);
        context.Customers.Add(customer);
        context.Manufacturers.Add(manufacturer);
        context.Categories.Add(category);
        context.SaveChanges();

        var model = new Model { ManufacturerId = manufacturer.Id, CategoryId = category.Id, Name = "20W USB-C" };
        context.Models.Add(model);
        context.SaveChanges();

        var pricedProduct = new Product { ModelId = model.Id, Barcode = "LEGACY-PRICED", Price = 75_000_000L };
        context.Products.Add(pricedProduct);
        context.SaveChanges();
        context.Transactions.Add(new Transaction
        {
            ProductId = pricedProduct.Id,
            SellerId = seller.Id,
            CustomerId = customer.Id,
            FinishedPrice = 65_000_000L,
            Date = new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc),
            Direction = TransactionDirection.Buy,
        });
        context.SaveChanges();

        var migrateResult = DatabaseMigrator.Migrate(context, databaseFile, NullLogger.Instance);
        Assert.Equal(DatabaseMigrationStatus.Upgraded, migrateResult.Status);
        Assert.NotNull(migrateResult.BackupPath);
        Assert.True(File.Exists(migrateResult.BackupPath));

        using var verifyContext = CreateContext(databaseFile);
        Assert.Empty(verifyContext.Database.GetPendingMigrations());
        Assert.Equal(0L, Scalar<long>(verifyContext, "SELECT \"notnull\" FROM pragma_table_info('Products') WHERE name = 'Price'"));
        Assert.Equal(0L, Scalar<long>(verifyContext, "SELECT \"notnull\" FROM pragma_table_info('Transactions') WHERE name = 'FinishedPrice'"));

        var preserved = verifyContext.Products.Single(p => p.Barcode == "LEGACY-PRICED");
        Assert.Equal(75_000_000L, preserved.Price);
        var preservedBuy = verifyContext.Transactions.Single(t => t.ProductId == preserved.Id);
        Assert.Equal(65_000_000L, preservedBuy.FinishedPrice);

        var unpricedProduct = new Product { ModelId = model.Id, Barcode = "POST-UPGRADE-NULL", Price = null };
        verifyContext.Products.Add(unpricedProduct);
        verifyContext.SaveChanges();
        verifyContext.Transactions.Add(new Transaction
        {
            ProductId = unpricedProduct.Id,
            SellerId = seller.Id,
            CustomerId = customer.Id,
            FinishedPrice = null,
            Date = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc),
            Direction = TransactionDirection.Buy,
        });
        verifyContext.SaveChanges();

        var reloaded = verifyContext.Products.AsNoTracking().Include(p => p.Transactions).Single(p => p.Id == unpricedProduct.Id);
        Assert.Null(reloaded.Price);
        Assert.Null(Assert.Single(reloaded.Transactions).FinishedPrice);
    }

    private AppDbContext CreateContext(string databaseFile)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={databaseFile};Pooling=False")
            .Options;
        return new AppDbContext(options);
    }

    private static long CurrentMigrationCount(AppDbContext context)
        => context.GetService<IMigrationsAssembly>().Migrations.Count;

    private string DatabaseFile()
        => Path.Combine(_directory, "MobileShop.db");

    private string[] BackupFiles()
        => Directory.GetFiles(_directory, "MobileShop.db.*.bak");

    private static T Scalar<T>(AppDbContext context, string sql)
    {
        var connection = context.Database.GetDbConnection();
        var wasClosed = connection.State == System.Data.ConnectionState.Closed;
        if (wasClosed)
        {
            connection.Open();
        }

        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return (T)Convert.ChangeType(command.ExecuteScalar()!, typeof(T));
        }
        finally
        {
            if (wasClosed)
            {
                connection.Close();
            }
        }
    }

    private static T Scalar<T>(Microsoft.Data.Sqlite.SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (T)Convert.ChangeType(command.ExecuteScalar()!, typeof(T));
    }

    public void Dispose()
    {
        foreach (var file in Directory.Exists(_directory)
                     ? Directory.GetFiles(_directory)
                     : Array.Empty<string>())
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
            }
        }

        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }

        GC.SuppressFinalize(this);
    }
}
