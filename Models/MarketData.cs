using System.Globalization;

namespace MarketPulse.Models;

public sealed record MarketFeed<T>(IReadOnlyList<T> Items, DateTimeOffset? SourceTime, string? Warning);

public sealed record MarketIndex(string Name, decimal? Value, decimal? Change, decimal? PercentChange)
{
	public int Direction => Math.Sign(PercentChange ?? Change ?? 0);
	public string ChangeText => string.Join("  ", new[]
	{
		Change?.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture),
		PercentChange?.ToString(@"+0.00\%;-0.00\%;0.00\%", CultureInfo.InvariantCulture)
	}.Where(value => value != null));
}

public sealed record StockMover(string Symbol, string? CompanyName, decimal? Price, decimal? PercentChange)
{
	public bool IsSaved { get; init; }
	public int Direction => Math.Sign(PercentChange ?? 0);
	public bool HasCompanyName => !string.IsNullOrWhiteSpace(CompanyName);
}
