
namespace MobileShop.Tests.Services.DataServices.Dal;

public class TransactionsDataServiceTests : RepoTestBase
{
    private readonly TransactionsDataService _service;
    private readonly FakePdfGenerator _pdfGenerator = new();

    private sealed class FakePdfGenerator : IPdfGenerator
    {
        public byte[] Generate(InvoiceViewModel model) => [1, 2, 3];

        public TransactionFactorViewModel? LastFactor { get; private set; }

        public AppleIdFactorViewModel? LastAppleIdFactor { get; private set; }

        public byte[] GenerateTransactionFactor(TransactionFactorViewModel model)
        {
            LastFactor = model;
            return [4, 5, 6];
        }

        public byte[] GenerateAppleIdFactor(AppleIdFactorViewModel model)
        {
            LastAppleIdFactor = model;
            return [7, 8, 9];
        }
    }

    public TransactionsDataServiceTests()
    {
        _service = new TransactionsDataService(
            new BaseRepo<Transaction>(Context),
            new BaseRepo<Seller>(Context),
            new BaseRepo<Customer>(Context),
            new BaseRepo<Person>(Context),
            new BaseRepo<Phone>(Context),
            new BaseRepo<AppleId>(Context),
            new BaseRepo<Product>(Context),
            Context,
            _pdfGenerator,
            NullLogger<TransactionsDataService>.Instance);
    }

    private Seller AddSeller(string firstName, string lastName)
    {
        var person = new Person { FirstName = firstName, LastName = lastName, PhoneNumber = "09120000001" };
        Context.People.Add(person);
        Context.SaveChanges();

        var seller = new Seller { PersonId = person.Id, EntityType = SellerEntityType.Real };
        Context.Sellers.Add(seller);
        Context.SaveChanges();
        return seller;
    }

    private Customer AddCustomer(string firstName, string lastName)
    {
        var person = new Person { FirstName = firstName, LastName = lastName, PhoneNumber = "09120000002" };
        Context.People.Add(person);
        Context.SaveChanges();

        var customer = new Customer { PersonId = person.Id, NationalId = Guid.NewGuid().ToString("N")[..10] };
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
        long price = 100)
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

    [Fact]
    public async Task GetListAsync_filters_by_direction_and_orders_by_date()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        var product2 = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");

        var older = AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 1, 1));
        var newer = AddTransaction(product2, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 6, 1));

        var allDesc = await _service.GetListAsync("all", 50, false);
        Assert.Equal(2, allDesc.Count);
        Assert.Equal(newer.Id, allDesc[0].Id);
        Assert.Equal(older.Id, allDesc[1].Id);

        var allAsc = await _service.GetListAsync("all", 50, true);
        Assert.Equal(older.Id, allAsc[0].Id);

        var buyOnly = await _service.GetListAsync("buy", 50, false);
        Assert.Single(buyOnly);
        Assert.Equal(older.Id, buyOnly[0].Id);

        var sellOnly = await _service.GetListAsync("sell", 50, false);
        Assert.Single(sellOnly);
        Assert.Equal(newer.Id, sellOnly[0].Id);
    }

    [Fact]
    public async Task GetListAsync_sorts_by_price_in_both_directions()
    {
        var product1 = TestDataHelpers.CreateProduct(Context);
        var product2 = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");

        var low = AddTransaction(product1, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 1, 1), 100);
        var high = AddTransaction(product2, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 1, 2), 900);

        var ascending = await _service.GetListAsync("all", 50, true, "price");
        var descending = await _service.GetListAsync("all", 50, false, "price");

        Assert.Equal([low.Id, high.Id], ascending.Select(row => row.Id));
        Assert.Equal([high.Id, low.Id], descending.Select(row => row.Id));
    }

    [Fact]
    public async Task GetListAsync_sorts_by_product_in_both_directions()
    {
        var product1 = TestDataHelpers.CreateProduct(Context);
        var product2 = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        AddTransaction(product1, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 1, 1));
        AddTransaction(product2, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 1, 2));

        var rows = await _service.GetListAsync("all", 50, true, "product");
        var expected = rows.OrderBy(row => row.ProductLabel, StringComparer.OrdinalIgnoreCase).Select(row => row.Id).ToList();

        Assert.Equal(expected, rows.Select(row => row.Id));
        var descending = await _service.GetListAsync("all", 50, false, "product");
        Assert.Equal(expected.AsEnumerable().Reverse(), descending.Select(row => row.Id));
    }

    [Fact]
    public async Task GetListAsync_labels_the_seller_of_every_sale_as_zone_mobile_and_keeps_purchase_sellers()
    {
        var purchased = TestDataHelpers.CreateProduct(Context);
        var sold = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        var buy = AddTransaction(purchased, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 1, 1));
        var sell = AddTransaction(sold, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 1, 2));

        var rows = await _service.GetListAsync("all", 50, true);

        Assert.Equal("Ali Zed", rows.Single(row => row.Id == buy.Id).SellerLabel);
        Assert.Equal(ShopLabels.ZoneMobile, rows.Single(row => row.Id == sell.Id).SellerLabel);
    }

    [Fact]
    public async Task GetListAsync_sorts_by_seller_in_both_directions()
    {
        var product1 = TestDataHelpers.CreateProduct(Context);
        var product2 = TestDataHelpers.CreateProduct(Context);
        var seller1 = AddSeller("Ali", "Zed");
        var seller2 = AddSeller("Behnam", "Ahmadi");
        var customer = AddCustomer("Sara", "Ahmadi");
        AddTransaction(product1, seller1.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 1, 1));
        AddTransaction(product2, seller2.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 1, 2));

        var ascending = await _service.GetListAsync("all", 50, true, "seller");
        var descending = await _service.GetListAsync("all", 50, false, "seller");

        Assert.Equal(
            ascending.OrderBy(row => row.SellerLabel, StringComparer.OrdinalIgnoreCase).Select(row => row.Id),
            ascending.Select(row => row.Id));
        Assert.Equal(
            ascending.Select(row => row.Id).Reverse(),
            descending.Select(row => row.Id));
    }

    [Fact]
    public async Task GetListAsync_sorts_by_customer_in_both_directions()
    {
        var product1 = TestDataHelpers.CreateProduct(Context);
        var product2 = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer1 = AddCustomer("Sara", "Ahmadi");
        var customer2 = AddCustomer("Zara", "Ahmadi");
        AddTransaction(product1, seller.Id, customer1.Id, TransactionDirection.Buy, new DateTime(2024, 1, 1));
        AddTransaction(product2, seller.Id, customer2.Id, TransactionDirection.Sell, new DateTime(2024, 1, 2));

        var ascending = await _service.GetListAsync("all", 50, true, "customer");
        var descending = await _service.GetListAsync("all", 50, false, "customer");

        Assert.Equal(
            ascending.OrderBy(row => row.CustomerLabel, StringComparer.OrdinalIgnoreCase).Select(row => row.Id),
            ascending.Select(row => row.Id));
        Assert.Equal(
            ascending.Select(row => row.Id).Reverse(),
            descending.Select(row => row.Id));
    }

    [Fact]
    public async Task GetListAsync_filters_by_customer_and_inclusive_date_range()
    {
        var product1 = TestDataHelpers.CreateProduct(Context);
        var product2 = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Seller");
        var customer1 = AddCustomer("Sara", "Customer");
        var customer2 = AddCustomer("Zara", "Customer");
        var from = new DateTime(2026, 5, 1);
        var to = new DateTime(2026, 5, 31);
        var matching = AddTransaction(product1, seller.Id, customer1.Id, TransactionDirection.Sell, from.AddDays(1));
        AddTransaction(product2, seller.Id, customer2.Id, TransactionDirection.Sell, from.AddDays(2));
        AddTransaction(product2, seller.Id, customer1.Id, TransactionDirection.Sell, to.AddDays(1));

        var rows = await _service.GetListAsync("all", 50, false, customerId: customer1.Id, fromDate: from, toDate: to);

        var row = Assert.Single(rows);
        Assert.Equal(matching.Id, row.Id);
        Assert.Equal(customer1.Id, row.CustomerId);
    }

    [Fact]
    public async Task GetListAsync_unknown_sort_falls_back_to_date()
    {
        var product1 = TestDataHelpers.CreateProduct(Context);
        var product2 = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        var older = AddTransaction(product1, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 1, 1));
        var newer = AddTransaction(product2, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 6, 1));

        var rows = await _service.GetListAsync("all", 50, false, "bogus");

        Assert.Equal([newer.Id, older.Id], rows.Select(row => row.Id));
    }

    [Fact]
    public async Task GetListAsync_clamps_take_to_at_least_one()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, DateTime.UtcNow);

        var rows = await _service.GetListAsync("all", 0, false);

        Assert.Single(rows);
    }

    [Fact]
    public async Task GetDetailsAsync_projects_transaction_and_returns_null_for_unknown_id()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        var transaction = AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 3, 2));

        var details = await _service.GetDetailsAsync(transaction.Id);

        Assert.NotNull(details);
        Assert.Equal(TransactionDirection.Sell, details!.Direction);
        Assert.Equal(ShopLabels.ZoneMobile, details.SellerLabel);
        Assert.Equal("Sara Ahmadi", details.CustomerLabel);

        Assert.Null(await _service.GetDetailsAsync(999));
    }

    [Fact]
    public async Task GetDetailsAsync_labels_the_buyer_of_a_purchase_as_ZoneMobile()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        var transaction = AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2024, 3, 2));

        var details = await _service.GetDetailsAsync(transaction.Id);

        Assert.NotNull(details);
        Assert.Equal("Ali Zed", details!.SellerLabel);
        Assert.Equal(ShopLabels.ZoneMobile, details.CustomerLabel);
    }

    [Fact]
    public async Task GetListAsync_labels_the_buyer_of_a_purchase_as_ZoneMobile()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, DateTime.UtcNow);

        var rows = await _service.GetListAsync("all", 0, false);

        var row = Assert.Single(rows);
        Assert.Equal("Ali Zed", row.SellerLabel);
        Assert.Equal(ShopLabels.ZoneMobile, row.CustomerLabel);
    }

    [Fact]
    public async Task GetSellersAsync_and_GetCustomersAsync_return_party_options()
    {
        AddSeller("Ali", "Zed");
        AddCustomer("Sara", "Ahmadi");

        var sellers = await _service.GetSellersAsync();
        var customers = await _service.GetCustomersAsync();

        Assert.Single(sellers);
        Assert.Equal("Ali Zed", sellers[0].Label);
        Assert.Single(customers);
        Assert.Equal("Sara Ahmadi", customers[0].Label);
    }

    [Fact]
    public async Task GetTransactionFactorPdfAsync_returns_null_for_unknown_id()
    {
        Assert.Null(await _service.GetTransactionFactorPdfAsync(999));
    }

    [Fact]
    public async Task GetTransactionFactorPdfAsync_returns_bytes_for_existing_transaction()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        var transaction = AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, DateTime.UtcNow);

        var bytes = await _service.GetTransactionFactorPdfAsync(transaction.Id);

        Assert.NotNull(bytes);
        Assert.Equal(new byte[] { 4, 5, 6 }, bytes);
    }

    [Fact]
    public async Task GetAppleIdFactorPdfAsync_returns_null_for_unknown_id()
    {
        Assert.Null(await _service.GetAppleIdFactorPdfAsync(999));
        Assert.Null(_pdfGenerator.LastAppleIdFactor);
    }

    [Fact]
    public async Task GetAppleIdFactorPdfAsync_returns_null_for_sale_of_a_non_apple_id_product()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        var transaction = AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, DateTime.UtcNow);

        Assert.Null(await _service.GetAppleIdFactorPdfAsync(transaction.Id));
        Assert.Null(_pdfGenerator.LastAppleIdFactor);
    }

    [Fact]
    public async Task GetAppleIdFactorPdfAsync_returns_null_for_a_purchase_of_an_apple_id()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        AddAppleId(product);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        var transaction = AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, DateTime.UtcNow);

        Assert.Null(await _service.GetAppleIdFactorPdfAsync(transaction.Id));
        Assert.Null(_pdfGenerator.LastAppleIdFactor);
    }

    [Fact]
    public async Task GetAppleIdFactorPdfAsync_renders_credentials_and_customer_of_the_sale()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        AddAppleId(product);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        var date = new DateTime(2026, 11, 2, 14, 30, 0);
        var transaction = AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, date);

        var bytes = await _service.GetAppleIdFactorPdfAsync(transaction.Id);

        Assert.Equal(new byte[] { 7, 8, 9 }, bytes);
        var factor = Assert.IsType<AppleIdFactorViewModel>(_pdfGenerator.LastAppleIdFactor);
        Assert.Equal("Sara Ahmadi", factor.CustomerName);
        Assert.Equal("09120000002", factor.CustomerPhone);
        Assert.Equal(date, factor.Date);
        Assert.Equal("customer@example.com", factor.Email);
        Assert.Equal("secret-pass", factor.Password);
        Assert.Equal("Sara", factor.SecurityAnswer1);
        Assert.Null(factor.SecurityAnswer2);
        Assert.Equal("handle with care", factor.Notes);
    }

    private void AddAppleId(Product product)
    {
        Context.AppleIds.Add(new AppleId
        {
            ProductId = product.Id,
            Email = "customer@example.com",
            Password = "secret-pass",
            SecurityAnswer1 = "Sara",
            Notes = "handle with care",
        });
        Context.SaveChanges();
    }

    [Fact]
    public async Task RecordSellAsync_persists_with_shop_seller_and_rejects_duplicate_sell()
    {
        TestDataHelpers.SeedShopSentinels(Context);
        var product = TestDataHelpers.CreateProduct(Context);
        var customer = AddCustomer("Sara", "Ahmadi");
        var before = DateTime.Now;

        var result = await _service.RecordSellAsync(new SellInputModel
        {
            ProductId = product.Id,
            CustomerId = customer.Id,
            Price = 400,
        });
        var after = DateTime.Now;

        Assert.True(result.Succeeded);
        var transaction = Context.Transactions.Single(t => t.Id == result.EntityId);
        Assert.Equal(TransactionDirection.Sell, transaction.Direction);
        var shopSellerId = Context.Sellers.Single(seller =>
            seller.PersonNavigation.FirstName == "Zone" && seller.PersonNavigation.LastName == "Mobile").Id;
        Assert.Equal(shopSellerId, transaction.SellerId);
        Assert.Equal(customer.Id, transaction.CustomerId);
        Assert.InRange(transaction.Date, before, after);

        var duplicate = await _service.RecordSellAsync(new SellInputModel
        {
            ProductId = product.Id,
            CustomerId = customer.Id,
            Price = 500,
        });

        Assert.False(duplicate.Succeeded);
        Assert.Equal("The sale could not be recorded. Check the product and price.", duplicate.Message);
    }

    [Fact]
    public async Task RecordSellAsync_fails_with_actionable_message_when_ZoneMobile_person_missing()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        var customer = AddCustomer("Sara", "Ahmadi");

        var result = await _service.RecordSellAsync(new SellInputModel
        {
            ProductId = product.Id,
            CustomerId = customer.Id,
            Price = 400,
        });

        Assert.False(result.Succeeded);
        Assert.Contains("Zone Mobile", result.Message);
        Assert.Contains("People", result.Message);
        Assert.DoesNotContain(Context.Transactions, transaction => transaction.Direction == TransactionDirection.Sell);
    }

    [Fact]
    public async Task RecordSellAsync_rejects_negative_price()
    {
        TestDataHelpers.SeedShopSentinels(Context);
        var product = TestDataHelpers.CreateProduct(Context);
        var customer = AddCustomer("Sara", "Ahmadi");

        var result = await _service.RecordSellAsync(new SellInputModel
        {
            ProductId = product.Id,
            CustomerId = customer.Id,
            Price = -1,
        });

        Assert.False(result.Succeeded);
        Assert.Empty(Context.Transactions);
    }

    [Fact]
    public async Task RecordSellAsync_rejects_a_future_sale_date()
    {
        TestDataHelpers.SeedShopSentinels(Context);
        var product = TestDataHelpers.CreateProduct(Context);
        var customer = AddCustomer("Sara", "Ahmadi");

        var result = await _service.RecordSellAsync(new SellInputModel
        {
            ProductId = product.Id,
            CustomerId = customer.Id,
            Price = 115_000,
            Date = DateTime.Today.AddMonths(1),
        });

        Assert.False(result.Succeeded);
        Assert.Equal("The sale date cannot be in the future.", result.Message);
        Assert.Equal(nameof(SellInputModel.Date), result.ErrorField);
        Assert.Empty(Context.Transactions);
    }

    [Fact]
    public async Task RecordSellAsync_accepts_today_and_backdated_sale_dates()
    {
        TestDataHelpers.SeedShopSentinels(Context);
        var todaysProduct = TestDataHelpers.CreateProduct(Context);
        var earlierProduct = TestDataHelpers.CreateProduct(Context);
        var customer = AddCustomer("Sara", "Ahmadi");

        var todayResult = await _service.RecordSellAsync(new SellInputModel
        {
            ProductId = todaysProduct.Id,
            CustomerId = customer.Id,
            Price = 115_000,
            Date = DateTime.Today.AddHours(23),
        });
        var earlierResult = await _service.RecordSellAsync(new SellInputModel
        {
            ProductId = earlierProduct.Id,
            CustomerId = customer.Id,
            Price = 100_000,
            Date = DateTime.Today.AddDays(-3),
        });

        Assert.True(todayResult.Succeeded);
        Assert.True(earlierResult.Succeeded);
        Assert.Equal(2, Context.Transactions.Count());
        Assert.Equal(DateTime.Today.AddHours(23),
            Context.Transactions.Single(t => t.Id == todayResult.EntityId).Date);
        Assert.Equal(DateTime.Today.AddDays(-3),
            Context.Transactions.Single(t => t.Id == earlierResult.EntityId).Date);
    }

    [Fact]
    public async Task SearchSelectableProductsAsync_filters_by_direction_and_query()
    {
        var phoneProduct = TestDataHelpers.CreateProduct(Context);
        var appleIdProduct = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        var phoneImei = TestDataHelpers.GenerateImei();
        var appleEmail = "apple@example.com";

        Context.Phones.Add(new Phone { ProductId = phoneProduct.Id, IMEI1 = phoneImei });
        Context.AppleIds.Add(new AppleId { ProductId = appleIdProduct.Id, Email = appleEmail });
        Context.SaveChanges();

        AddTransaction(phoneProduct, seller.Id, customer.Id, TransactionDirection.Buy, DateTime.UtcNow);
        AddTransaction(appleIdProduct, seller.Id, customer.Id, TransactionDirection.Sell, DateTime.UtcNow);

        var buyResults = await _service.SearchSelectableProductsAsync(TransactionDirection.Buy, appleEmail);
        var sellResults = await _service.SearchSelectableProductsAsync(TransactionDirection.Sell, phoneImei[6..]);
        var typeResults = await _service.SearchSelectableProductsAsync(TransactionDirection.Buy, "apple id");

        Assert.Single(buyResults);
        Assert.Equal(appleIdProduct.Id, buyResults[0].ProductId);
        Assert.Single(sellResults);
        Assert.Equal(phoneProduct.Id, sellResults[0].ProductId);
        Assert.Single(typeResults);
        Assert.Equal("Apple ID", typeResults[0].Type);
    }

    [Fact]
    public async Task SearchSelectableProductsAsync_matches_name_identifier_color_and_part_number_case_insensitively()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();

        var color = new Color { Name = "Midnight Blue" };
        Context.Colors.Add(color);
        Context.SaveChanges();
        var partNumber = new PartNumber { ModelId = product.ModelId, Code = "PART-ABC" };
        Context.PartNumbers.Add(partNumber);
        Context.SaveChanges();

        var phone = Context.Phones.Single();
        phone.ProductNavigation.ColorId = color.Id;
        phone.PartNumberId = partNumber.Id;
        Context.SaveChanges();

        var name = await _service.SearchSelectableProductsAsync(TransactionDirection.Buy, "model-");
        var identifier = await _service.SearchSelectableProductsAsync(TransactionDirection.Buy, phone.IMEI1[..6]);
        var colorResult = await _service.SearchSelectableProductsAsync(TransactionDirection.Buy, "midnight blue");
        var partResult = await _service.SearchSelectableProductsAsync(TransactionDirection.Buy, "part-abc");

        Assert.Single(name);
        Assert.Single(identifier);
        Assert.Single(colorResult);
        Assert.Single(partResult);
    }

    [Fact]
    public async Task SearchSelectableProductsAsync_returns_first_results_for_empty_query_and_honors_take()
    {
        var product1 = TestDataHelpers.CreateProduct(Context);
        var product2 = TestDataHelpers.CreateProduct(Context);
        Context.Phones.Add(new Phone { ProductId = product1.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.Phones.Add(new Phone { ProductId = product2.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();

        var all = await _service.SearchSelectableProductsAsync(TransactionDirection.Buy, null);
        var limited = await _service.SearchSelectableProductsAsync(TransactionDirection.Buy, " ", 1);

        Assert.Equal(2, all.Count);
        Assert.Single(limited);
        Assert.Equal(all[0].EntityId, limited[0].EntityId);
    }

    [Fact]
    public async Task SearchSelectableProductsAsync_filters_by_type_manufacturer_and_model()
    {
        var manufacturerA = new Manufacturer { Name = "Acme" };
        var manufacturerB = new Manufacturer { Name = "Other" };
        var phoneCategory = new Category { Name = "Phone" };
        Context.Manufacturers.AddRange(manufacturerA, manufacturerB);
        Context.Categories.Add(phoneCategory);
        Context.SaveChanges();

        var modelA1 = new Model { ManufacturerId = manufacturerA.Id, CategoryId = phoneCategory.Id, Name = "Model A1" };
        var modelA2 = new Model { ManufacturerId = manufacturerA.Id, CategoryId = phoneCategory.Id, Name = "Model A2" };
        var modelB = new Model { ManufacturerId = manufacturerB.Id, CategoryId = phoneCategory.Id, Name = "Model B" };
        Context.Models.AddRange(modelA1, modelA2, modelB);
        Context.SaveChanges();

        var products = new[]
        {
            new Product { ModelId = modelA1.Id, Barcode = "PHONE-A1", Price = 100 },
            new Product { ModelId = modelA2.Id, Barcode = "PHONE-A2", Price = 200 },
            new Product { ModelId = modelB.Id, Barcode = "PHONE-B", Price = 300 },
        };
        Context.Products.AddRange(products);
        Context.SaveChanges();
        Context.Phones.AddRange(
            new Phone { ProductId = products[0].Id, IMEI1 = TestDataHelpers.GenerateImei() },
            new Phone { ProductId = products[1].Id, IMEI1 = TestDataHelpers.GenerateImei() },
            new Phone { ProductId = products[2].Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();

        var manufacturerRows = await _service.SearchSelectableProductsAsync(
            TransactionDirection.Buy, null, type: "Phone", manufacturerId: manufacturerA.Id);
        var modelRows = await _service.SearchSelectableProductsAsync(
            TransactionDirection.Buy, null, type: "Phone", manufacturerId: manufacturerA.Id, modelId: modelA2.Id);

        Assert.Equal(2, manufacturerRows.Count);
        var selected = Assert.Single(modelRows);
        Assert.Equal(products[1].Id, selected.ProductId);
        Assert.Equal(manufacturerA.Id, selected.ManufacturerId);
        Assert.Equal("Acme", selected.ManufacturerName);
        Assert.Equal(modelA2.Id, selected.ModelId);
        Assert.Equal("Model A2", selected.ModelName);
    }

    [Fact]
    public async Task GetSelectableProductsAsync_returns_unsold_phones_and_apple_ids_ordered_by_name()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        var appleIdProduct = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");

        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.AppleIds.Add(new AppleId { ProductId = appleIdProduct.Id, Email = "a@b.c" });
        Context.SaveChanges();

        var selectable = await _service.GetSelectableProductsAsync(TransactionDirection.Buy);

        Assert.Equal(2, selectable.Count);
        Assert.Contains(selectable, row => row.ProductId == product.Id);
        Assert.Contains(selectable, row => row.ProductId == appleIdProduct.Id);

        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, DateTime.UtcNow);
        var afterSell = await _service.GetSelectableProductsAsync(TransactionDirection.Sell);
        Assert.DoesNotContain(afterSell, row => row.ProductId == product.Id);
    }
    [Fact]
    public async Task GetSelectableProductsAsync_returns_unsold_new_devices()
    {
        var manufacturer = new Manufacturer { Name = "Test" }; Context.Manufacturers.Add(manufacturer); var categories = new[] { new Category { Name = "Tablet" }, new Category { Name = "SmartWatch" }, new Category { Name = "Laptop" } }; Context.Categories.AddRange(categories); Context.SaveChanges(); var models = categories.Select((c, i) => new Model { ManufacturerId = manufacturer.Id, CategoryId = c.Id, Name = $"Device {i}" }).ToArray(); Context.Models.AddRange(models); Context.SaveChanges();
        var cpu = new Cpu { Name = "CPU" }; var gpu = new Gpu { Name = "GPU" }; Context.Cpus.Add(cpu); Context.Gpus.Add(gpu); Context.SaveChanges();
        Context.Tablets.Add(new Tablet { ProductNavigation = new Product { ModelId = models[0].Id, Barcode = "T1", Price = 100 } }); Context.SmartWatches.Add(new SmartWatch { ProductNavigation = new Product { ModelId = models[1].Id, Barcode = "W1", Price = 200 } }); Context.Laptops.Add(new Laptop { ProductNavigation = new Product { ModelId = models[2].Id, Barcode = "L1", Price = 300 }, CpuId = cpu.Id, GpuId = gpu.Id, DisplaySize = 15.6m }); Context.SaveChanges();
        var rows = await _service.GetSelectableProductsAsync(TransactionDirection.Buy); Assert.Contains(rows, r => r.Type == "Tablet"); Assert.Contains(rows, r => r.Type == "Smart Watch"); Assert.Contains(rows, r => r.Type == "Laptop");
    }

    [Fact]
    public async Task GetSelectableProductsAsync_returns_accessory_profiles()
    {
        var manufacturer = new Manufacturer { Name = "Accessory Co" };
        var category = new Category { Name = "Cable" };
        Context.Manufacturers.Add(manufacturer);
        Context.Categories.Add(category);
        Context.SaveChanges();
        var model = new Model { ManufacturerId = manufacturer.Id, CategoryId = category.Id, Name = "USB-C Cable" };
        Context.Models.Add(model);
        Context.SaveChanges();
        var product = new Product { ModelId = model.Id, Barcode = "CABLE01", Price = 1000, CableProfile = new Cable { Connector1Id = ConnectorTestData.UsbC, Connector2Id = ConnectorTestData.UsbC, Length = 1 } };
        Context.Products.Add(product);
        Context.SaveChanges();

        var rows = await _service.GetSelectableProductsAsync(TransactionDirection.Buy);

        var row = Assert.Single(rows, r => r.ProductId == product.Id);
        Assert.Equal("Cable", row.Type);
        Assert.Equal(1000, row.SuggestedPrice);

        var seller = AddSeller("Cable", "Seller");
        var customer = AddCustomer("Cable", "Buyer");
        var tx = AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, DateTime.Today, 1000);
        Context.ChangeTracker.Clear();

        var invoice = await _service.GetInvoiceAsync(tx.Id);
        Assert.NotNull(invoice);
        Assert.Contains(("Connectors", "USB-C to USB-C"), invoice!.ProductExtras);
    }

    [Fact]
    public async Task GetSelectableProductsAsync_uses_stored_finished_price_as_sell_suggestion()
    {
        var product = TestDataHelpers.CreateProduct(Context, 1_250);
        Context.Phones.Add(new Phone { ProductId = product.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.SaveChanges();

        var rows = await _service.GetSelectableProductsAsync(TransactionDirection.Sell);

        var row = Assert.Single(rows, item => item.ProductId == product.Id);
        Assert.Equal(1_250, row.SuggestedPrice);
    }

    private Product AddTwinProduct(Product template, int? colorId = null)
    {
        var twin = new Product
        {
            Price = template.Price,
            ModelId = template.ModelId,
            ColorId = colorId,
            Barcode = Guid.NewGuid().ToString("N")[..12],
        };
        Context.Products.Add(twin);
        Context.SaveChanges();
        return twin;
    }

    [Fact]
    public async Task GenerateListFactorPdfAsync_merges_identical_specs_into_one_line()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        var twin = AddTwinProduct(product);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 1, 1), 500);
        AddTransaction(twin, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 1, 2), 500);

        await _service.GenerateListFactorPdfAsync("all", 50, true, []);

        var line = Assert.Single(_pdfGenerator.LastFactor!.Lines);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(1_000, line.PaidAmount);
    }

    [Fact]
    public async Task GenerateListFactorPdfAsync_keeps_different_colours_on_separate_lines()
    {
        var blue = new Color { Name = "Blue" };
        var green = new Color { Name = "Green" };
        Context.Colors.AddRange(blue, green);
        Context.SaveChanges();

        var product = TestDataHelpers.CreateProduct(Context);
        product.ColorId = blue.Id;
        Context.SaveChanges();
        var twin = AddTwinProduct(product, green.Id);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 1, 1), 500);
        AddTransaction(twin, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 1, 2), 500);

        await _service.GenerateListFactorPdfAsync("all", 50, true, []);

        var lines = _pdfGenerator.LastFactor!.Lines;
        Assert.Equal(2, lines.Count);
        Assert.All(lines, line => Assert.Equal(1, line.Quantity));
        Assert.EndsWith("Blue", lines[0].ProductText);
        Assert.EndsWith("Green", lines[1].ProductText);
    }

    [Fact]
    public async Task GetTransactionFactorPdfAsync_fills_the_row_with_the_product_spec_key()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        var transaction = AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2024, 1, 1));

        await _service.GetTransactionFactorPdfAsync(transaction.Id);

        var row = Assert.Single(_pdfGenerator.LastFactor!.Rows);
        Assert.Equal(product.ToSpecKey(), row.SpecKey);
    }

    [Fact]
    public async Task GetSelectableProductsAsync_includes_unsold_headphones_with_color_and_excludes_sold()
    {
        var manufacturer = new Manufacturer { Name = "Sony" };
        var category = new Category { Name = "Headphone" };
        var color = new Color { Name = "Midnight Black" };
        Context.Manufacturers.Add(manufacturer);
        Context.Categories.Add(category);
        Context.Colors.Add(color);
        Context.SaveChanges();

        var model = new Model { ManufacturerId = manufacturer.Id, CategoryId = category.Id, Name = "WH-1000XM5" };
        Context.Models.Add(model);
        Context.SaveChanges();

        var unsold = new Product
        {
            ModelId = model.Id,
            ColorId = color.Id,
            Barcode = "HP-UNSOLD",
            Price = 15_000_000,
            HeadphoneProfile = new Headphone
            {
                Kind = HeadphoneKind.OverEar,
                Connection = HeadphoneConnection.WiredAndWireless,
                NoiseCancelling = true,
                ConnectorId = ConnectorTestData.Jack35,
                HasMicrophone = true,
            },
        };
        var sold = new Product
        {
            ModelId = model.Id,
            Barcode = "HP-SOLD",
            Price = 15_000_000,
            HeadphoneProfile = new Headphone
            {
                Kind = HeadphoneKind.OverEar,
                Connection = HeadphoneConnection.Wireless,
                NoiseCancelling = false,
            },
        };
        Context.Products.AddRange(unsold, sold);
        Context.SaveChanges();

        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        AddTransaction(sold, seller.Id, customer.Id, TransactionDirection.Sell, DateTime.Today, 15_000_000);

        var rows = await _service.GetSelectableProductsAsync(TransactionDirection.Sell);
        var row = Assert.Single(rows, r => r.Type == "Headphone");
        Assert.Equal(unsold.Id, row.ProductId);
        Assert.Equal("Midnight Black", row.Color);
        Assert.Equal(15_000_000, row.SuggestedPrice);
        Assert.DoesNotContain(rows, r => r.ProductId == sold.Id);
    }

    [Fact]
    public async Task GetInvoiceAsync_includes_headphone_extras_and_skips_unset_optional_fields()
    {
        var manufacturer = new Manufacturer { Name = "Apple" };
        var category = new Category { Name = "Headphone" };
        Context.Manufacturers.AddRange(manufacturer);
        Context.Categories.Add(category);
        Context.SaveChanges();

        var model = new Model { ManufacturerId = manufacturer.Id, CategoryId = category.Id, Name = "AirPods Pro" };
        Context.Models.Add(model);
        Context.SaveChanges();

        var full = new Product
        {
            ModelId = model.Id,
            Barcode = "HP-FULL",
            Price = 10_000_000,
            HeadphoneProfile = new Headphone
            {
                Kind = HeadphoneKind.Earbuds,
                Connection = HeadphoneConnection.Wireless,
                NoiseCancelling = true,
                ConnectorId = ConnectorTestData.UsbC,
                HasMicrophone = true,
                Notes = "Sealed box",
            },
        };
        var minimal = new Product
        {
            ModelId = model.Id,
            Barcode = "HP-MIN",
            Price = 8_000_000,
            HeadphoneProfile = new Headphone
            {
                Kind = HeadphoneKind.Headset,
                Connection = HeadphoneConnection.Wired,
                NoiseCancelling = false,
                ConnectorId = null,
                HasMicrophone = null,
            },
        };
        Context.Products.AddRange(full, minimal);
        Context.SaveChanges();

        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        var txFull = AddTransaction(full, seller.Id, customer.Id, TransactionDirection.Sell, DateTime.Today, 10_000_000);
        var txMinimal = AddTransaction(minimal, seller.Id, customer.Id, TransactionDirection.Sell, DateTime.Today, 8_000_000);

        var fullInvoice = await _service.GetInvoiceAsync(txFull.Id);
        Assert.NotNull(fullInvoice);
        Assert.Contains(("Kind", "Earbuds"), fullInvoice!.ProductExtras);
        Assert.Contains(("Connection", "Wireless"), fullInvoice.ProductExtras);
        Assert.Contains(("Noise cancelling", "Yes"), fullInvoice.ProductExtras);
        Assert.Contains(("Connector", "USB-C"), fullInvoice.ProductExtras);
        Assert.Contains(("Microphone", "Yes"), fullInvoice.ProductExtras);
        Assert.Contains(("Notes", "Sealed box"), fullInvoice.ProductExtras);

        var minimalInvoice = await _service.GetInvoiceAsync(txMinimal.Id);
        Assert.NotNull(minimalInvoice);
        Assert.Contains(("Kind", "Headset"), minimalInvoice!.ProductExtras);
        Assert.Contains(("Connection", "Wired"), minimalInvoice.ProductExtras);
        Assert.Contains(("Noise cancelling", "No"), minimalInvoice.ProductExtras);
        Assert.DoesNotContain(minimalInvoice.ProductExtras, pair => pair.Label == "Connector");
        Assert.DoesNotContain(minimalInvoice.ProductExtras, pair => pair.Label == "Microphone");
        Assert.DoesNotContain(minimalInvoice.ProductExtras, pair => pair.Label == "Notes");
    }

    [Fact]
    public async Task GetSelectableProductsAsync_RecordSellAsync_and_GetInvoiceAsync_support_camera_lens_protector()
    {
        TestDataHelpers.SeedShopSentinels(Context);
        var manufacturer = new Manufacturer { Name = "Spigen" };
        var category = new Category { Name = "CameraLensProtector" };
        var phoneCategory = new Category { Name = "Phone" };
        Context.Manufacturers.Add(manufacturer);
        Context.Categories.AddRange(category, phoneCategory);
        Context.SaveChanges();

        var phoneModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = phoneCategory.Id, Name = "iPhone 16" };
        var protectorModel = new Model { ManufacturerId = manufacturer.Id, CategoryId = category.Id, Name = "iPhone 16 Camera Lens Protector" };
        Context.Models.AddRange(phoneModel, protectorModel);
        Context.SaveChanges();

        var withNotes = new Product
        {
            ModelId = protectorModel.Id,
            Barcode = "CLP-001",
            Price = 750_000,
            CameraLensProtectorProfile = new CameraLensProtector
            {
                Notes = "Titanium ring",
                ModelFits = [new CameraLensProtectorModelFit { ModelId = phoneModel.Id }],
            },
        };
        var withoutNotes = new Product
        {
            ModelId = protectorModel.Id,
            Barcode = "CLP-002",
            Price = 750_000,
            CameraLensProtectorProfile = new CameraLensProtector
            {
                Notes = "   ",
                ModelFits = [new CameraLensProtectorModelFit { ModelId = phoneModel.Id }],
            },
        };
        Context.Products.AddRange(withNotes, withoutNotes);
        Context.SaveChanges();

        var selectable = await _service.GetSelectableProductsAsync(TransactionDirection.Sell);
        Assert.Contains(selectable, r => r.ProductId == withNotes.Id && r.Type == "Camera Lens Protector");
        Assert.Contains(selectable, r => r.ProductId == withoutNotes.Id && r.Type == "Camera Lens Protector");

        var customer = AddCustomer("Reza", "Karimi");
        var sellResult = await _service.RecordSellAsync(new SellInputModel
        {
            ProductId = withNotes.Id,
            CustomerId = customer.Id,
            Price = 750_000,
        });
        Assert.True(sellResult.Succeeded);

        var afterSell = await _service.GetSelectableProductsAsync(TransactionDirection.Sell);
        Assert.DoesNotContain(afterSell, r => r.ProductId == withNotes.Id);
        Assert.Contains(afterSell, r => r.ProductId == withoutNotes.Id);

        Context.ChangeTracker.Clear();
        var pdf = await _service.GetTransactionFactorPdfAsync(sellResult.EntityId!.Value);
        Assert.NotNull(pdf);
        var factorRow = Assert.Single(_pdfGenerator.LastFactor!.Rows);
        Assert.Equal(withNotes.ToSpecKey(), factorRow.SpecKey);

        var invoiceWithNotes = await _service.GetInvoiceAsync(sellResult.EntityId.Value);
        Assert.NotNull(invoiceWithNotes);
        Assert.Contains(("Notes", "Titanium ring"), invoiceWithNotes!.ProductExtras);

        var seller = AddSeller("Ali", "Zed");
        var txMinimal = AddTransaction(withoutNotes, seller.Id, customer.Id, TransactionDirection.Sell, DateTime.Today, 750_000);
        Context.ChangeTracker.Clear();
        var invoiceWithoutNotes = await _service.GetInvoiceAsync(txMinimal.Id);
        Assert.NotNull(invoiceWithoutNotes);
        Assert.DoesNotContain(invoiceWithoutNotes!.ProductExtras, pair => pair.Label == "Notes");
    }

    [Fact]
    public async Task GetListAsync_and_GetDetailsAsync_omit_the_transactions_of_a_soft_deleted_product()
    {
        var product = TestDataHelpers.CreateProduct(Context);
        var seller = AddSeller("Ali", "Zed");
        var customer = AddCustomer("Sara", "Ahmadi");
        AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Buy, new DateTime(2025, 1, 1), 100);
        var sell = AddTransaction(product, seller.Id, customer.Id, TransactionDirection.Sell, new DateTime(2025, 1, 2), 200);

        Assert.Equal(2, (await _service.GetListAsync("all", 50, false)).Count);
        Assert.NotNull(await _service.GetDetailsAsync(sell.Id));

        product.IsDeleted = true;
        Context.SaveChanges();

        Assert.Empty(await _service.GetListAsync("all", 50, false));
        Assert.Null(await _service.GetDetailsAsync(sell.Id));
        Assert.Null(await _service.GetTransactionFactorPdfAsync(sell.Id));
    }

    [Fact]
    public async Task Unpriced_products_are_excluded_from_sell_selection_and_rejected_until_priced()
    {
        TestDataHelpers.SeedShopSentinels(Context);
        var customer = AddCustomer("Sara", "Ahmadi");

        var phoneCategory = new Category { Name = "Phone" };
        var cableCategory = new Category { Name = "Cable" };
        var glassCategory = new Category { Name = "Glass" };
        var appleIdCategory = new Category { Name = "AppleId" };
        var apple = new Manufacturer { Name = "Apple" };
        Context.Categories.AddRange(phoneCategory, cableCategory, glassCategory, appleIdCategory);
        Context.Manufacturers.Add(apple);
        await Context.SaveChangesAsync();

        var phoneModel = new Model { ManufacturerId = apple.Id, CategoryId = phoneCategory.Id, Name = "iPhone 16" };
        var cableModel = new Model { ManufacturerId = apple.Id, CategoryId = cableCategory.Id, Name = "USB-C Cable" };
        var glassModel = new Model { ManufacturerId = apple.Id, CategoryId = glassCategory.Id, Name = "iPhone 16 Glass" };
        var appleIdModel = new Model { ManufacturerId = apple.Id, CategoryId = appleIdCategory.Id, Name = "iPhone" };
        Context.Models.AddRange(phoneModel, cableModel, glassModel, appleIdModel);
        await Context.SaveChangesAsync();

        var unpricedPhone = new Product { ModelId = phoneModel.Id, Barcode = "UNPRICED-P", Price = null };
        var unpricedCable = new Product { ModelId = cableModel.Id, Barcode = "UNPRICED-C", Price = null };
        var unpricedGlass = new Product { ModelId = glassModel.Id, Barcode = "UNPRICED-G", Price = null };
        var unpricedAppleId = new Product { ModelId = appleIdModel.Id, Barcode = "UNPRICED-A", Price = null };
        var zeroPricedPhone = new Product { ModelId = phoneModel.Id, Barcode = "ZERO-P", Price = 0 };
        Context.Products.AddRange(unpricedPhone, unpricedCable, unpricedGlass, unpricedAppleId, zeroPricedPhone);
        await Context.SaveChangesAsync();

        Context.Phones.AddRange(
            new Phone { ProductId = unpricedPhone.Id, IMEI1 = TestDataHelpers.GenerateImei() },
            new Phone { ProductId = zeroPricedPhone.Id, IMEI1 = TestDataHelpers.GenerateImei() });
        Context.Cables.Add(new Cable { ProductId = unpricedCable.Id, Connector1Id = ConnectorTestData.UsbC, Connector2Id = ConnectorTestData.UsbC, Length = 1m });
        Context.Glasses.Add(new Glass { ProductId = unpricedGlass.Id });
        Context.AppleIds.Add(new AppleId { ProductId = unpricedAppleId.Id, Email = "unpriced-sell@example.com", Password = "Password123!" });
        await Context.SaveChangesAsync();

        var buySelectable = await _service.GetSelectableProductsAsync(TransactionDirection.Buy);
        Assert.Contains(buySelectable, r => r.ProductId == unpricedPhone.Id);

        var sellSelectable = await _service.GetSelectableProductsAsync(TransactionDirection.Sell);
        Assert.DoesNotContain(sellSelectable, r => r.ProductId == unpricedPhone.Id);
        Assert.DoesNotContain(sellSelectable, r => r.ProductId == unpricedCable.Id);
        Assert.DoesNotContain(sellSelectable, r => r.ProductId == unpricedGlass.Id);
        Assert.DoesNotContain(sellSelectable, r => r.ProductId == unpricedAppleId.Id);
        var zeroRow = Assert.Single(sellSelectable, r => r.ProductId == zeroPricedPhone.Id);
        Assert.Equal(0L, zeroRow.SuggestedPrice);

        var nullPriceReject = await _service.RecordSellAsync(new SellInputModel
        {
            ProductId = zeroPricedPhone.Id,
            CustomerId = customer.Id,
            Price = null,
        });
        Assert.False(nullPriceReject.Succeeded);
        Assert.Equal("Finished price is required.", nullPriceReject.Message);
        Assert.Equal(nameof(SellInputModel.Price), nullPriceReject.ErrorField);

        var unpricedReject = await _service.RecordSellAsync(new SellInputModel
        {
            ProductId = unpricedPhone.Id,
            CustomerId = customer.Id,
            Price = 5_000_000,
        });
        Assert.False(unpricedReject.Succeeded);
        Assert.Equal("This product has no price yet. Edit the product to set a finished price before selling.", unpricedReject.Message);
        Assert.Equal(nameof(SellInputModel.ProductId), unpricedReject.ErrorField);

        // Setting FinishedPrice (even 0) unlocks selling; clearing it back to null blocks selling again
        var productsService = new ProductsDataService(
            new BaseRepo<Phone>(Context),
            new BaseRepo<AppleId>(Context),
            new BaseRepo<Seller>(Context),
            new BaseRepo<Customer>(Context),
            new BaseRepo<Person>(Context),
            new BaseRepo<Manufacturer>(Context),
            new BaseRepo<Model>(Context),
            new BaseRepo<Category>(Context),
            new BaseRepo<MobileShop.Models.Entities.Color>(Context),
            new BaseRepo<Guarantee>(Context),
            new BaseRepo<Transaction>(Context),
            new BaseRepo<PartNumber>(Context),
            new BaseRepo<Product>(Context),
            new BaseRepo<StorageCapacity>(Context),
            new BaseRepo<Cpu>(Context),
            new BaseRepo<Gpu>(Context),
            new BaseRepo<Connector>(Context),
            NullLogger<ProductsDataService>.Instance);

        var setPrice = await productsService.UpdateProductAsync(new EditProductInputModel
        {
            ProductId = unpricedCable.Id,
            Type = "Cable",
            Identifier = unpricedCable.Barcode,
            Connector1Id = ConnectorTestData.UsbC,
            Connector2Id = ConnectorTestData.UsbC,
            CableLength = 1m,
            FinishedPrice = 450_000,
        });
        Assert.True(setPrice.Succeeded);

        var sellAfterPrice = await _service.GetSelectableProductsAsync(TransactionDirection.Sell);
        Assert.Contains(sellAfterPrice, r => r.ProductId == unpricedCable.Id && r.SuggestedPrice == 450_000);

        var clearPrice = await productsService.UpdateProductAsync(new EditProductInputModel
        {
            ProductId = unpricedCable.Id,
            Type = "Cable",
            Identifier = unpricedCable.Barcode,
            Connector1Id = ConnectorTestData.UsbC,
            Connector2Id = ConnectorTestData.UsbC,
            CableLength = 1m,
            FinishedPrice = null,
        });
        Assert.True(clearPrice.Succeeded);
        Assert.DoesNotContain(await _service.GetSelectableProductsAsync(TransactionDirection.Sell), r => r.ProductId == unpricedCable.Id);

        var sellZero = await _service.RecordSellAsync(new SellInputModel
        {
            ProductId = zeroPricedPhone.Id,
            CustomerId = customer.Id,
            Price = 0,
        });
        Assert.True(sellZero.Succeeded);
    }
}
