using MarketPulse.Data;
using MarketPulse.Models;
using static MarketPulse.Models.DigestSchedule;

namespace MarketPulse.Services;

// A snapshot is immutable for the rest of the session. Viewing history never contacts NSE.
public sealed partial class MarketDigestService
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

	private void Clear(object? sender, EventArgs args) => ClearHistory();

	public void ClearHistory()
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
}
