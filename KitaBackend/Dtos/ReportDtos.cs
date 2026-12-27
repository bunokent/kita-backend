namespace KitaBackend.Dtos;

public record PersonDto(string Name, string Title);

/// <summary>One signature block exactly as the Signatures tab stores it, in print
/// order. The label is the text above the line, e.g. "Prepared by".</summary>
public record SignatureEntryDto(string Label, string Name, string Position);

public record SummaryRowDto(DateOnly? Date, string Particulars, decimal? Income, decimal? Expense);

public record SummaryReportDto(
    string SchoolYear,
    List<SummaryRowDto> Rows,
    decimal TotalIncome,
    decimal TotalExpense,
    decimal CashBalance,
    PersonDto PreparedBy,
    List<PersonDto> ApprovedBy,
    // Set by the controller from the Signatures table; the builder leaves it null.
    List<SignatureEntryDto>? Signatures = null);

public record MonthlyIncomeRowDto(string Month, string Label, decimal Total);

public record MonthlyIncomeReportDto(
    string SchoolYear,
    List<MonthlyIncomeRowDto> Months,
    decimal Total,
    string Note);

public record SalesByVegetableRowDto(
    string VegetableName,
    string UnitName,
    string UnitAbbreviation,
    int SalesCount,
    decimal TotalQuantity,
    decimal TotalAmount);

public record SalesByVegetableReportDto(
    string SchoolYear,
    List<SalesByVegetableRowDto> Items);

public record PlantingCountsDto(int Planted, int Growing, int Harvesting, int Finished, int Failed);

public record PlantingStatusItemDto(
    long Id,
    string VegetableName,
    string? Location,
    DateOnly PlantedOn,
    DateOnly? ExpectedHarvestOn,
    string Status,
    int DaysSincePlanted);

public record PlantingStatusReportDto(
    string SchoolYear,
    PlantingCountsDto Counts,
    List<PlantingStatusItemDto> Items);

/// <summary>Binds the "Report" section of appsettings.json (names under Prepared by / Approved by).</summary>
public class ReportSignatures
{
    public PersonDto PreparedBy { get; set; } = new("", "");
    public List<PersonDto> ApprovedBy { get; set; } = [];
}
