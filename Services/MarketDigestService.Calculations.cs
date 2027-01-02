using MarketPulse.Models;

namespace MarketPulse.Services;

public sealed partial class MarketDigestService
{
	internal static DigestRow? WeeklyRow(string symbol, StockHistory? history, DateOnly friday)
	{
		if (history == null) return null;
		DailyPrice? Last(DateOnly end) => history.Prices
			.Where(p => p.Date >= end.AddDays(-4) && p.Date <= end && p.Close > 0).MaxBy(p => p.Date);
		var first = Last(friday.AddDays(-7));
		var last = Last(friday);
		return first == null || last == null ? null : new(symbol, last.Close,
			(last.Close - first.Close) / first.Close * 100m, last.Date, history.Fetched, first.Date, first.Close);
	}

	private static string WatchNote(IReadOnlyList<DigestRow> rows, string[]? symbols)
	{
		if (symbols == null) return "Watchlist unavailable.";
		if (symbols.Length == 0) return "No stocks saved.";
		var ranked = rows.Where(r => r.Percent.HasValue).OrderByDescending(r => r.Percent).ToArray();
		var note = $"{ranked.Length} of {symbols.Length} changes available.";
		if (ranked.Length < 2) return note;
		if (ranked.Any(r => r.TradingDay != ranked[0].TradingDay || r.From != ranked[0].From))
			return note + " Dates differ, so no ranking is shown.";
		if (ranked[0].Percent == ranked[^1].Percent) return note + " All changes are equal.";
		return $"{note} Best · {ranked[0].Name} {ranked[0].Change}. Worst · {ranked[^1].Name} {ranked[^1].Change}.";
	}

	internal static MarketDigest Compose(DigestSchedule schedule, DateOnly? slotDate, DateTimeOffset now,
		DigestSection[] sections)
	{
		var weekly = schedule.Type == DigestType.Weekly;
		var all = sections.SelectMany(s => s.Rows).ToArray();
		if (!all.Any(r => r.Value != null || r.Percent != null))
			throw new InvalidDataException(weekly
				? "Two weeks of closing data are needed. Check your connection or load 1M history for a saved stock, then try again."
				: "No NSE data available. Check your connection and try again.");

		var partial = sections.Any(s => s.Incomplete) || all.Any(r => r.Value == null || r.Percent == null);
		var expiry = weekly ? TimeSpan.FromHours(24) : TimeSpan.FromMinutes(5);
		var stale = sections.Select(s => s.Fetched).Concat(all.Select(r => r.Fetched)).Any(t => now - t >= expiry);
		var status = "NSE · Delayed" + (partial ? " · Partial" : "") + (stale ? " · Stale at generation" : "");
		var changes = sections[0].Rows.Where(r => r.Percent.HasValue).ToArray();
		var subject = weekly ? sections[0].Title + " · Watchlist" : "Featured indices";
		var summary = changes.Length == 0 ? "Index changes unavailable. See the available figures below."
			: $"{subject} · {changes.Count(r => r.Percent > 0)} up, {changes.Count(r => r.Percent < 0)} down, " +
			  $"{changes.Count(r => r.Percent == 0)} unchanged.";
		return new(Guid.NewGuid(), schedule, slotDate, now, summary, status, sections);
	}
}
