namespace MarketPulse.Models;

public sealed record StockSearchResult(string Symbol, decimal? LastClose, DateOnly? LastDate)
{
	public bool IsSaved { get; init; }
}

public sealed record StockQuote(
	string Symbol,
	decimal? Price,
	decimal? Change,
	decimal? PercentChange,
	decimal? Open,
	decimal? High,
	decimal? Low,
	decimal? PreviousClose,
	decimal? Volume,
	decimal? High52Week,
	decimal? Low52Week,
	DateTimeOffset? SourceTime,
	string? CompanyName = null,
	decimal? MarketCap = null);
