namespace KitaBackend.Models;

/// <summary>A signature block printed under the reports: who signs, their position,
/// and the label under the line ("Prepared by" / "Approved by"). Global, not per
/// school year: the same people sign every year's documents.</summary>
public class Signature
{
    public long Id { get; set; }

    public string Name { get; set; } = null!;

    public string Position { get; set; } = null!;

    public string Label { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; }
}