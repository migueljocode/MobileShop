namespace MobileShop.Tests.Services.DataServices.Dal;

public class ReportsDataServiceTests : RepoTestBase
{
    private readonly ReportsDataService _service;

    public ReportsDataServiceTests()
    {
        _service = new ReportsDataService(
            new BaseRepo<Transaction>(Context),
            new BaseRepo<Employee>(Context),
            NullLogger<ReportsDataService>.Instance);
    }

    private Seller AddSeller()
    {
        var person = new Person { FirstName = "Ali", LastName = "Zed", PhoneNumber = "09120000031" };
        Context.People.Add(person);
        Context.SaveChanges();

        var seller = new Seller { PersonId = person.Id, EntityType = SellerEntityType.Real };
        Context.Sellers.Add(seller);
        Context.SaveChanges();
        return seller;
    }

    private Customer AddCustomer()
    {
        var person = new Person { FirstName = "Sara", LastName = "Ahmadi", PhoneNumber = "09120000032" };
        Context.People.Add(person);
        Context.SaveChanges();

        var customer = new Customer { PersonId = person.Id, NationalId = "1234567891" };
        Context.Customers.Add(customer);
        Context.SaveChanges();
        return customer;
    }

    private Transaction AddTransaction(
        Product product,
        int sellerId,
        int customerId,
        TransactionDirection direction,
        DateTime date,
        long price)
    {
        var transaction = new Transaction
        {
            ProductId = product.Id,
            SellerId = sellerId,
            CustomerId = customerId,
            FinishedPrice = price,
            Date = date,
            Direction = direction,
        };
        Context.Transactions.Add(transaction);
        Context.SaveChanges();
        return transaction;
    }

    private Employee AddEmployee(string firstName, string lastName, bool isActive = true, int sharePercent = 0)
    {
        var person = new Person { FirstName = firstName, LastName = lastName, PhoneNumber = "09120000033" };
        Context.People.Add(person);
        Context.SaveChanges();

        var employee = new Employee { PersonId = person.Id, IsActive = isActive, SharePercent = sharePercent };
        Context.Employees.Add(employee);
        Context.SaveChanges();
        return employee;
    }

    [Fact]
    public async Task GetProfitLossRowsAsync_groups_by_product_with_buy_and_sell_sums()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var product = TestDataHelpers.CreateProduct(Context);

        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 3, 1), 300);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 3, 5), 500);

        var rows = await _service.GetProfitLossRowsAsync(null, null);

        var row = Assert.Single(rows);
        Assert.Equal(product.Id, row.ProductId);
        Assert.Equal(300, row.Bought);
        Assert.Equal(500, row.Sold);
        Assert.Equal(200, row.Profit);
    }

    [Fact]
    public async Task GetProfitLossTrendAsync_groups_transaction_net_by_month_and_date_range()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var product = TestDataHelpers.CreateProduct(Context);

        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 3, 3), 300);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 3, 8), 500);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 4, 2), 100);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 4, 12), 250);

        var rows = await _service.GetProfitLossTrendAsync(
            new DateTime(2024, 3, 1),
            new DateTime(2024, 4, 30),
            ProfitLossInterval.Month);

        Assert.Collection(rows,
            march =>
            {
                // March 2024 is in Jalali 1402/12 and 1403/01
                // 2024-03-01 is 1402/12/11, month start is 1402/12/01 = 2024-02-20
                Assert.Equal(new DateTime(2024, 2, 20), march.PeriodStart);
                Assert.Equal(200, march.Profit);
            },
            april =>
            {
                // April 2024 is in Jalali 1403/01
                // 2024-04-01 is 1403/01/12, month start is 1403/01/01 = 2024-03-21
                Assert.Equal(new DateTime(2024, 3, 20), april.PeriodStart);
                Assert.Equal(150, april.Profit);
            });
        Assert.Equal(350, rows.Sum(point => point.Profit));
        Assert.Equal(350, await _service.GetProfitLossTotalAsync(
            new DateTime(2024, 3, 1),
            new DateTime(2024, 4, 30)));
    }

    [Fact]
    public async Task GetProfitLossTrendAsync_groups_transactions_by_day_and_hour()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var product = TestDataHelpers.CreateProduct(Context);
        var firstHour = new DateTime(2024, 3, 5, 9, 15, 0);
        var secondHour = new DateTime(2024, 3, 5, 10, 45, 0);

        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, firstHour, 100);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, secondHour, 40);

        var hourlyRows = await _service.GetProfitLossTrendAsync(
            firstHour.Date,
            firstHour.Date,
            ProfitLossInterval.Hour);
        var dailyRows = await _service.GetProfitLossTrendAsync(
            firstHour.Date,
            firstHour.Date,
            ProfitLossInterval.Day);

        Assert.Collection(hourlyRows,
            hour =>
            {
                Assert.Equal(new DateTime(2024, 3, 5, 9, 0, 0), hour.PeriodStart);
                Assert.Equal(100, hour.Profit);
            },
            hour =>
            {
                Assert.Equal(new DateTime(2024, 3, 5, 10, 0, 0), hour.PeriodStart);
                Assert.Equal(-40, hour.Profit);
            });
        var day = Assert.Single(dailyRows);
        Assert.Equal(new DateTime(2024, 3, 5), day.PeriodStart);
        Assert.Equal(60, day.Profit);
    }

    [Fact]
    public async Task GetProfitLossTrendAsync_groups_week_by_monday()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var product = TestDataHelpers.CreateProduct(Context);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 3, 6), 100);

        var row = Assert.Single(await _service.GetProfitLossTrendAsync(
            new DateTime(2024, 3, 1),
            new DateTime(2024, 3, 31),
            ProfitLossInterval.Week));

        // March 6, 2024 is 1402/12/16 (Wednesday), Jalali week starts Saturday
                // Week start is 1402/12/11 = 2024-03-02 (Saturday)
                Assert.Equal(new DateTime(2024, 3, 2), row.PeriodStart);
        Assert.Equal(100, row.Profit);
    }

    [Fact]
    public async Task GetProfitLossTrendAsync_groups_all_history_by_year()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var product = TestDataHelpers.CreateProduct(Context);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 3, 6), 100);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 9, 12), 180);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2025, 2, 4), 50);

        var rows = await _service.GetProfitLossTrendAsync(
            new DateTime(2024, 1, 1),
            new DateTime(2025, 12, 31),
            ProfitLossInterval.Year);

        Assert.Collection(rows,
            year2024 =>
            {
                // 2024 is in Jalali 1402 (starts 2023-03-21) and 1403 (starts 2024-03-20)
                // 1402 year start = 2023-03-21
                Assert.Equal(new DateTime(2023, 3, 21), year2024.PeriodStart);
                Assert.Equal(-100, year2024.Profit);
            },
            year2025 =>
            {
                // 1403 year start = 2024-03-20
                Assert.Equal(new DateTime(2024, 3, 20), year2025.PeriodStart);
                Assert.Equal(230, year2025.Profit);
            });
    }

    [Fact]
    public async Task GetProfitLossRowsAsync_uses_glass_paid_price_from_inventory_buy_when_sold()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var product = TestDataHelpers.CreateProduct(Context);
        product.Price = 11;
        Context.SaveChanges();

        var glass = new Glass { ProductId = product.Id };
        Context.Glasses.Add(glass);
        Context.SaveChanges();

        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, DateTime.Today, 10);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, DateTime.Today, 20);

        var rows = await _service.GetProfitLossRowsAsync(null, null);

        var row = Assert.Single(rows);
        Assert.Equal(10, row.Bought);
        Assert.Equal(20, row.Sold);
        Assert.Equal(10, row.Profit);
        Assert.Equal(100, row.ProfitPercent);
    }

    [Fact]
    public async Task GetProfitLossRowsAsync_includes_glass_sale_recorded_through_transactions_service()
    {
        TestDataHelpers.SeedShopSentinels(Context);
        var seller = AddSeller();
        var customer = AddCustomer();
        var product = TestDataHelpers.CreateProduct(Context, 115_000);
        Context.Glasses.Add(new Glass { ProductId = product.Id });
        Context.SaveChanges();
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, DateTime.Now, 100_000);

        var transactionsService = new TransactionsDataService(
            new BaseRepo<Transaction>(Context),
            new BaseRepo<Seller>(Context),
            new BaseRepo<Customer>(Context),
            new BaseRepo<Person>(Context),
            new BaseRepo<Phone>(Context),
            new BaseRepo<AppleId>(Context),
            new BaseRepo<Product>(Context),
            Context,
            Mock.Of<IPdfGenerator>(),
            NullLogger<TransactionsDataService>.Instance);
        var sale = await transactionsService.RecordSellAsync(new SellInputModel
        {
            ProductId = product.Id,
            CustomerId = customer.Id,
            Price = 115_000,
            Date = DateTime.Now,
        });

        Assert.True(sale.Succeeded);
        var rows = await _service.GetProfitLossRowsAsync(DateTime.Today, DateTime.Today);

        var row = Assert.Single(rows);
        Assert.Equal(100_000, row.Bought);
        Assert.Equal(115_000, row.Sold);
        Assert.Equal(15_000, row.Profit);
    }

    [Fact]
    public async Task GetProfitLossRowsAsync_filters_inclusively_on_date()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var inside = TestDataHelpers.CreateProduct(Context);
        var before = TestDataHelpers.CreateProduct(Context);
        var after = TestDataHelpers.CreateProduct(Context);

        AddTransaction(inside, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 3, 10), 100);
        AddTransaction(before, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 2, 28), 900);
        AddTransaction(after, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 3, 12), 900);

        var rows = await _service.GetProfitLossRowsAsync(
            new DateTime(2024, 3, 1),
            new DateTime(2024, 3, 11));

        var row = Assert.Single(rows);
        Assert.Equal(inside.Id, row.ProductId);
        Assert.Equal(100, row.Sold);
    }

    [Fact]
    public async Task GetProfitLossRowsAsync_includes_purchase_cost_for_sale_in_range_when_buy_was_earlier()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var product = TestDataHelpers.CreateProduct(Context);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 2, 20), 300);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 3, 10), 500);

        var rows = await _service.GetProfitLossRowsAsync(
            new DateTime(2024, 3, 1),
            new DateTime(2024, 3, 31));

        var row = Assert.Single(rows);
        Assert.Equal(300, row.Bought);
        Assert.Equal(500, row.Sold);
        Assert.Equal(200, row.Profit);
    }

    [Fact]
    public async Task GetProfitLossTrendAsync_attributes_prior_purchase_cost_to_sale_period()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var product = TestDataHelpers.CreateProduct(Context);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 2, 20), 300);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 3, 10), 500);

        var rows = await _service.GetProfitLossTrendAsync(
            new DateTime(2024, 3, 1),
            new DateTime(2024, 3, 31),
            ProfitLossInterval.Day);

        var saleDay = Assert.Single(rows);
        Assert.Equal(new DateTime(2024, 3, 10), saleDay.PeriodStart);
        Assert.Equal(200, saleDay.Profit);
    }

    [Fact]
    public async Task GetProfitLossRowsAsync_returns_empty_for_range_without_transactions()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var product = TestDataHelpers.CreateProduct(Context);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 3, 10), 100);

        var rows = await _service.GetProfitLossRowsAsync(
            new DateTime(2025, 1, 1),
            new DateTime(2025, 12, 31));

        Assert.Empty(rows);
        Assert.Equal(0, await _service.GetProfitLossTotalAsync(
            new DateTime(2025, 1, 1),
            new DateTime(2025, 12, 31)));
    }

    [Fact]
    public async Task GetProfitLossTotalAsync_sums_sold_minus_bought_in_range()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var profitable = TestDataHelpers.CreateProduct(Context);
        var losing = TestDataHelpers.CreateProduct(Context);

        AddTransaction(profitable, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 4, 1), 100);
        AddTransaction(profitable, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 4, 2), 350);
        AddTransaction(losing, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 4, 3), 200);

        var total = await _service.GetProfitLossTotalAsync(new DateTime(2024, 4, 1), new DateTime(2024, 4, 30));

        Assert.Equal(50, total);
    }

    [Fact]
    public async Task GetEarliestTransactionDateAsync_returns_null_when_no_transactions()
    {
        Assert.Null(await _service.GetEarliestTransactionDateAsync());
    }

    [Fact]
    public async Task GetEarliestTransactionDateAsync_returns_date_only_of_earliest_transaction()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var product = TestDataHelpers.CreateProduct(Context);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 6, 15, 14, 30, 0), 100);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 7, 1, 9, 0, 0), 100);

        var earliest = await _service.GetEarliestTransactionDateAsync();

        Assert.NotNull(earliest);
        Assert.Equal(new DateTime(2024, 6, 15), earliest!.Value);
    }

    [Fact]
    public async Task GetDistributionRowsAsync_uses_each_active_employee_share_for_positive_profit()
    {
        var mikaeeil = AddEmployee("Mikaeeil", "Jorjany", sharePercent: 40);
        var anis = AddEmployee("Anis", "Sahabi", sharePercent: 50);

        var rows = await _service.GetDistributionRowsAsync(1000);

        Assert.Equal(3, rows.Count);
        Assert.Equal(400, rows.Single(row => row.EmployeeId == mikaeeil.Id).CalculatedAmount);
        Assert.Equal(500, rows.Single(row => row.EmployeeId == anis.Id).CalculatedAmount);

        var shop = rows.Single(row => row.EmployeeName == "Shop");
        Assert.Equal(100, shop.CalculatedAmount);
        Assert.Equal(10, shop.SharePercent);
        Assert.All(rows, row => Assert.False(row.IsLossPeriod));
    }

    [Fact]
    public async Task GetDistributionRowsAsync_reports_loss_period_with_zero_payouts()
    {
        AddEmployee("Mikaeeil", "Jorjany", sharePercent: 40);
        AddEmployee("Anis", "Sahabi", sharePercent: 50);

        var rows = await _service.GetDistributionRowsAsync(-250);

        Assert.Equal(3, rows.Count);
        Assert.All(rows, row => Assert.True(row.IsLossPeriod));
        Assert.Equal(-250, rows.Single(row => row.EmployeeName == "Shop").CalculatedAmount);
        Assert.Equal(0, rows.Single(row => row.EmployeeName == "Mikaeeil Jorjany").CalculatedAmount);
    }

    [Fact]
    public async Task GetDistributionRowsAsync_shop_row_takes_remainder_of_active_shares()
    {
        AddEmployee("Anis", "Sahabi", sharePercent: 50);

        var rows = await _service.GetDistributionRowsAsync(100);

        Assert.Equal(2, rows.Count);
        var shop = rows.Single(row => row.EmployeeName == "Shop");
        Assert.Equal(50, shop.SharePercent);
        Assert.Equal(50, shop.CalculatedAmount);
    }

    [Fact]
    public async Task GetDistributionRowsAsync_returns_single_shop_row_when_database_has_no_employees()
    {
        var rows = await _service.GetDistributionRowsAsync(0);

        var shop = Assert.Single(rows);
        Assert.Equal(0, shop.EmployeeId);
        Assert.Equal(100, shop.SharePercent);
        Assert.Equal(0, shop.CalculatedAmount);
        Assert.True(shop.IsLossPeriod);
    }

    [Fact]
    public async Task GetEarliestTransactionDateAsync_ignores_soft_deleted_transactions()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var product = TestDataHelpers.CreateProduct(Context);

        var deleted = AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 1, 1), 50);
        deleted.IsDeleted = true;
        Context.SaveChanges();

        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 5, 20), 50);

        var earliest = await _service.GetEarliestTransactionDateAsync();

        Assert.NotNull(earliest);
        Assert.Equal(new DateTime(2024, 5, 20), earliest!.Value);
    }

    [Fact]
    public async Task GetDistributionRowsAsync_ignores_inactive_employee_share()
    {
        AddEmployee("Mikaeeil", "Jorjany", isActive: false, sharePercent: 40);
        AddEmployee("Anis", "Sahabi", sharePercent: 50);

        var rows = await _service.GetDistributionRowsAsync(100);

        Assert.DoesNotContain(rows, row => row.EmployeeName == "Mikaeeil Jorjany");
        Assert.Equal(50, rows.Single(row => row.EmployeeName == "Shop").SharePercent);
    }

    [Fact]
    public async Task GetProfitLossRowsAsync_handles_large_rial_profit_exactly()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var product = TestDataHelpers.CreateProduct(Context);

        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2026, 3, 1), 3_000_000_000L);
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2026, 3, 5), 5_000_000_000L);

        var rows = await _service.GetProfitLossRowsAsync(null, null);
        var row = Assert.Single(rows);

        Assert.Equal(3_000_000_000L, row.Bought);
        Assert.Equal(5_000_000_000L, row.Sold);
        Assert.Equal(2_000_000_000L, row.Profit);
        Assert.Equal(Math.Round(200m / 3m, 12), Math.Round(row.ProfitPercent, 12));
        Assert.Equal(2_000_000_000L, await _service.GetProfitLossTotalAsync(null, null));
    }

    [Fact]
    public async Task UpdateEmployeeSharesAsync_persists_posted_values()
    {
        var mikaeeil = AddEmployee("Mikaeeil", "Jorjany", sharePercent: 40);
        var anis = AddEmployee("Anis", "Sahabi", sharePercent: 50);

        var result = await _service.UpdateEmployeeSharesAsync(new List<EmployeeShareInput>
        {
            new() { EmployeeId = mikaeeil.Id, SharePercent = 30 },
            new() { EmployeeId = anis.Id, SharePercent = 60 },
        });

        Assert.True(result.Success);
        Context.ChangeTracker.Clear();
        Assert.Equal(30, Context.Employees.Single(e => e.Id == mikaeeil.Id).SharePercent);
        Assert.Equal(60, Context.Employees.Single(e => e.Id == anis.Id).SharePercent);
    }

    [Fact]
    public async Task UpdateEmployeeSharesAsync_allows_total_of_exactly_100()
    {
        var mikaeeil = AddEmployee("Mikaeeil", "Jorjany", sharePercent: 40);
        var anis = AddEmployee("Anis", "Sahabi", sharePercent: 50);

        var result = await _service.UpdateEmployeeSharesAsync(new List<EmployeeShareInput>
        {
            new() { EmployeeId = mikaeeil.Id, SharePercent = 60 },
            new() { EmployeeId = anis.Id, SharePercent = 40 },
        });

        Assert.True(result.Success);
    }

    [Fact]
    public async Task UpdateEmployeeSharesAsync_rejects_total_above_100_and_leaves_database_unchanged()
    {
        var mikaeeil = AddEmployee("Mikaeeil", "Jorjany", sharePercent: 40);
        var anis = AddEmployee("Anis", "Sahabi", sharePercent: 50);

        var result = await _service.UpdateEmployeeSharesAsync(new List<EmployeeShareInput>
        {
            new() { EmployeeId = mikaeeil.Id, SharePercent = 51 },
        });

        Assert.False(result.Success);
        Assert.Equal("Total share is 101%; it cannot exceed 100%.", result.Error);
        Context.ChangeTracker.Clear();
        Assert.Equal(40, Context.Employees.Single(e => e.Id == mikaeeil.Id).SharePercent);
        Assert.Equal(50, Context.Employees.Single(e => e.Id == anis.Id).SharePercent);
    }

    [Fact]
    public async Task UpdateEmployeeSharesAsync_checks_subset_against_stored_values_of_others()
    {
        var mikaeeil = AddEmployee("Mikaeeil", "Jorjany", sharePercent: 40);
        AddEmployee("Anis", "Sahabi", sharePercent: 50);
        var ali = AddEmployee("Ali", "Rezaei", sharePercent: 0);

        var result = await _service.UpdateEmployeeSharesAsync(new List<EmployeeShareInput>
        {
            new() { EmployeeId = ali.Id, SharePercent = 20 },
        });

        Assert.False(result.Success);
        Assert.Equal("Total share is 110%; it cannot exceed 100%.", result.Error);
        Context.ChangeTracker.Clear();
        Assert.Equal(40, Context.Employees.Single(e => e.Id == mikaeeil.Id).SharePercent);
    }

    [Fact]
    public async Task UpdateEmployeeSharesAsync_rejects_inactive_or_unknown_employee()
    {
        var inactive = AddEmployee("Mikaeeil", "Jorjany", isActive: false, sharePercent: 40);

        var inactiveResult = await _service.UpdateEmployeeSharesAsync(new List<EmployeeShareInput>
        {
            new() { EmployeeId = inactive.Id, SharePercent = 10 },
        });
        var unknownResult = await _service.UpdateEmployeeSharesAsync(new List<EmployeeShareInput>
        {
            new() { EmployeeId = 9999, SharePercent = 10 },
        });

        Assert.False(inactiveResult.Success);
        Assert.False(unknownResult.Success);
    }

    [Fact]
    public async Task UpdateEmployeeSharesAsync_rejects_duplicate_employee()
    {
        var anis = AddEmployee("Anis", "Sahabi", sharePercent: 50);

        var result = await _service.UpdateEmployeeSharesAsync(new List<EmployeeShareInput>
        {
            new() { EmployeeId = anis.Id, SharePercent = 10 },
            new() { EmployeeId = anis.Id, SharePercent = 20 },
        });

        Assert.False(result.Success);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task UpdateEmployeeSharesAsync_rejects_percent_outside_zero_to_hundred(int share)
    {
        var anis = AddEmployee("Anis", "Sahabi", sharePercent: 50);

        var result = await _service.UpdateEmployeeSharesAsync(new List<EmployeeShareInput>
        {
            new() { EmployeeId = anis.Id, SharePercent = share },
        });

        Assert.False(result.Success);
    }

    [Fact]
    public async Task UpdateEmployeeSharesAsync_rejects_empty_submission()
    {
        var result = await _service.UpdateEmployeeSharesAsync(new List<EmployeeShareInput>());

        Assert.False(result.Success);
    }

    [Fact]
    public async Task GetActiveEmployeeSharesAsync_excludes_inactive_and_deleted_and_orders_like_report()
    {
        AddEmployee("Anis", "Sahabi", sharePercent: 50);
        AddEmployee("Mikaeeil", "Jorjany", sharePercent: 40);
        AddEmployee("Inactive", "Person", isActive: false, sharePercent: 60);
        var deleted = AddEmployee("Deleted", "Person", sharePercent: 30);
        deleted.IsDeleted = true;
        Context.SaveChanges();

        var shares = await _service.GetActiveEmployeeSharesAsync();

        Assert.Equal(new[] { "Anis Sahabi", "Mikaeeil Jorjany" }, shares.Select(share => share.Name));
        Assert.Equal(new[] { 50, 40 }, shares.Select(share => share.SharePercent));
    }

    [Fact]
    public async Task UpdateEmployeeSharesAsync_is_reflected_in_distribution_immediately()
    {
        var mikaeeil = AddEmployee("Mikaeeil", "Jorjany", sharePercent: 40);
        AddEmployee("Anis", "Sahabi", sharePercent: 50);

        await _service.UpdateEmployeeSharesAsync(new List<EmployeeShareInput>
        {
            new() { EmployeeId = mikaeeil.Id, SharePercent = 30 },
        });
        var rows = await _service.GetDistributionRowsAsync(1000);

        Assert.Equal(300, rows.Single(row => row.EmployeeId == mikaeeil.Id).CalculatedAmount);
        Assert.Equal(20, rows.Single(row => row.EmployeeName == "Shop").SharePercent);
    }

    [Fact]
    public async Task GetProfitLossRowsAsync_and_total_leave_out_a_soft_deleted_product()
    {
        var seller = AddSeller();
        var customer = AddCustomer();
        var kept = TestDataHelpers.CreateProduct(Context);
        var removed = TestDataHelpers.CreateProduct(Context);
        AddTransaction(kept, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2025, 2, 1), 100);
        AddTransaction(kept, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2025, 2, 2), 350);
        AddTransaction(removed, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2025, 2, 3), 200);
        AddTransaction(removed, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2025, 2, 4), 500);

        Assert.Equal(2, (await _service.GetProfitLossRowsAsync(null, null)).Count);
        Assert.Equal(550, await _service.GetProfitLossTotalAsync(null, null));

        removed.IsDeleted = true;
        Context.SaveChanges();

        var remaining = Assert.Single(await _service.GetProfitLossRowsAsync(null, null));
        Assert.Equal(kept.Id, remaining.ProductId);
        Assert.Equal(250, await _service.GetProfitLossTotalAsync(null, null));
    }
}
