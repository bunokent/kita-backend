namespace KitaBackend.Models;

public class Vegetable
{
    public long Id { get; set; }

    public string Name { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; }
}
