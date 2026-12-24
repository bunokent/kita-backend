namespace KitaBackend.Dtos;

public record SchoolYearDto(
    long Id,
    string Label,
    decimal BeginningBalance,
    bool IsActive,
    DateTimeOffset CreatedAt);

public record CreateSchoolYearRequest(string Label, decimal BeginningBalance);

public record UpdateSchoolYearRequest(decimal BeginningBalance);
