namespace KitaBackend.Dtos;

public record PlantingDto(
    long Id,
    long SchoolYearId,
    long VegetableId,
    string VegetableName,
    DateOnly PlantedOn,
    string? Location,
    decimal? Quantity,
    long? UnitId,
    string? UnitName,
    DateOnly? ExpectedHarvestOn,
    string Status,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public record PlantingRequest(
    long SchoolYearId,
    long VegetableId,
    DateOnly PlantedOn,
    string? Location,
    decimal? Quantity,
    long? UnitId,
    DateOnly? ExpectedHarvestOn,
    string? Status,
    string? Notes);

public record PlantingStatusRequest(string Status, string? Notes);
