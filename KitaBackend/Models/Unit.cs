namespace KitaBackend.Models;

public class Unit
{
    public long Id { get; set; }

    /// <summary>Full name, like 'kilogram'.</summary>
    public string Name { get; set; } = null!;

    /// <summary>Short form, like 'kg'.</summary>
    public string Abbreviation { get; set; } = null!;
}
