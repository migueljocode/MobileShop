namespace MobileShop.Tests.Services.PDF;

public class QuestPdfGeneratorTests
{
    private readonly QuestPdfGenerator _generator;
    private readonly Mock<IOptions<PdfSettings>> _optionsMock;

    public QuestPdfGeneratorTests()
    {
        _optionsMock = new Mock<IOptions<PdfSettings>>();
        _optionsMock.Setup(o => o.Value).Returns(new PdfSettings
        {
            ShopName = "Test Shop",
            ShopAddress = "Test Address",
            ShopPhone = "09120000000",
            ShopInstagram = "@testshop",
            PageSize = "A4",
            MarginTop = 25,
            MarginRight = 25,
            MarginBottom = 25,
            MarginLeft = 25
        });
        _generator = new QuestPdfGenerator(_optionsMock.Object);
    }

    [Fact]
    public void Generate_returns_pdf_bytes_for_valid_invoice()
    {
        var model = new InvoiceViewModel(
            BuyerName: "John Doe",
            BuyerNationalId: "1234567890",
            BuyerPhoneNumber: "09120000001",
            SellerName: null,
            SellerPhoneNumber: null,
            TransactionDate: DateTime.UtcNow,
            FinishedPrice: 1000,
            ProductCount: 1,
            ProductInformation: "iPhone 15",
            ProductExtras: [],
            GuaranteeInformation: [],
            OwnershipTransferred: true,
            Notes: "Test invoice"
        );

        AssertValidPdf(_generator.Generate(model));
    }

    [Fact]
    public void Generate_throws_for_null_model()
        => Assert.Throws<ArgumentNullException>(() => _generator.Generate(null!));

    [Fact]
    public void GeneratePersian_returns_pdf_bytes_for_valid_invoice()
    {
        var model = new InvoiceViewModel(
            BuyerName: "علی احمدی",
            BuyerNationalId: "1234567890",
            BuyerPhoneNumber: "09120000001",
            SellerName: null,
            SellerPhoneNumber: null,
            TransactionDate: DateTime.UtcNow,
            FinishedPrice: 1000,
            ProductCount: 1,
            ProductInformation: "آیفون ۱۵",
            ProductExtras: [],
            GuaranteeInformation: [],
            OwnershipTransferred: true,
            Notes: "فاکتور تست"
        );

        AssertValidPdf(_generator.GeneratePersian(model));
    }

    [Fact]
    public void GeneratePersian_throws_for_null_model()
        => Assert.Throws<ArgumentNullException>(() => _generator.GeneratePersian(null!));

    [Fact]
    public void GenerateTransactionFactor_returns_valid_pdf_payload()
    {
        var model = new TransactionFactorViewModel(
            [
                new TransactionFactorRowViewModel(1, DateTime.UtcNow, TransactionDirection.Buy, "iPhone 13", 42_000_000, "Seller", "Ali"),
                new TransactionFactorRowViewModel(2, DateTime.UtcNow, TransactionDirection.Sell, "iPhone 13", 45_000_000, "Customer", "Sara")
            ],
            DateTime.UtcNow);

        Assert.Equal(87000000, model.TotalPrice);
        AssertValidPdf(_generator.GenerateTransactionFactor(model));
    }

    [Fact]
    public void GenerateTransactionFactor_renders_identical_rows_as_one_quantity_line()
    {
        var rows = Enumerable.Range(1, 3)
            .Select(id => new TransactionFactorRowViewModel(
                id,
                DateTime.UtcNow,
                TransactionDirection.Sell,
                "Apple iPhone 17 Glass Protector",
                350_000,
                "Customer",
                "Sara",
                "glass-iphone-17",
                string.Empty))
            .ToArray();
        var model = new TransactionFactorViewModel(rows, DateTime.UtcNow);

        var line = Assert.Single(model.Lines);
        Assert.Equal(3, line.Quantity);
        Assert.Equal(1_050_000, line.PaidAmount);
        AssertValidPdf(_generator.GenerateTransactionFactor(model));
    }

    [Fact]
    public void GenerateTransactionFactor_supports_one_row_and_exact_total()
    {
        var model = Factor(
            new TransactionFactorRowViewModel(
                1,
                new(2026, 1, 1, 10, 30, 0, DateTimeKind.Utc),
                TransactionDirection.Buy,
                "iPhone 17 Pro",
                123_456_789,
                "Seller",
                "Ali Seller"));

        Assert.Equal(123456789, model.TotalPrice);
        AssertValidPdf(_generator.GenerateTransactionFactor(model));
    }

    [Fact]
    public void GenerateTransactionFactor_supports_persian_rtl_and_long_text()
    {
        var model = Factor(
            new TransactionFactorRowViewModel(
                1,
                DateTime.UtcNow,
                TransactionDirection.Sell,
                "اپل آیفون ۱۷ پرو مکس با حافظه ۵۱۲ گیگابایت Titanium Desert",
                987_654_322,
                "Customer",
                "سارا احمدی رضایی با نام خانوادگی طولانی و اطلاعات تکمیلی"));

        AssertValidPdf(_generator.GenerateTransactionFactor(model));
    }

    [Fact]
    public void GenerateTransactionFactor_supports_empty_factor()
    {
        var model = Factor();

        Assert.Equal(0, model.TotalPrice);
        AssertValidPdf(_generator.GenerateTransactionFactor(model));
    }

    [Fact]
    public void GenerateTransactionFactor_writes_rendered_inspection_artifacts()
    {
        var outputDirectory = Environment.GetEnvironmentVariable("FACTOR_PDF_INSPECTION_DIR");
        if (string.IsNullOrWhiteSpace(outputDirectory))
            return;

        Directory.CreateDirectory(outputDirectory);

        var single = Factor(
            new TransactionFactorRowViewModel(
                1,
                new(2026, 1, 1, 10, 30, 0, DateTimeKind.Utc),
                TransactionDirection.Sell,
                "اپل آیفون ۱۷ پرو مکس ۵۱۲ گیگابایت Titanium Desert",
                987_654_322,
                "Customer",
                "سارا احمدی رضایی با نام خانوادگی طولانی و اطلاعات تکمیلی"));

        var selected = Factor(
            Enumerable.Range(1, 12)
                .Select(id => new TransactionFactorRowViewModel(
                    id,
                    new(2026, 1, id, 10, 30, 0, DateTimeKind.Utc),
                    id % 2 == 0 ? TransactionDirection.Sell : TransactionDirection.Buy,
                    id % 2 == 0
                        ? "Apple iPhone 17 Pro Max 512GB Titanium Desert"
                        : "سامسونگ گلکسی S26 اولترا با حافظه ۱ ترابایت",
                    120_000_000 + id * 1_234_568,
                    id % 2 == 0 ? "Customer" : "Seller",
                    id % 2 == 0
                        ? "سارا احمدی رضایی"
                        : "علی محمدی فروشنده با نام طولانی"))
                .ToArray());

        File.WriteAllBytes(
            Path.Combine(outputDirectory, "single-persian-factor.pdf"),
            _generator.GenerateTransactionFactor(single));

        File.WriteAllBytes(
            Path.Combine(outputDirectory, "selected-mixed-factor.pdf"),
            _generator.GenerateTransactionFactor(selected));

        File.WriteAllBytes(
            Path.Combine(outputDirectory, "spaced-phone-factor.pdf"),
            CreateSpacedPhoneGenerator().GenerateTransactionFactor(single));

        var grouped = Factor(
            Enumerable.Range(1, 20)
                .Select(id => new TransactionFactorRowViewModel(
                    id,
                    new(2026, 2, 1, 10, 30, 0, DateTimeKind.Utc),
                    TransactionDirection.Sell,
                    "Apple iPhone 17 Glass Protector",
                    350_000,
                    "Customer",
                    "سارا احمدی",
                    "glass-iphone-17",
                    string.Empty))
                .Append(new TransactionFactorRowViewModel(
                    21,
                    new(2026, 2, 2, 10, 30, 0, DateTimeKind.Utc),
                    TransactionDirection.Sell,
                    "Apple iPhone 17",
                    987_654_322,
                    "Customer",
                    "سارا احمدی",
                    "blue-256",
                    "Blue · 256 GB"))
                .Append(new TransactionFactorRowViewModel(
                    22,
                    new(2026, 2, 2, 10, 30, 0, DateTimeKind.Utc),
                    TransactionDirection.Sell,
                    "Apple iPhone 17",
                    987_654_322,
                    "Customer",
                    "سارا احمدی",
                    "green-256",
                    "Green · 256 GB"))
                .ToArray());

        File.WriteAllBytes(
            Path.Combine(outputDirectory, "quantity-lines-factor.pdf"),
            _generator.GenerateTransactionFactor(grouped));

        var multiPage = Factor(
            Enumerable.Range(1, 90)
                .Select(id => new TransactionFactorRowViewModel(
                    id,
                    new(2026, 1, 1 + id % 28, 10, 30, 0, DateTimeKind.Utc),
                    id % 2 == 0 ? TransactionDirection.Sell : TransactionDirection.Buy,
                    "Apple iPhone 17 Pro Max 512GB",
                    120_000_000 + id * 1_234_568,
                    id % 2 == 0 ? "Customer" : "Seller",
                    "سارا احمدی"))
                .ToArray());

        File.WriteAllBytes(
            Path.Combine(outputDirectory, "long-multipage-factor.pdf"),
            _generator.GenerateTransactionFactor(multiPage));
    }

    [Fact]
    public void GenerateTransactionFactor_supports_spaced_shop_phone()
    {
        var generator = CreateSpacedPhoneGenerator();
        var model = Factor(
            new TransactionFactorRowViewModel(1, DateTime.UtcNow, TransactionDirection.Sell, "iPhone 13", 45_000_000, "Customer", "Sara"));

        AssertValidPdf(generator.GenerateTransactionFactor(model));
    }

    private static QuestPdfGenerator CreateSpacedPhoneGenerator()
    {
        var settings = new PdfSettings
        {
            ShopName = "Test Shop",
            ShopAddress = "Test Address",
            ShopPhone = "0911 500 9109",
            PageSize = "A4",
            MarginTop = 25,
            MarginRight = 25,
            MarginBottom = 25,
            MarginLeft = 25
        };

        return new QuestPdfGenerator(Mock.Of<IOptions<PdfSettings>>(o => o.Value == settings));
    }

    [Fact]
    public void GenerateTransactionFactor_throws_for_null_model()
        => Assert.Throws<ArgumentNullException>(() => _generator.GenerateTransactionFactor(null!));

    [Fact]
    public void GenerateAppleIdFactor_returns_valid_pdf_payload()
    {
        var model = new AppleIdFactorViewModel(
            "سارا احمدی",
            "09123456789",
            new DateTime(2026, 11, 2),
            "customer@example.com",
            "secret-pass",
            "Sara",
            "Doctor",
            "Tehran",
            "Delivered with the original box.");

        AssertValidPdf(_generator.GenerateAppleIdFactor(model));
    }

    [Fact]
    public void GenerateAppleIdFactor_supports_blank_optional_fields_and_long_notes()
    {
        var model = new AppleIdFactorViewModel(
            "Shop",
            null,
            DateTime.UtcNow,
            "customer@example.com",
            "secret-pass",
            null,
            " ",
            null,
            string.Join(' ', Enumerable.Repeat("توضیحات طولانی برای آزمون", 40)));

        AssertValidPdf(_generator.GenerateAppleIdFactor(model));
    }

    [Fact]
    public void GenerateAppleIdFactor_writes_rendered_inspection_artifacts()
    {
        var inspectionDirectory = Environment.GetEnvironmentVariable("FACTOR_PDF_INSPECTION_DIR");
        if (string.IsNullOrWhiteSpace(inspectionDirectory))
            return;

        var outputDirectory = Path.Combine(inspectionDirectory, "apple-id");
        Directory.CreateDirectory(outputDirectory);

        var complete = new AppleIdFactorViewModel(
            "سارا احمدی",
            "09123456789",
            new DateTime(2026, 11, 2),
            "customer@example.com",
            "Secret-Pass-123",
            "Sara",
            "Doctor",
            "Tehran",
            "تحویل همراه با جعبه اصلی.");

        var blankOptional = new AppleIdFactorViewModel(
            "Shop",
            null,
            new DateTime(2026, 11, 2),
            "customer@example.com",
            "Secret-Pass-123",
            null,
            null,
            null,
            null);

        var longNotes = complete with
        {
            Notes = string.Join(' ', Enumerable.Repeat("توضیحات طولانی برای بررسی چیدمان کادر توضیحات", 25)),
        };

        File.WriteAllBytes(
            Path.Combine(outputDirectory, "apple-id-factor-complete.pdf"),
            _generator.GenerateAppleIdFactor(complete));

        File.WriteAllBytes(
            Path.Combine(outputDirectory, "apple-id-factor-blank-optional.pdf"),
            _generator.GenerateAppleIdFactor(blankOptional));

        File.WriteAllBytes(
            Path.Combine(outputDirectory, "apple-id-factor-long-notes.pdf"),
            _generator.GenerateAppleIdFactor(longNotes));
    }

    [Fact]
    public void GenerateAppleIdFactor_supports_international_spaced_customer_phone()
    {
        var model = new AppleIdFactorViewModel(
            "Zone Mobile",
            "+98 911 500 9109",
            new DateTime(2026, 11, 13),
            "customer@example.com",
            "secret-pass",
            "Sara",
            "Doctor",
            "Tehran",
            null);

        AssertValidPdf(_generator.GenerateAppleIdFactor(model));
    }

    [Fact]
    public void GenerateAppleIdFactor_throws_for_null_model()
        => Assert.Throws<ArgumentNullException>(() => _generator.GenerateAppleIdFactor(null!));

    [Fact]
    public void Generate_and_GeneratePersian_and_GenerateTransactionFactor_support_null_finished_price()
    {
        var purchaseInvoice = new InvoiceViewModel(
            BuyerName: null,
            BuyerNationalId: null,
            BuyerPhoneNumber: null,
            SellerName: "Ali Seller",
            SellerPhoneNumber: "09120000001",
            TransactionDate: DateTime.UtcNow,
            FinishedPrice: null,
            ProductCount: 1,
            ProductInformation: "iPhone 16",
            ProductExtras: [],
            GuaranteeInformation: [],
            OwnershipTransferred: null,
            Notes: null);

        AssertValidPdf(_generator.Generate(purchaseInvoice));
        AssertValidPdf(_generator.GeneratePersian(purchaseInvoice));

        var factor = Factor(
            new TransactionFactorRowViewModel(1, DateTime.UtcNow, TransactionDirection.Buy, "iPhone 16", null, "Seller", "Ali"),
            new TransactionFactorRowViewModel(2, DateTime.UtcNow, TransactionDirection.Buy, "iPhone 16", 100_000, "Seller", "Ali"));
        AssertValidPdf(_generator.GenerateTransactionFactor(factor));
    }

    private static TransactionFactorViewModel Factor(params TransactionFactorRowViewModel[] rows)
        => new(rows, DateTime.UtcNow);

    private static void AssertValidPdf(byte[] bytes)
    {
        Assert.NotNull(bytes);
        Assert.NotEmpty(bytes);
        Assert.Equal("%PDF"u8.ToArray(), bytes[..4]);
    }
}
