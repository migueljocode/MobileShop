namespace MobileShop.Tests.Web.Pages.Reports;

/// <summary>
/// Verifies the Profit/Loss page model date-range resolution:
/// - All four automatic presets compute exact bounds.
/// - Default mode/preset is Automatic/Today.
/// - Manual mode defaults missing From/To independently.
/// - Supplied manual dates are preserved.
/// - Empty database triggers a user-facing note and falls back to today.
/// - Both profit/loss rows and total use identical effective bounds.
/// </summary>
public class ProfitLossTests
{
    private static ProfitLossModel CreateModel(Mock<IReportsDataService> serviceMock)
    {
        // The page now receives distribution rows from the area service rather than computing them
        // from employee entities, so the double returns a representative fixed three-row result.
        serviceMock.Setup(s => s.GetDistributionRowsAsync(It.IsAny<long>()))
            .ReturnsAsync(new[]
            {
                new DistributionRow { EmployeeName = "Anis Sahabi", SharePercent = 50, CalculatedAmount = 500 },
                new DistributionRow { EmployeeName = "Mikaeeil Jorjany", SharePercent = 40, CalculatedAmount = 400 },
                new DistributionRow { EmployeeName = "Shop", SharePercent = 10, CalculatedAmount = 100 },
            });

        serviceMock.Setup(s => s.GetActiveEmployeeSharesAsync())
            .ReturnsAsync(new[]
            {
                new EmployeeShareViewModel(2, "Anis Sahabi", 50),
                new EmployeeShareViewModel(1, "Mikaeeil Jorjany", 40),
            });
        serviceMock.Setup(s => s.GetEmployeesAsync())
            .ReturnsAsync(new[]
            {
                new EmployeeListItemViewModel(2, "Anis", "Sahabi", "09120000002", 50, new DateTime(2025, 1, 1), true, null),
                new EmployeeListItemViewModel(1, "Mikaeeil", "Jorjany", "09120000001", 40, new DateTime(2025, 1, 2), true, "Owner"),
            });

        return new ProfitLossModel(serviceMock.Object)
        {
            TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>()),
        };
    }

    [Fact]
    public void Default_preset_is_today()
    {
        var mock = new Mock<IReportsDataService>();
        var model = CreateModel(mock);

        Assert.Equal(AutomaticPreset.Today, model.Preset);
    }

    private static void SetupProfitLossMocks(Mock<IReportsDataService> serviceMock)
    {
        serviceMock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync(new DateTime(2024, 1, 1));

        serviceMock.Setup(s => s.GetProfitLossRowsAsync(
            It.IsAny<DateTime?>(), It.IsAny<DateTime?>()))
            .ReturnsAsync([]);

        serviceMock.Setup(s => s.GetProfitLossTrendAsync(
            It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<ProfitLossInterval>()))
            .ReturnsAsync([]);

        serviceMock.Setup(s => s.GetProfitLossTotalAsync(
            It.IsAny<DateTime?>(), It.IsAny<DateTime?>()))
            .ReturnsAsync(0);
    }

    // ── Automatic presets ──────────────────────────────────────

    [Fact]
    public async Task Automatic_Today_preset_resolves_to_today_through_today()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var model = CreateModel(mock);

        model.Mode = DateRangeMode.Automatic;
        model.Preset = AutomaticPreset.Today;

        await model.OnGetAsync();

        var today = DateTime.Today;
        Assert.Equal(today, model.EffectiveFrom);
        Assert.Equal(today, model.EffectiveTo);
        Assert.Null(model.EmptyDatabaseNote);
    }

    [Theory]
    [InlineData(AutomaticPreset.Today, ProfitLossInterval.Hour)]
    [InlineData(AutomaticPreset.Week, ProfitLossInterval.Day)]
    [InlineData(AutomaticPreset.Month, ProfitLossInterval.Day)]
    [InlineData(AutomaticPreset.Year, ProfitLossInterval.Month)]
    [InlineData(AutomaticPreset.All, ProfitLossInterval.Year)]
    public async Task Automatic_preset_selects_matching_profit_chart_interval(
        AutomaticPreset preset,
        ProfitLossInterval expectedInterval)
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var model = CreateModel(mock);

        model.Mode = DateRangeMode.Automatic;
        model.Preset = preset;

        await model.OnGetAsync();

        Assert.Equal(expectedInterval, model.TrendInterval);
        mock.Verify(service => service.GetProfitLossTrendAsync(
            It.IsAny<DateTime?>(),
            It.IsAny<DateTime?>(),
            expectedInterval), Times.Once);
    }

    [Fact]
    public async Task Automatic_Week_preset_resolves_to_monday_through_today()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var model = CreateModel(mock);

        model.Mode = DateRangeMode.Automatic;
        model.Preset = AutomaticPreset.Week;

        await model.OnGetAsync();

        var today = DateTime.Today;
        var daysSinceMonday = ((int)today.DayOfWeek + 6) % 7;
        var expectedMonday = today.AddDays(-daysSinceMonday);

        Assert.Equal(expectedMonday, model.EffectiveFrom);
        Assert.Equal(today, model.EffectiveTo);
        Assert.Null(model.EmptyDatabaseNote);
    }

    [Fact]
    public async Task Automatic_Month_preset_resolves_to_first_of_month_through_today()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var model = CreateModel(mock);

        model.Mode = DateRangeMode.Automatic;
        model.Preset = AutomaticPreset.Month;

        await model.OnGetAsync();

        var today = DateTime.Today;
        var expectedFirstOfMonth = new DateTime(today.Year, today.Month, 1);

        Assert.Equal(expectedFirstOfMonth, model.EffectiveFrom);
        Assert.Equal(today, model.EffectiveTo);
        Assert.Null(model.EmptyDatabaseNote);
    }

    [Fact]
    public async Task Automatic_Year_preset_resolves_to_jan1_through_today()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var model = CreateModel(mock);

        model.Mode = DateRangeMode.Automatic;
        model.Preset = AutomaticPreset.Year;

        await model.OnGetAsync();

        var today = DateTime.Today;
        var expectedJan1 = new DateTime(today.Year, 1, 1);

        Assert.Equal(expectedJan1, model.EffectiveFrom);
        Assert.Equal(today, model.EffectiveTo);
        Assert.Null(model.EmptyDatabaseNote);
    }

    [Fact]
    public async Task Automatic_All_preset_resolves_from_earliest_transaction_through_today()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var earliest = new DateTime(2018, 4, 12);
        mock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync(earliest);
        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Automatic;
        model.Preset = AutomaticPreset.All;

        await model.OnGetAsync();

        Assert.Equal(earliest, model.EffectiveFrom);
        Assert.Equal(DateTime.Today, model.EffectiveTo);
    }

    [Fact]
    public async Task Automatic_All_preset_uses_today_when_no_transactions_exist()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync((DateTime?)null);
        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Automatic;
        model.Preset = AutomaticPreset.All;

        await model.OnGetAsync();

        Assert.Equal(DateTime.Today, model.EffectiveFrom);
        Assert.Equal(DateTime.Today, model.EffectiveTo);
    }

    [Fact]
    public async Task Default_mode_is_Automatic_and_preset_is_Today()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var model = CreateModel(mock);

        await model.OnGetAsync();

        Assert.Equal(DateRangeMode.Automatic, model.Mode);
        Assert.Equal(AutomaticPreset.Today, model.Preset);

        var today = DateTime.Today;
        Assert.Equal(today, model.EffectiveFrom);
        Assert.Equal(today, model.EffectiveTo);
    }

    // ── Manual mode ────────────────────────────────────────────

    [Fact]
    public async Task Manual_missing_From_defaults_to_earliest_transaction_date()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var earliestTx = new DateTime(2025, 3, 10);
        mock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync(earliestTx);

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.From = null;
        model.To = new DateTime(2026, 1, 15);

        await model.OnGetAsync();

        Assert.Equal(earliestTx, model.EffectiveFrom);
        Assert.Equal(new DateTime(2026, 1, 15), model.EffectiveTo);
        // From property written back so date picker shows the default
        Assert.Equal(earliestTx, model.From);
    }

    [Fact]
    public async Task Manual_missing_To_defaults_to_today()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var earliestTx = new DateTime(2024, 7, 1);
        mock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync(earliestTx);

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.From = new DateTime(2025, 1, 1);
        model.To = null;

        await model.OnGetAsync();

        Assert.Equal(new DateTime(2025, 1, 1), model.EffectiveFrom);
        Assert.Equal(DateTime.Today, model.EffectiveTo);
        Assert.Equal(DateTime.Today, model.To);
    }

    [Fact]
    public async Task Manual_toggle_populates_From_with_earliest_and_To_with_today()
    {
        // Simulates the reviewed Step-2 flow: user clicks the Manual radio on a page that
        // loaded in Automatic mode, so both From/To arrive as null; the server's Manual
        // branch must write back both defaults so the pickers render populated.
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var earliestTx = new DateTime(2022, 11, 5);
        mock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync(earliestTx);

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Automatic;
        model.From = null;
        model.To = null;

        // Initial load (Automatic): pickers are pre-populated server-side so the inputs
        // render with valid values instead of the empty mm/dd/yyyy placeholder.
        await model.OnGetAsync();
        Assert.Equal(earliestTx, model.From);
        Assert.Equal(DateTime.Today, model.To);

        // Toggle to Manual (form GET resubmission carries Mode=Manual only)
        model.Mode = DateRangeMode.Manual;
        await model.OnGetAsync();

        Assert.Equal(earliestTx, model.From);
        Assert.Equal(DateTime.Today, model.To);
        Assert.Equal(earliestTx, model.EffectiveFrom);
        Assert.Equal(DateTime.Today, model.EffectiveTo);
    }

    [Fact]
    public async Task Automatic_Month_populates_from_and_to_without_touching_effective_bounds()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var earliestTx = new DateTime(2024, 1, 1);
        mock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync(earliestTx);

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Automatic;
        model.Preset = AutomaticPreset.Month;
        model.From = null;
        model.To = null;

        await model.OnGetAsync();

        // Effective bounds still come from the preset...
        Assert.Equal(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), model.EffectiveFrom);
        Assert.Equal(DateTime.Today, model.EffectiveTo);
        // ...while the pickers are pre-populated independently.
        Assert.Equal(earliestTx, model.From);
        Assert.Equal(DateTime.Today, model.To);
    }

    [Fact]
    public async Task Manual_both_missing_default_to_earliest_and_today()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var earliestTx = new DateTime(2023, 5, 20);
        mock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync(earliestTx);

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.From = null;
        model.To = null;

        await model.OnGetAsync();

        Assert.Equal(earliestTx, model.EffectiveFrom);
        Assert.Equal(DateTime.Today, model.EffectiveTo);
        Assert.Equal(earliestTx, model.From);
        Assert.Equal(DateTime.Today, model.To);
    }

    [Fact]
    public async Task Manual_supplied_From_preserved_when_To_missing()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync(new DateTime(2020, 1, 1));

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.From = new DateTime(2025, 6, 1);
        model.To = null;

        await model.OnGetAsync();

        Assert.Equal(new DateTime(2025, 6, 1), model.EffectiveFrom);
        Assert.Equal(new DateTime(2025, 6, 1), model.From);
        Assert.Equal(DateTime.Today, model.EffectiveTo);
        Assert.Equal(DateTime.Today, model.To);
    }

    [Fact]
    public async Task Manual_supplied_To_preserved_when_From_missing()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync(new DateTime(2020, 1, 1));

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.From = null;
        model.To = new DateTime(2026, 12, 31);

        await model.OnGetAsync();

        Assert.Equal(new DateTime(2026, 12, 31), model.EffectiveTo);
        Assert.Equal(new DateTime(2026, 12, 31), model.To);
        Assert.Equal(new DateTime(2020, 1, 1), model.EffectiveFrom);
        Assert.Equal(new DateTime(2020, 1, 1), model.From);
    }

    [Fact]
    public async Task Manual_both_supplied_preserved_independently()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync(new DateTime(2019, 1, 1));

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.From = new DateTime(2025, 3, 15);
        model.To = new DateTime(2026, 9, 20);

        await model.OnGetAsync();

        Assert.Equal(new DateTime(2025, 3, 15), model.EffectiveFrom);
        Assert.Equal(new DateTime(2026, 9, 20), model.EffectiveTo);
        Assert.Equal(new DateTime(2025, 3, 15), model.From);
        Assert.Equal(new DateTime(2026, 9, 20), model.To);
        Assert.Null(model.EmptyDatabaseNote);
    }

    // ── Empty database ─────────────────────────────────────────

    [Fact]
    public async Task Empty_database_defaults_From_to_today_shows_note()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync((DateTime?)null); // empty

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.From = null;
        model.To = null;

        await model.OnGetAsync();

        Assert.Equal(DateTime.Today, model.EffectiveFrom);
        Assert.Equal(DateTime.Today, model.EffectiveTo);
        Assert.Equal(DateTime.Today, model.From);
        Assert.Equal(DateTime.Today, model.To);
        Assert.NotNull(model.EmptyDatabaseNote);
        Assert.Contains("No transactions recorded yet", model.EmptyDatabaseNote!);
    }

    // ── Parity ─────────────────────────────────────────────────

    [Fact]
    public async Task Rows_and_total_receive_identical_effective_bounds()
    {
        DateTime? capturedRowsFrom = null, capturedRowsTo = null;
        DateTime? capturedTotalFrom = null, capturedTotalTo = null;

        var mock = new Mock<IReportsDataService>();
        mock.Setup(s => s.GetProfitLossRowsAsync(
            It.IsAny<DateTime?>(), It.IsAny<DateTime?>()))
            .Callback<DateTime?, DateTime?>((f, t) =>
            {
                capturedRowsFrom = f;
                capturedRowsTo = t;
            })
            .ReturnsAsync([]);
        mock.Setup(s => s.GetProfitLossTotalAsync(
            It.IsAny<DateTime?>(), It.IsAny<DateTime?>()))
            .Callback<DateTime?, DateTime?>((f, t) =>
            {
                capturedTotalFrom = f;
                capturedTotalTo = t;
            })
            .ReturnsAsync(0);
        mock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync(new DateTime(2024, 1, 1));

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.From = null; // triggers default
        model.To = null;

        await model.OnGetAsync();

        Assert.Equal(capturedRowsFrom, capturedTotalFrom);
        Assert.Equal(capturedRowsTo, capturedTotalTo);
        Assert.Equal(model.EffectiveFrom, capturedRowsFrom);
        Assert.Equal(model.EffectiveTo, capturedRowsTo);
    }

    [Fact]
    public async Task Inclusive_bounds_include_transactions_on_both_From_and_To()
    {
        var mock = new Mock<IReportsDataService>();
        var capturedRowsFrom = (DateTime?)null;
        var capturedRowsTo = (DateTime?)null;
        var capturedTotalFrom = (DateTime?)null;
        var capturedTotalTo = (DateTime?)null;

        mock.Setup(s => s.GetProfitLossRowsAsync(
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>()))
            .Callback<DateTime?, DateTime?>((f, t) =>
            {
                capturedRowsFrom = f;
                capturedRowsTo = t;
            })
            .ReturnsAsync([]);
        mock.Setup(s => s.GetProfitLossTotalAsync(
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>()))
            .Callback<DateTime?, DateTime?>((f, t) =>
            {
                capturedTotalFrom = f;
                capturedTotalTo = t;
            })
            .ReturnsAsync(0);
        mock.Setup(s => s.GetEarliestTransactionDateAsync())
            .ReturnsAsync(new DateTime(2024, 1, 1));

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.From = new DateTime(2025, 6, 15);
        model.To = new DateTime(2025, 6, 20);

        await model.OnGetAsync();

        Assert.Equal(new DateTime(2025, 6, 15), capturedRowsFrom);
        Assert.Equal(new DateTime(2025, 6, 20), capturedRowsTo);
        Assert.Equal(capturedRowsFrom, capturedTotalFrom);
        Assert.Equal(capturedRowsTo, capturedTotalTo);
    }

    [Fact]
    public async Task OnGetAsync_populates_editable_shares_from_service()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var model = CreateModel(mock);

        await model.OnGetAsync();

        Assert.Equal(2, model.EditableShares.Count);
        Assert.Equal("Anis Sahabi", model.EditableShares[0].Name);
    }

    [Fact]
    public async Task OnGetAsync_distribution_error_is_shown_without_throwing()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        CreateModel(mock);
        mock.Setup(s => s.GetDistributionRowsAsync(It.IsAny<long>()))
            .ThrowsAsync(new InvalidOperationException("Active employee shares total 120%, which exceeds 100%."));
        var model = new ProfitLossModel(mock.Object);

        await model.OnGetAsync();

        Assert.Equal("Active employee shares total 120%, which exceeds 100%.", model.DistributionError);
        Assert.Empty(model.DistributionRows);
        Assert.Equal(2, model.EditableShares.Count);
    }

    [Fact]
    public async Task OnPostSaveSharesAsync_success_redirects_to_distribution_keeping_date_range()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.UpdateEmployeeSharesAsync(It.IsAny<IReadOnlyList<EmployeeShareInput>>()))
            .ReturnsAsync(EmployeeSharesResult.Ok);
        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.Preset = AutomaticPreset.Month;
        model.From = new DateTime(2026, 10, 1);
        model.To = new DateTime(2026, 10, 20);
        model.Shares = [new EmployeeShareInput { EmployeeId = 1, SharePercent = 40 }];

        var result = await model.OnPostSaveSharesAsync();

        var redirect = Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("/Reports/ProfitLoss", redirect.PageName);
        Assert.Equal("distribution", redirect.Fragment);
        Assert.Equal("Manual", redirect.RouteValues!["Mode"]?.ToString());
        Assert.Equal("Month", redirect.RouteValues["Preset"]?.ToString());
        Assert.Equal(new DateTime(2026, 10, 1).ToJalaliDateString(), redirect.RouteValues["From"]?.ToString());
        Assert.Equal(new DateTime(2026, 10, 20).ToJalaliDateString(), redirect.RouteValues["To"]?.ToString());
        Assert.Equal("Shares saved.", model.SuccessMessage);
    }

    [Fact]
    public async Task OnPostSaveSharesAsync_failure_rerenders_page_with_error_and_posted_values()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.UpdateEmployeeSharesAsync(It.IsAny<IReadOnlyList<EmployeeShareInput>>()))
            .ReturnsAsync(EmployeeSharesResult.Fail("Total share is 101%; it cannot exceed 100%."));
        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.From = new DateTime(2026, 10, 1);
        model.To = new DateTime(2026, 10, 20);
        model.Shares = [new EmployeeShareInput { EmployeeId = 1, SharePercent = 61 }];

        var result = await model.OnPostSaveSharesAsync();

        Assert.IsType<PageResult>(result);
        Assert.Equal("Total share is 101%; it cannot exceed 100%.", model.SharesError);
        Assert.Equal(40, model.EditableShares.Single(share => share.EmployeeId == 1).SharePercent);
        Assert.Equal(61, model.PostedPercents[1]);
        Assert.Null(model.SuccessMessage);
    }

    [Fact]
    public async Task OnPostSaveSharesAsync_failure_keeps_first_value_for_duplicated_employee()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.UpdateEmployeeSharesAsync(It.IsAny<IReadOnlyList<EmployeeShareInput>>()))
            .ReturnsAsync(EmployeeSharesResult.Fail("An employee appears more than once."));
        var model = CreateModel(mock);
        model.Shares =
        [
            new EmployeeShareInput { EmployeeId = 1, SharePercent = 61 },
            new EmployeeShareInput { EmployeeId = 1, SharePercent = 70 },
        ];

        await model.OnPostSaveSharesAsync();

        Assert.Equal(61, model.PostedPercents[1]);
        Assert.Equal(40, model.EditableShares.Single(share => share.EmployeeId == 1).SharePercent);
    }

    [Fact]
    public async Task OnPostSaveSharesAsync_failure_keeps_posted_id_outside_editable_rows_without_throwing()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.UpdateEmployeeSharesAsync(It.IsAny<IReadOnlyList<EmployeeShareInput>>()))
            .ReturnsAsync(EmployeeSharesResult.Fail("A selected employee is not active."));
        var model = CreateModel(mock);
        model.Shares = [new EmployeeShareInput { EmployeeId = 99, SharePercent = 10 }];

        await model.OnPostSaveSharesAsync();

        Assert.Equal(10, model.PostedPercents[99]);
        Assert.Equal(2, model.EditableShares.Count);
        Assert.DoesNotContain(model.EditableShares, share => share.EmployeeId == 99);
    }

    [Fact]
    public async Task PostedPercents_stay_empty_after_get_and_successful_save()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.UpdateEmployeeSharesAsync(It.IsAny<IReadOnlyList<EmployeeShareInput>>()))
            .ReturnsAsync(EmployeeSharesResult.Ok);
        var model = CreateModel(mock);

        await model.OnGetAsync();
        Assert.Empty(model.PostedPercents);

        model.Shares = [new EmployeeShareInput { EmployeeId = 1, SharePercent = 40 }];
        await model.OnPostSaveSharesAsync();
        Assert.Empty(model.PostedPercents);
    }

    [Fact]
    public async Task OnGetAsync_populates_employees_list()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var model = CreateModel(mock);

        await model.OnGetAsync();

        Assert.Equal(2, model.Employees.Count);
        Assert.Equal("Anis Sahabi", model.Employees[0].FullName);
        Assert.Equal("Mikaeeil Jorjany", model.Employees[1].FullName);
    }

    [Fact]
    public async Task OnPostAddEmployeeAsync_success_redirects_to_distribution_preserving_dates()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.CreateEmployeeAsync(It.IsAny<EmployeeInputModel>()))
            .ReturnsAsync(new ServiceResult(true, null, null, 10));

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.Preset = AutomaticPreset.Month;
        model.From = new DateTime(2026, 10, 1);
        model.To = new DateTime(2026, 10, 20);

        var result = await model.OnPostAddEmployeeAsync(new EmployeeInputModel
        {
            FirstName = "Reza",
            LastName = "Mohammadi",
            PhoneNumber = "09121112233",
            SharePercent = 10,
            HireDate = new DateTime(2026, 10, 5),
            IsActive = true,
        });

        var redirect = Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("/Reports/ProfitLoss", redirect.PageName);
        Assert.Equal("distribution", redirect.Fragment);
        Assert.Equal("Manual", redirect.RouteValues!["Mode"]?.ToString());
        Assert.Equal("Month", redirect.RouteValues["Preset"]?.ToString());
        Assert.Equal(new DateTime(2026, 10, 1).ToJalaliDateString(), redirect.RouteValues["From"]?.ToString());
        Assert.Equal(new DateTime(2026, 10, 20).ToJalaliDateString(), redirect.RouteValues["To"]?.ToString());
        Assert.Equal("Employee added.", model.SuccessMessage);
    }

    [Fact]
    public async Task OnPostAddEmployeeAsync_invalid_model_state_rerenders_with_error_and_distribution_tab()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        var model = CreateModel(mock);
        model.ModelState.AddModelError("employeeInput.HireDate", "Enter the date in the Shamsi calendar, for example 1405/07/18.");

        var posted = new EmployeeInputModel
        {
            FirstName = "Reza",
            LastName = "Mohammadi",
            PhoneNumber = "09121112233",
            SharePercent = 10,
            HireDate = null,
            IsActive = false,
            Notes = "Pending",
        };

        var result = await model.OnPostAddEmployeeAsync(posted);

        Assert.IsType<PageResult>(result);
        Assert.Equal("distribution", model.ActiveTab);
        Assert.Equal("Enter the date in the Shamsi calendar, for example 1405/07/18.", model.AddEmployeeError);
        Assert.Same(posted, model.PostedEmployee);
        mock.Verify(s => s.CreateEmployeeAsync(It.IsAny<EmployeeInputModel>()), Times.Never);
    }

    [Fact]
    public async Task OnPostAddEmployeeAsync_service_failure_rerenders_with_error_and_posted_values()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.CreateEmployeeAsync(It.IsAny<EmployeeInputModel>()))
            .ReturnsAsync(new ServiceResult(false, "Active employee shares total 110%; it cannot exceed 100%."));

        var model = CreateModel(mock);
        var posted = new EmployeeInputModel
        {
            FirstName = "Reza",
            LastName = "Mohammadi",
            PhoneNumber = "09121112233",
            SharePercent = 20,
            HireDate = new DateTime(2026, 10, 5),
            IsActive = true,
        };

        var result = await model.OnPostAddEmployeeAsync(posted);

        Assert.IsType<PageResult>(result);
        Assert.Equal("distribution", model.ActiveTab);
        Assert.Equal("Active employee shares total 110%; it cannot exceed 100%.", model.AddEmployeeError);
        Assert.Same(posted, model.PostedEmployee);
        Assert.Null(model.SuccessMessage);
    }

    [Fact]
    public async Task OnPostEditEmployeeAsync_success_redirects_to_distribution_preserving_dates()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.UpdateEmployeeAsync(2, It.IsAny<EmployeeInputModel>()))
            .ReturnsAsync(new ServiceResult(true, null, null, 2));

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.From = new DateTime(2026, 10, 1);
        model.To = new DateTime(2026, 10, 20);

        var result = await model.OnPostEditEmployeeAsync(2, new EmployeeInputModel
        {
            FirstName = "Anis",
            LastName = "Sahabi",
            PhoneNumber = "09120000002",
            SharePercent = 45,
            HireDate = new DateTime(2025, 1, 1),
            IsActive = true,
        });

        var redirect = Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("distribution", redirect.Fragment);
        Assert.Equal(new DateTime(2026, 10, 1).ToJalaliDateString(), redirect.RouteValues!["From"]?.ToString());
        Assert.Equal("Employee updated.", model.SuccessMessage);
    }

    [Fact]
    public async Task OnPostEditEmployeeAsync_service_failure_rerenders_with_error_and_posted_employee_id()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.UpdateEmployeeAsync(1, It.IsAny<EmployeeInputModel>()))
            .ReturnsAsync(new ServiceResult(false, "Zone Mobile cannot be renamed."));

        var model = CreateModel(mock);
        var posted = new EmployeeInputModel
        {
            FirstName = "Other",
            LastName = "Shop",
            PhoneNumber = "09120000001",
            SharePercent = 40,
            HireDate = new DateTime(2025, 1, 2),
            IsActive = true,
        };

        var result = await model.OnPostEditEmployeeAsync(1, posted);

        Assert.IsType<PageResult>(result);
        Assert.Equal("distribution", model.ActiveTab);
        Assert.Equal("Zone Mobile cannot be renamed.", model.EditEmployeeError);
        Assert.Equal(1, model.PostedEditEmployeeId);
        Assert.Same(posted, model.PostedEmployee);
    }

    [Fact]
    public async Task OnPostDeleteEmployeeAsync_success_redirects_to_distribution_preserving_dates()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.SoftDeleteEmployeeAsync(2))
            .ReturnsAsync(new ServiceResult(true, null, null, 2));

        var model = CreateModel(mock);
        model.Mode = DateRangeMode.Manual;
        model.From = new DateTime(2026, 10, 1);
        model.To = new DateTime(2026, 10, 20);

        var result = await model.OnPostDeleteEmployeeAsync(2);

        var redirect = Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("distribution", redirect.Fragment);
        Assert.Equal(new DateTime(2026, 10, 20).ToJalaliDateString(), redirect.RouteValues!["To"]?.ToString());
        Assert.Equal("Employee removed.", model.SuccessMessage);
    }

    [Fact]
    public async Task OnPostDeleteEmployeeAsync_service_failure_rerenders_with_delete_error_and_distribution_tab()
    {
        var mock = new Mock<IReportsDataService>();
        SetupProfitLossMocks(mock);
        mock.Setup(s => s.SoftDeleteEmployeeAsync(999))
            .ReturnsAsync(new ServiceResult(false, "The employee could not be found."));

        var model = CreateModel(mock);
        var result = await model.OnPostDeleteEmployeeAsync(999);

        Assert.IsType<PageResult>(result);
        Assert.Equal("distribution", model.ActiveTab);
        Assert.Equal("The employee could not be found.", model.DeleteEmployeeError);
        Assert.Null(model.SuccessMessage);
    }
}
