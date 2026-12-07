
namespace MobileShop.Tests.Services.DataServices.Dal;

public class PeopleDataServiceTests : RepoTestBase
{
    private readonly PeopleDataService _service;

    public PeopleDataServiceTests()
    {
        _service = new PeopleDataService(
            new BaseRepo<Customer>(Context),
            new BaseRepo<Seller>(Context),
            new BaseRepo<Product>(Context),
            NullLogger<PeopleDataService>.Instance);
    }

    private Customer AddCustomer(string firstName, string lastName, string phone, string nationalId)
    {
        var person = new Person { FirstName = firstName, LastName = lastName, PhoneNumber = phone };
        Context.People.Add(person);
        Context.SaveChanges();

        var customer = new Customer { PersonId = person.Id, NationalId = nationalId };
        Context.Customers.Add(customer);
        Context.SaveChanges();
        return customer;
    }

    private Seller AddSeller(string firstName, string lastName, string phone, SellerEntityType entityType = SellerEntityType.Real)
    {
        var person = new Person { FirstName = firstName, LastName = lastName, PhoneNumber = phone };
        Context.People.Add(person);
        Context.SaveChanges();

        var seller = new Seller { PersonId = person.Id, EntityType = entityType };
        Context.Sellers.Add(seller);
        Context.SaveChanges();
        return seller;
    }

    private void SeedTransaction(int productId, int sellerId, int customerId, TransactionDirection direction)
    {
        Context.Transactions.Add(new Transaction
        {
            ProductId = productId,
            SellerId = sellerId,
            CustomerId = customerId,
            FinishedPrice = 100,
            Date = DateTime.UtcNow,
            Direction = direction,
        });
        Context.SaveChanges();
    }

    /// <summary>Seeds a transaction and marks it soft-deleted.</summary>
    private Transaction SeedSoftDeletedTransaction(
        int productId,
        int sellerId,
        int customerId,
        TransactionDirection direction)
    {
        var transaction = new Transaction
        {
            ProductId = productId,
            SellerId = sellerId,
            CustomerId = customerId,
            FinishedPrice = 100,
            Date = DateTime.UtcNow,
            Direction = direction,
        };
        Context.Transactions.Add(transaction);
        Context.SaveChanges();

        transaction.IsDeleted = true;
        Context.SaveChanges();
        return transaction;
    }


    [Fact]
    public async Task SearchCustomersAsync_matches_name_phone_and_national_id_case_insensitively()
    {
        var ali = AddCustomer("Ali", "Rezaei", "09120000001", "1000000001");
        var sara = AddCustomer("Sara", "Ahmadi", "09120000002", "2000000002");

        var byName = await _service.SearchCustomersAsync("REZA");
        Assert.Equal(ali.Id, Assert.Single(byName).Id);

        var byPhone = await _service.SearchCustomersAsync("000002");
        Assert.Equal(sara.Id, Assert.Single(byPhone).Id);

        var byNationalId = await _service.SearchCustomersAsync("00000001");
        Assert.Equal(ali.Id, Assert.Single(byNationalId).Id);
    }

    [Fact]
    public async Task SearchSellersAsync_matches_name_and_phone_but_not_customer_only_fields()
    {
        var ali = AddSeller("Ali", "Zed", "09120000003");
        var sara = AddSeller("Sara", "Ahmadi", "09120000004");

        var byName = await _service.SearchSellersAsync("ALI Z");
        Assert.Equal(ali.Id, Assert.Single(byName).Id);

        var byPhone = await _service.SearchSellersAsync("000004");
        Assert.Equal(sara.Id, Assert.Single(byPhone).Id);
    }

    [Fact]
    public async Task SearchPeopleAsync_limits_results_and_empty_query_returns_first_names()
    {
        AddCustomer("Charlie", "C", "09120000005", "3000000005");
        AddCustomer("Alice", "A", "09120000006", "3000000006");
        AddCustomer("Bob", "B", "09120000007", "3000000007");

        var limited = await _service.SearchCustomersAsync(null, 2);
        Assert.Equal(2, limited.Count);
        Assert.Equal("Alice A", limited[0].Label);
        Assert.Equal("Bob B", limited[1].Label);

        var empty = await _service.SearchCustomersAsync("   ", 2);
        Assert.Equal(2, empty.Count);
        Assert.Equal("Alice A", empty[0].Label);
        Assert.Equal("Bob B", empty[1].Label);
    }

    [Fact]
    public async Task GetCustomerRowsAsync_sorts_by_name_phone_and_count_with_invalid_sort_fallback()
    {
        AddCustomer("Ali", "Zed", "09120000003", "1000000001");
        var sara = AddCustomer("Sara", "Ahmadi", "09120000001", "1000000002");
        var aliId = Context.Customers.Single(c => c.NationalId == "1000000001").Id;

        var sellerPerson = new Person { FirstName = "Shop", LastName = "Seller", PhoneNumber = "09120000009" };
        Context.People.Add(sellerPerson);
        Context.SaveChanges();
        var seller = new Seller { PersonId = sellerPerson.Id, EntityType = SellerEntityType.Real };
        Context.Sellers.Add(seller);
        Context.SaveChanges();

        var product = TestDataHelpers.CreateProduct(Context);
        SeedTransaction(product.Id, seller.Id, sara.Id, TransactionDirection.Sell);

        var byName = await _service.GetCustomerRowsAsync("Name", true);
        Assert.Equal("Ali Zed", byName[0].Name);
        Assert.Equal("Sara Ahmadi", byName[1].Name);

        var byNameDesc = await _service.GetCustomerRowsAsync("Name", false);
        Assert.Equal("Sara Ahmadi", byNameDesc[0].Name);

        var byPhone = await _service.GetCustomerRowsAsync("Phone", true);
        Assert.Equal("09120000001", byPhone[0].PhoneNumber);

        var byCountDesc = await _service.GetCustomerRowsAsync("Count", false);
        Assert.Equal(sara.Id, byCountDesc[0].Id);
        Assert.Equal(1, byCountDesc[0].PurchasedCount);
        Assert.Equal(0, byCountDesc.Single(r => r.Id == aliId).PurchasedCount);

        var invalid = await _service.GetCustomerRowsAsync("Bogus", true);
        Assert.Equal("Ali Zed", invalid[0].Name);
    }

    [Fact]
    public async Task GetSellerRowsAsync_sorts_by_name_phone_and_count_with_invalid_sort_fallback()
    {
        AddSeller("Ali", "Zed", "09120000003");
        var sara = AddSeller("Sara", "Ahmadi", "09120000001");
        var aliId = Context.Sellers.Single(s => s.PersonNavigation.FirstName == "Ali").Id;

        var customerPerson = new Person { FirstName = "Shop", LastName = "Customer", PhoneNumber = "09120000010" };
        Context.People.Add(customerPerson);
        Context.SaveChanges();
        var customer = new Customer { PersonId = customerPerson.Id, NationalId = "1000000003" };
        Context.Customers.Add(customer);
        Context.SaveChanges();

        var product = TestDataHelpers.CreateProduct(Context);
        SeedTransaction(product.Id, sara.Id, customer.Id, TransactionDirection.Buy);

        var byName = await _service.GetSellerRowsAsync("Name", true);
        Assert.Equal("Ali Zed", byName[0].Name);

        var byPhone = await _service.GetSellerRowsAsync("Phone", true);
        Assert.Equal("09120000001", byPhone[0].PhoneNumber);

        var byCountDesc = await _service.GetSellerRowsAsync("Count", false);
        Assert.Equal(sara.Id, byCountDesc[0].Id);
        Assert.Equal(1, byCountDesc[0].SoldCount);
        Assert.Equal(0, byCountDesc.Single(r => r.Id == aliId).SoldCount);

        var invalid = await _service.GetSellerRowsAsync("Bogus", true);
        Assert.Equal("Ali Zed", invalid[0].Name);
    }

    [Fact]
    public async Task GetCustomerDetailsAsync_returns_header_with_empty_products_for_known_id()
    {
        var customer = AddCustomer("Ali", "Rezaei", "09120000001", "1000000001");
        Assert.True(customer.Id > 0);

        var details = await _service.GetCustomerDetailsAsync(customer.Id);

        Assert.NotNull(details);
        Assert.Equal("Ali Rezaei", details!.Name);
        Assert.Equal("09120000001", details.PhoneNumber);
        Assert.Equal("1000000001", details.NationalId);
        Assert.NotNull(details.Products);
        Assert.Empty(details.Products);
    }

    [Fact]
    public async Task GetCustomerDetailsAsync_returns_null_for_unknown_id()
    {
        var details = await _service.GetCustomerDetailsAsync(999);

        Assert.Null(details);
    }

    [Fact]
    public async Task GetCustomerDetailsAsync_returns_purchased_sell_direction_products_only()
    {
        var customer = AddCustomer("Ali", "Rezaei", "09120000001", "1000000001");
        var other = AddCustomer("Sara", "Ahmadi", "09120000002", "1000000002");
        var sellerPerson = new Person { FirstName = "Shop", LastName = "Seller", PhoneNumber = "09120000009" };
        Context.People.Add(sellerPerson);
        Context.SaveChanges();
        var seller = new Seller { PersonId = sellerPerson.Id, EntityType = SellerEntityType.Real };
        Context.Sellers.Add(seller);
        Context.SaveChanges();

        var purchased = TestDataHelpers.CreateProduct(Context);
        var notPurchased = TestDataHelpers.CreateProduct(Context);

        // purchased: Sell transaction for this customer
        SeedTransaction(purchased.Id, seller.Id, customer.Id, TransactionDirection.Sell);
        // same product, but a Buy transaction (shop bought from seller) — must not count for the customer
        SeedTransaction(purchased.Id, seller.Id, 1, TransactionDirection.Buy);
        // another customer's purchase — must not leak into this customer's rows
        SeedTransaction(notPurchased.Id, seller.Id, other.Id, TransactionDirection.Sell);

        var details = await _service.GetCustomerDetailsAsync(customer.Id);

        Assert.NotNull(details);
        Assert.Single(details!.Products);
        var row = details.Products[0];
        Assert.Equal(purchased.Id, row.ProductId);
        Assert.Equal(purchased.Id, row.EntityId);
        Assert.Equal(purchased.Barcode, row.Identifier);
        Assert.True(row.IsSold);
        Assert.False(row.IsSecondHand);
    }

    [Fact]
    public async Task GetCustomerDetailsAsync_returns_empty_products_when_no_sell_transactions()
    {
        var customer = AddCustomer("Ali", "Rezaei", "09120000001", "1000000001");

        var details = await _service.GetCustomerDetailsAsync(customer.Id);

        Assert.NotNull(details);
        Assert.Empty(details!.Products);
    }

    [Fact]
    public async Task GetSellerDetailsAsync_returns_header_with_empty_products_for_known_id()
    {
        var seller = AddSeller("Sara", "Karimi", "09120000002", SellerEntityType.Legal);

        var details = await _service.GetSellerDetailsAsync(seller.Id);

        Assert.NotNull(details);
        Assert.Equal("Sara Karimi", details!.Name);
        Assert.Equal("09120000002", details.PhoneNumber);
        Assert.Equal("Legal", details.EntityType);
        Assert.NotNull(details.Products);
        Assert.Empty(details.Products);
    }

    [Fact]
    public async Task GetSellerDetailsAsync_returns_null_for_unknown_id()
    {
        var details = await _service.GetSellerDetailsAsync(999);

        Assert.Null(details);
    }

    [Fact]
    public async Task GetSellerDetailsAsync_returns_supplied_buy_direction_products_only()
    {
        var seller = AddSeller("Sara", "Karimi", "09120000002");
        var otherSeller = AddSeller("Ali", "Zed", "09120000003");
        var customerPerson = new Person { FirstName = "Shop", LastName = "Customer", PhoneNumber = "09120000010" };
        Context.People.Add(customerPerson);
        Context.SaveChanges();
        var customer = new Customer { PersonId = customerPerson.Id, NationalId = "1000000003" };
        Context.Customers.Add(customer);
        Context.SaveChanges();

        var supplied = TestDataHelpers.CreateProduct(Context);
        var soldAway = TestDataHelpers.CreateProduct(Context);

        // supplied: Buy transaction (shop bought from this seller)
        SeedTransaction(supplied.Id, seller.Id, customer.Id, TransactionDirection.Buy);
        // same product sold by another seller — must not leak in
        SeedTransaction(supplied.Id, otherSeller.Id, customer.Id, TransactionDirection.Buy);
        // this seller's product only ever sold away (Sell direction) — must not count as supplied
        SeedTransaction(soldAway.Id, seller.Id, customer.Id, TransactionDirection.Sell);

        var details = await _service.GetSellerDetailsAsync(seller.Id);

        Assert.NotNull(details);
        Assert.Single(details!.Products);
        var row = details.Products[0];
        Assert.Equal(supplied.Id, row.ProductId);
        Assert.Equal(supplied.Barcode, row.Identifier);
    }

    [Fact]
    public async Task GetSellerDetailsAsync_returns_empty_products_when_no_buy_transactions()
    {
        var seller = AddSeller("Sara", "Karimi", "09120000002");

        var details = await _service.GetSellerDetailsAsync(seller.Id);

        Assert.NotNull(details);
        Assert.Empty(details!.Products);
    }

    [Fact]
    public async Task CreateCustomerAsync_persists_customer_with_person()
    {
        var input = new CreateCustomerInputModel
        {
            FirstName = "Ali",
            LastName = "Rezaei",
            PhoneNumber = "09120000001",
            NationalId = "1000000001",
        };

        var result = await _service.CreateCustomerAsync(input);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.EntityId);
        var customer = Context.Customers.Single(c => c.Id == result.EntityId);
        Assert.Equal("1000000001", customer.NationalId);
        Assert.Equal("Ali", Context.People.Single(p => p.Id == customer.PersonId).FirstName);
    }

    [Fact]
    public async Task CreateSellerAsync_persists_seller_with_person()
    {
        var input = new CreateSellerInputModel
        {
            FirstName = "Sara",
            LastName = "Karimi",
            PhoneNumber = "09120000002",
            EntityType = SellerEntityType.Real,
        };

        var result = await _service.CreateSellerAsync(input);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.EntityId);
        var seller = Context.Sellers.Single(s => s.Id == result.EntityId);
        Assert.Equal(SellerEntityType.Real, seller.EntityType);
        Assert.Equal("Sara", Context.People.Single(p => p.Id == seller.PersonId).FirstName);
    }

    [Fact]
    public async Task UpdateCustomerAsync_updates_person_and_national_id()
    {
        var customer = AddCustomer("Ali", "Rezaei", "09120000001", "1000000001");

        var result = await _service.UpdateCustomerAsync(customer.Id, new CreateCustomerInputModel
        {
            FirstName = "Ali",
            LastName = "Hashemi",
            PhoneNumber = "09120000099",
            NationalId = "1000000099",
        });

        Assert.True(result.Succeeded);
        var saved = Context.Customers.IgnoreQueryFilters().Single(c => c.Id == customer.Id);
        Assert.Equal("1000000099", saved.NationalId);
        Assert.Equal("Ali", saved.PersonNavigation.FirstName);
        Assert.Equal("Hashemi", saved.PersonNavigation.LastName);
    }

    [Fact]
    public async Task SoftDeleteCustomerAsync_and_SoftDeleteSellerAsync_block_zone_mobile_and_soft_delete_roles()
    {
        TestDataHelpers.SeedShopSentinels(Context);

        var customer = AddCustomer("Ali", "Rezaei", "09120000001", "1000000001");
        var seller = AddSeller("Sara", "Karimi", "09120000002");

        var customerDelete = await _service.SoftDeleteCustomerAsync(customer.Id);
        Assert.True(customerDelete.Succeeded);
        Assert.True(Context.Customers.IgnoreQueryFilters().Single(c => c.Id == customer.Id).IsDeleted);

        var zoneCustomer = Context.Customers.Single(c => c.PersonNavigation.FirstName == "Zone");
        var zoneSeller = Context.Sellers.Single(s => s.PersonNavigation.FirstName == "Zone");
        var rejectCustomer = await _service.SoftDeleteCustomerAsync(zoneCustomer.Id);
        var rejectSeller = await _service.SoftDeleteSellerAsync(zoneSeller.Id);

        Assert.False(rejectCustomer.Succeeded);
        Assert.False(rejectSeller.Succeeded);
        Assert.False(Context.Customers.IgnoreQueryFilters().Single(c => c.Id == zoneCustomer.Id).IsDeleted);
        Assert.False(Context.Sellers.IgnoreQueryFilters().Single(s => s.Id == zoneSeller.Id).IsDeleted);

        var sellerDelete = await _service.SoftDeleteSellerAsync(seller.Id);
        Assert.True(sellerDelete.Succeeded);
        Assert.True(Context.Sellers.IgnoreQueryFilters().Single(s => s.Id == seller.Id).IsDeleted);
    }

    [Fact]
    public async Task GetCustomerRowsAsync_purchased_count_ignores_soft_deleted_transactions()
    {
        var customer = AddCustomer("Sara", "Ahmadi", "09120000001", "1000000001");

        var shopSeller = AddSeller("Shop", "Owner", "09120000009");
        var live = TestDataHelpers.CreateProduct(Context);
        var removed = TestDataHelpers.CreateProduct(Context);

        SeedTransaction(live.Id, shopSeller.Id, customer.Id, TransactionDirection.Sell);
        SeedSoftDeletedTransaction(removed.Id, shopSeller.Id, customer.Id, TransactionDirection.Sell);

        var rows = await _service.GetCustomerRowsAsync("Name", true);
        var row = rows.Single(r => r.Id == customer.Id);

        Assert.Equal(1, row.PurchasedCount);
    }

    [Fact]
    public async Task GetSellerRowsAsync_sold_count_ignores_soft_deleted_transactions()
    {
        var seller = AddSeller("Sara", "Karimi", "09120000002");
        var customer = AddCustomer("Shop", "Buyer", "09120000010", "1000000003");
        var live = TestDataHelpers.CreateProduct(Context);
        var removed = TestDataHelpers.CreateProduct(Context);

        // Both buys belong to the seller under test, so the count is 1 only if the
        // soft-deleted transaction is excluded.
        SeedTransaction(live.Id, seller.Id, customer.Id, TransactionDirection.Buy);
        SeedSoftDeletedTransaction(removed.Id, seller.Id, customer.Id, TransactionDirection.Buy);

        var rows = await _service.GetSellerRowsAsync("Name", true);
        var row = rows.Single(r => r.Id == seller.Id);

        Assert.Equal(1, row.SoldCount);
    }

    [Fact]
    public async Task GetCustomerDetailsAsync_and_GetSellerDetailsAsync_omit_a_soft_deleted_product()
    {
        var seller = AddSeller("Ali", "Supplier", "09120000011");
        var customer = AddCustomer("Sara", "Buyer", "09120000012", "1000000012");
        var product = TestDataHelpers.CreateProduct(Context);
        SeedTransaction(product.Id, seller.Id, customer.Id, TransactionDirection.Buy);
        SeedTransaction(product.Id, seller.Id, customer.Id, TransactionDirection.Sell);

        var customerBefore = await _service.GetCustomerDetailsAsync(customer.Id);
        var sellerBefore = await _service.GetSellerDetailsAsync(seller.Id);
        Assert.NotNull(customerBefore);
        Assert.NotNull(sellerBefore);
        Assert.Single(customerBefore!.Products, p => p.ProductId == product.Id);
        Assert.Single(sellerBefore!.Products, p => p.ProductId == product.Id);

        product.IsDeleted = true;
        Context.SaveChanges();

        var customerAfter = await _service.GetCustomerDetailsAsync(customer.Id);
        var sellerAfter = await _service.GetSellerDetailsAsync(seller.Id);
        Assert.NotNull(customerAfter);
        Assert.NotNull(sellerAfter);
        Assert.Empty(customerAfter!.Products);
        Assert.Empty(sellerAfter!.Products);
    }
}
