namespace MarketPulse.Models;

public sealed record DailyPrice(DateOnly Date, decimal Open, decimal High, decimal Low,
	decimal Close, decimal? Volume);

public sealed record StockHistory(IReadOnlyList<DailyPrice> Prices, string? Note, DateTimeOffset Fetched);
