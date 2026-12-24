namespace KitaBackend.Dtos;

public record VegetableDto(long Id, string Name, int PlantingCount, DateTimeOffset CreatedAt);

public record CreateVegetableRequest(string Name);

public record UpdateVegetableRequest(string Name);

public record UnitDto(long Id, string Name, string Abbreviation);
