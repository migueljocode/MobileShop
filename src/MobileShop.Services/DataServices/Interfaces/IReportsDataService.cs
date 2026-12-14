namespace MobileShop.Services.DataServices.Interfaces;

/// <summary>Defines reporting operations provided by the Reports area.</summary>
public interface IReportsDataService
{
    /// <summary>Gets profit and loss rows within an optional date range.</summary>
    /// <param name="from">The inclusive start date.</param>
    /// <param name="to">The inclusive end date.</param>
    Task<IReadOnlyList<ProfitLossRowViewModel>> GetProfitLossRowsAsync(DateTime? from, DateTime? to);

    /// <summary>Gets profit or loss values grouped by the requested interval.</summary>
    /// <param name="from">The inclusive start date.</param>
    /// <param name="to">The inclusive end date.</param>
    /// <param name="interval">The time interval used to group values.</param>
    Task<IReadOnlyList<ProfitLossTrendPoint>> GetProfitLossTrendAsync(DateTime? from, DateTime? to, ProfitLossInterval interval);

    /// <summary>Gets the total profit or loss within an optional date range.</summary>
    /// <param name="from">The inclusive start date.</param>
    /// <param name="to">The inclusive end date.</param>
    Task<long> GetProfitLossTotalAsync(DateTime? from, DateTime? to);

    /// <summary>Gets the earliest transaction date, or <see langword="null"/> when none exists.</summary>
    Task<DateTime?> GetEarliestTransactionDateAsync();

    /// <summary>Gets distribution rows for a total profit amount.</summary>
    /// <param name="totalProfit">The total profit to distribute.</param>
    Task<IReadOnlyList<DistributionRow>> GetDistributionRowsAsync(long totalProfit);

    /// <summary>Gets the active employees with their stored shares, ordered as the distribution report.</summary>
    Task<IReadOnlyList<EmployeeShareViewModel>> GetActiveEmployeeSharesAsync();

    /// <summary>Saves the posted shares of active employees after checking that the active total stays within 100%.</summary>
    /// <param name="shares">The posted shares; a subset of the active employees is allowed.</param>
    Task<EmployeeSharesResult> UpdateEmployeeSharesAsync(IReadOnlyList<EmployeeShareInput> shares);

    /// <summary>Gets all non-deleted employees (active and inactive) for management in the Reports area.</summary>
    Task<IReadOnlyList<EmployeeListItemViewModel>> GetEmployeesAsync();

    /// <summary>Creates a new employee and linked person record after validating share and naming rules.</summary>
    /// <param name="input">The submitted employee fields.</param>
    Task<ServiceResult> CreateEmployeeAsync(EmployeeInputModel input);

    /// <summary>Updates an existing employee and linked person record after validating share and naming rules.</summary>
    /// <param name="employeeId">The identifier of the employee to update.</param>
    /// <param name="input">The submitted employee fields.</param>
    Task<ServiceResult> UpdateEmployeeAsync(int employeeId, EmployeeInputModel input);

    /// <summary>Soft-deletes an employee while preserving its linked person record.</summary>
    /// <param name="employeeId">The identifier of the employee to soft-delete.</param>
    Task<ServiceResult> SoftDeleteEmployeeAsync(int employeeId);
}
