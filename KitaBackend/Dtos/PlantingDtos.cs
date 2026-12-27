namespace KitaBackend.Dtos;

public record PlantingDto(
    long Id,
    long SchoolYearId,
    long VegetableId,
    string VegetableName,
    DateOnly PlantedOn,
    string? Location,
    decimal? Quantity,
    string? Unit,
    DateOnly? ExpectedHarvestOn,
    string Status,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<PlantingAllocationDto> Allocations);

public record PlantingRequest(
    long SchoolYearId,
    long VegetableId,
    DateOnly PlantedOn,
    string? Location,
    decimal? Quantity,
    string? Unit,
    DateOnly? ExpectedHarvestOn,
    string? Status,
    string? Notes);

/// <summary>How many plants of a planting sit in one status.</summary>
public record PlantingAllocationDto(string Status, decimal Quantity);

/// <summary>One target of a quantity move: a status and how many plants go there.</summary>
public record MoveQuantitiesItem(string Status, decimal Quantity);

/// <summary>
/// Body for <c>POST /plantings/{id}/move</c>. Moves <see cref="Moves"/> worth of
/// plants out of <see cref="From"/> into the target statuses. Whatever is not
/// moved stays in the source status.
/// </summary>
public record MoveQuantitiesRequest(
    string From,
    IReadOnlyList<MoveQuantitiesItem> Moves,
    string? Notes);

/// <summary>A single entry in a planting's status history.</summary>
public record PlantingStatusHistoryDto(
    long Id,
    string Status,
    decimal? Quantity,
    string? Unit,
    string? Notes,
    DateTimeOffset ChangedAt);

/// <summary>A sale associated with a planting.</summary>
public record PlantingSaleDto(
    long Id,
    DateOnly SaleDate,
    decimal Quantity,
    string UnitAbbreviation,
    decimal Amount,
    string Purchaser);

/// <summary>Detailed view of a planting with its history and sales.</summary>
public record PlantingDetailDto(
    long Id,
    long SchoolYearId,
    long VegetableId,
    string VegetableName,
    DateOnly PlantedOn,
    string? Location,
    decimal? Quantity,
    string? Unit,
    DateOnly? ExpectedHarvestOn,
    string Status,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<PlantingAllocationDto> Allocations,
    IReadOnlyList<PlantingStatusHistoryDto> History,
    IReadOnlyList<PlantingSaleDto> Sales,
    decimal TotalSalesQuantity,
    decimal TotalSalesAmount);