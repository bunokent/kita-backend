namespace KitaBackend.Dtos;

public record SignatureDto(long Id, string Name, string Position, string Label);

public record CreateSignatureRequest(string Name, string Position, string Label);

public record UpdateSignatureRequest(string Name, string Position, string Label);