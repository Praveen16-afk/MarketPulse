using SQLite;

namespace MarketPulse.Models;

public sealed class WatchlistItem
{
	[PrimaryKey, NotNull]
	public string Symbol { get; set; } = "";
	public string? CompanyName { get; set; }
	public DateTime AddedUtc { get; set; }
}

public sealed record ClosingQuote(string Symbol, DateOnly Date, decimal? Close, decimal? PercentChange);
