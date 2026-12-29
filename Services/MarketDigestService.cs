using MarketPulse.Data;
using MarketPulse.Models;
using static MarketPulse.Models.DigestSchedule;

namespace MarketPulse.Services;

// A snapshot is immutable for the rest of the session. Viewing history never contacts NSE.
public sealed class MarketDigestService
{
	private readonly NseMcpService nse;
	private readonly WatchlistDatabase watchlist;
	private readonly SemaphoreSlim gate = new(1, 1);
	private readonly List<MarketDigest> history = [];

	public MarketDigestService(NseMcpService nse, WatchlistDatabase watchlist)
	{
		this.nse = nse;
		this.watchlist = watchlist;
		nse.Cache.Cleared += Clear;
	}

	private void Clear(object? sender, EventArgs args)
	{
		lock (history) history.Clear();
	}

	private void Trim()
	{
		var cutoff = DateTimeOffset.UtcNow.AddDays(-30);
		history.RemoveAll(d => d.Generated <= cutoff);
		if (history.Count > 200)
			history.RemoveRange(200, history.Count - 200);
	}

	public MarketDigest[] GetHistory()
	{
		lock (history)
		{
			Trim();
			return history.ToArray();
		}
	}

	public void Delete(Guid id)
	{
		lock (history) history.RemoveAll(d => d.Id == id);
	}

	// Manual requests have no slot. Future scheduled callers pass the intended IST date,
	// so a late retry still refers to the original type and slot.
	public async Task<MarketDigest> GenerateAsync(DigestType type, CancellationToken token, DateOnly? slotDate = null)
	{
		var schedule = All.Single(s => s.Type == type);
		if (slotDate is DateOnly date && (schedule.Time == null || (schedule.Day != null && schedule.Day != date.DayOfWeek)))
			throw new ArgumentException("Invalid digest slot.", nameof(slotDate));

		var generation = nse.Cache.Generation;
		await gate.WaitAsync(token);
		try
		{
			if (generation != nse.Cache.Generation)
				throw new OperationCanceledException("Cache cleared.");
			if (slotDate != null && GetHistory().FirstOrDefault(d => d.Schedule.Type == type && d.SlotDate == slotDate) is { } existing)
				return existing;

			string[]? symbols;
			try
			{
				symbols = (await watchlist.GetAllAsync()).Select(item => item.Symbol).ToArray();
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				symbols = null;
			}

			token.ThrowIfCancellationRequested();
			using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
			timeout.CancelAfter(TimeSpan.FromSeconds(30));
			var weekly = type == DigestType.Weekly;
			var today = DateOnly.FromDateTime(InIndia(DateTimeOffset.UtcNow).Date);
			var sections = weekly
				? await WeeklyAsync(symbols, slotDate ?? today, timeout.Token)
				: await DailyAsync(symbols, generation, timeout.Token);

			token.ThrowIfCancellationRequested();
			var now = InIndia(DateTimeOffset.UtcNow);
			var digest = Compose(schedule, slotDate, now, sections);
			lock (history)
			{
				if (generation != nse.Cache.Generation)
					throw new OperationCanceledException("Cache cleared.");
				history.Insert(0, digest);
				Trim();
			}
			return digest;
		}
		finally
		{
			gate.Release();
		}
	}

	private async Task<DigestSection[]> DailyAsync(string[]? symbols, int generation, CancellationToken token)
	{
		var cache = nse.Cache;
		var indices = cache.Get<MarketFeed<MarketIndex>>("indices");
		var gainers = cache.Get<MarketFeed<StockMover>>("gainers");
		var losers = cache.Get<MarketFeed<StockMover>>("losers");
		if (indices == null || gainers == null || losers == null)
		{
			try
			{
				await nse.ConnectAsync(true, token);
				indices ??= await MissingAsync("indices", nse.GetIndicesAsync);
				gainers ??= await MissingAsync("gainers", nse.GetGainersAsync);
				losers ??= await MissingAsync("losers", nse.GetLosersAsync);
			}
			catch (Exception ex) when (IsFeedFailure(ex))
			{
				// Keep any completed sections if the connection failed or timed out.
			}
			finally
			{
				await nse.DisconnectAsync();
			}
		}

		var quotes = (symbols ?? []).ToDictionary(s => s, s => cache.Get<ClosingQuote>(s));
		var missing = quotes.Where(pair => pair.Value == null).Select(pair => pair.Key).ToArray();
		if (missing.Length > 0 && !token.IsCancellationRequested)
		{
			try
			{
				var closes = await nse.GetClosingQuotesAsync(missing, token);
				foreach (var quote in closes.Where(q => q.Close > 0).OrderBy(q => q.Date))
					quotes[quote.Symbol] = cache.Put(quote.Symbol, quote, generation, 256);
			}
			catch (Exception ex) when (IsFeedFailure(ex)) { /* Keep cached closes. */ }
		}

		var rows = quotes.Select(pair => new DigestRow(pair.Key, pair.Value?.Value.Close,
			pair.Value?.Value.PercentChange, pair.Value?.Value.Date, pair.Value?.Fetched)).ToArray();
		return
		[
			Feed("Major indices", indices, 6, i => new(i.Name, i.Value, i.PercentChange)),
			Feed("Top gainers · ₹", gainers, 5, m => new(m.Symbol, m.Price, m.PercentChange)),
			Feed("Top losers · ₹", losers, 5, m => new(m.Symbol, m.Price, m.PercentChange)),
			new("Watchlist closes · ₹", rows, WatchNote(rows, symbols), Incomplete: symbols == null)
		];

		async Task<Cached<MarketFeed<T>>?> MissingAsync<T>(string key, Func<CancellationToken, Task<MarketFeed<T>>> read)
		{
			token.ThrowIfCancellationRequested();
			try
			{
				var feed = await read(token);
				return feed.Items.Count == 0 ? null : cache.Put(key, feed, generation, 2);
			}
			catch (Exception ex) when (IsFeedFailure(ex) && ex is not OperationCanceledException and not HttpRequestException)
			{
				return null;
			}
		}
	}

	private static bool IsFeedFailure(Exception ex) => ex is HttpRequestException or IOException
		or TimeoutException or OperationCanceledException or InvalidDataException or System.Text.Json.JsonException
		or ModelContextProtocol.McpException;

	private static DigestSection Feed<T>(string title, Cached<MarketFeed<T>>? feed, int expected, Func<T, DigestRow> map)
	{
		if (feed == null) return new(title, [], "NSE data unavailable.", Incomplete: true);
		var rows = feed.Value.Items.Take(expected).Select(map).ToArray();
		var note = rows.Length < expected ? $"Only {rows.Length} of {expected} available. " : "";
		if (!feed.Value.SourceTime.HasValue) note += "NSE time unavailable. ";
		note = (note + feed.Value.Warning).Trim();
		return new(title, rows, note, feed.Value.SourceTime, feed.Fetched, note.Length > 0);
	}

	private async Task<DigestSection[]> WeeklyAsync(string[]? symbols, DateOnly asOf, CancellationToken token)
	{
		if (symbols == null) throw new InvalidDataException("Couldn’t read your watchlist. Try again.");
		if (symbols.Length == 0) throw new InvalidDataException("Save a stock to your watchlist to generate a weekly recap.");

		// Use the most recent completed Monday–Friday window as of Saturday IST.
		var friday = asOf.AddDays(-1 - ((int)asOf.DayOfWeek + 1) % 7);
		var rows = new List<DigestRow>();
		int remaining = 5;
		foreach (var symbol in symbols)
		{
			var history = nse.CachedHistory(symbol);
			var row = WeeklyRow(symbol, history, friday);
			if (row == null && remaining > 0 && !token.IsCancellationRequested)
			{
				try
				{
					remaining--;
					history = await nse.GetStockHistoryAsync(symbol, "1M", token, refresh: history != null);
					row = WeeklyRow(symbol, history, friday);
				}
				catch (Exception ex) when (IsFeedFailure(ex))
				{
					// After a transport failure or rate limit only inspect the remaining cache.
					if (ex is HttpRequestException or TimeoutException) remaining = 0;
				}
			}
			rows.Add(row ?? new(symbol, null, null));
		}
		return [new($"Week ending {friday:dd MMM yyyy}", rows,
			"Watchlist · Last available unadjusted closes in consecutive Monday–Friday periods. " +
			"Daily indices and movers excluded. " + WatchNote(rows, symbols))];
	}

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
