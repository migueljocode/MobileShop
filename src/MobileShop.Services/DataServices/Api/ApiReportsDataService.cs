namespace MobileShop.Services.DataServices.Api;

public class ApiReportsDataService : IReportsDataService
{
    /// <inheritdoc />
    public Task<IReadOnlyList<ProfitLossRowViewModel>> GetProfitLossRowsAsync(DateTime? from, DateTime? to)
        => throw new NotImplementedException("ApiReportsDataService is not implemented yet.");

    /// <inheritdoc />
    public Task<IReadOnlyList<ProfitLossTrendPoint>> GetProfitLossTrendAsync(DateTime? from, DateTime? to, ProfitLossInterval interval)
        => throw new NotImplementedException("ApiReportsDataService is not implemented yet.");

    /// <inheritdoc />
    public Task<long> GetProfitLossTotalAsync(DateTime? from, DateTime? to)
        => throw new NotImplementedException("ApiReportsDataService is not implemented yet.");

    /// <inheritdoc />
    public Task<DateTime?> GetEarliestTransactionDateAsync()
        => throw new NotImplementedException("ApiReportsDataService is not implemented yet.");

    /// <inheritdoc />
    public Task<IReadOnlyList<DistributionRow>> GetDistributionRowsAsync(long totalProfit)
        => throw new NotImplementedException("ApiReportsDataService is not implemented yet.");

    public Task<IReadOnlyList<EmployeeShareViewModel>> GetActiveEmployeeSharesAsync()
        => throw new NotImplementedException("ApiReportsDataService is not implemented yet.");

    public Task<EmployeeSharesResult> UpdateEmployeeSharesAsync(IReadOnlyList<EmployeeShareInput> shares)
        => throw new NotImplementedException("ApiReportsDataService is not implemented yet.");

    /// <inheritdoc />
    public Task<IReadOnlyList<EmployeeListItemViewModel>> GetEmployeesAsync()
        => throw new NotImplementedException("ApiReportsDataService is not implemented yet.");

    /// <inheritdoc />
    public Task<ServiceResult> CreateEmployeeAsync(EmployeeInputModel input)
        => throw new NotImplementedException("ApiReportsDataService is not implemented yet.");

    /// <inheritdoc />
    public Task<ServiceResult> UpdateEmployeeAsync(int employeeId, EmployeeInputModel input)
        => throw new NotImplementedException("ApiReportsDataService is not implemented yet.");

    /// <inheritdoc />
    public Task<ServiceResult> SoftDeleteEmployeeAsync(int employeeId)
        => throw new NotImplementedException("ApiReportsDataService is not implemented yet.");
}
