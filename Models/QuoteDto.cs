namespace Whale.BFF.Models;

public class QuoteDto
{
    public required string Symbol { get; set; }
    public decimal Price { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public bool Stale { get; set; }
}