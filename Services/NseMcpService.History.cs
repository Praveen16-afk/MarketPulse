using System.Globalization;
using System.Text.Json;
using MarketPulse.Models;
using ModelContextProtocol.Protocol;

namespace MarketPulse.Services;

public sealed partial class NseMcpService
{
	// Each details page has a transient client. Share only completed snapshots across pages.
	private sealed record Snapshot(DateOnly Day, DateOnly? Next, DailyPrice[] Prices,
		Dictionary<DateOnly, string> Actions, bool ActionsIncomplete);

	public bool HasHistory(string symbol) => Cache.Get<Snapshot>(symbol) != null;

	internal StockHistory? CachedHistory(string symbol) => Cache.Get<Snapshot>(symbol) is { } entry
		? new(entry.Value.Prices, null, entry.Fetched) : null;

	public async Task<StockHistory> GetStockHistoryAsync(string symbol, string range, CancellationToken token,
		bool refresh = false)
	{
		symbol = symbol.Trim().ToUpperInvariant();
		var generation = Cache.Generation;
		var previous = Cache.Get<Snapshot>(symbol);
		var cached = refresh ? null : previous;
		var snapshot = cached?.Value;
		// Keep the original window across midnight. Only an explicit refresh moves its anchor.
		var today = snapshot?.Day ?? DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromMinutes(330)).Date);
		var start = range switch
		{
			"1W" => today.AddDays(-6),
			"1M" => today.AddMonths(-1),
			"3M" => today.AddMonths(-3),
			"6M" => today.AddMonths(-6),
			"1Y" => today.AddYears(-1),
			_ => throw new ArgumentOutOfRangeException(nameof(range))
		};

		var end = snapshot == null ? today : snapshot.Next;
		if (end >= start)
		{
			try
			{
				await ConnectAsync(false, token);
				if (snapshot == null)
				{
					var (actions, incomplete) = await GetActionsAsync(symbol, today, token);
					snapshot = new(today, today, [], actions, incomplete);
				}

				// Bhavcopy accepts at most three months. Follow its cursor over non-trading days.
				for (int pageNumber = 0; pageNumber < 5 && end is DateOnly through && through >= start; pageNumber++)
				{
					var months = through.AddMonths(-1) <= start ? 1 : through.AddMonths(-2) <= start ? 2 : 3;
					var root = await CallAsync(new CallToolRequestParams
					{
						Name = "get_stock_history",
						Arguments = new Dictionary<string, JsonElement>
						{
							["symbol"] = JsonSerializer.SerializeToElement(symbol),
							["months"] = JsonSerializer.SerializeToElement(months),
							["endDate"] = JsonSerializer.SerializeToElement(Iso(through))
						}
					}, token);
					var page = ParseHistory(root, symbol, through);
					if (page.Length == 0)
						throw new InvalidDataException("NSE returned an empty history page.");

					end = DateOnly.TryParseExact(Text(root, "next_end_date"), "yyyy-MM-dd",
						CultureInfo.InvariantCulture, DateTimeStyles.None, out var next) ? next : null;
					if (end >= page[0].Date || end >= through)
						throw new InvalidDataException("NSE returned a non-advancing cursor.");

					token.ThrowIfCancellationRequested();
					snapshot = snapshot with
					{
						Next = end,
						Prices = snapshot.Prices.Concat(page).Where(p => p.Date >= today.AddYears(-1))
							.DistinctBy(p => p.Date).OrderBy(p => p.Date).ToArray()
					};
				}
			}
			finally
			{
				await DisconnectAsync();
			}
		}

		token.ThrowIfCancellationRequested();
		var prices = snapshot!.Prices.Where(p => p.Date >= start).ToArray();
		if (prices.Length == 0)
			throw new InvalidDataException("No trading sessions for this period.");
		if (refresh && previous != null)
		{
			var dates = prices.Select(price => price.Date).ToHashSet();
			if (previous.Value.Prices.Any(p => p.Date >= start && !dates.Contains(p.Date)))
				throw new InvalidDataException("NSE returned incomplete history.");
			// A short refresh should not drop a previously retrieved longer range.
			var older = previous.Value.Prices.Where(p => p.Date >= today.AddYears(-1) && p.Date < start).ToArray();
			if (older.Length > 0)
				snapshot = snapshot with { Prices = [.. older, .. prices], Next = previous.Value.Next };
		}
		// Extending a range with older pages does not refresh the most recent prices.
		var fetched = cached?.Fetched ?? DateTimeOffset.UtcNow;
		if (snapshot != cached?.Value)
			Cache.Put(symbol, snapshot, generation, 16, fetched);
		var notes = new List<string>();
		if (prices.Length > 0 && (snapshot.Next == null || snapshot.Next >= start) && prices[0].Date > start)
			notes.Add("Only part of this period is available.");
		if (snapshot.ActionsIncomplete)
			notes.Add("Corporate actions could not be fully verified.");
		for (int i = 1; i < prices.Length; i++)
		{
			var price = prices[i];
			if (price.Close < prices[i - 1].Close * 0.8m && snapshot.Actions.TryGetValue(price.Date, out var action))
				notes.Add($"{price.Date:dd MMM yyyy} · {action}");
		}
		return new(prices, notes.Count == 0 ? null : string.Join("\n", notes), fetched);
	}

	internal static DailyPrice[] ParseHistory(JsonElement root, string symbol, DateOnly through)
	{
		var data = Field(root, "data");
		if (data.ValueKind != JsonValueKind.Array || Text(root, "symbol") != symbol || Text(root, "error") != null)
			throw new InvalidDataException("History unavailable.");

		var days = new SortedDictionary<DateOnly, DailyPrice>();
		foreach (var row in data.EnumerateArray())
		{
			if (Text(row, "symbol") != symbol ||
				!DateOnly.TryParseExact(Text(row, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
					DateTimeStyles.None, out var date) || date > through ||
				Number(row, "open") is not decimal open || Number(row, "high") is not decimal high ||
				Number(row, "low") is not decimal low || Number(row, "close") is not decimal close ||
				low <= 0 || low > Math.Min(open, close) || high < Math.Max(open, close))
				continue;

			var volume = Number(row, "volume");
			days[date] = new(date, open, high, low, close, volume >= 0 ? volume : null);
		}
		if (days.Count == 0 && data.GetArrayLength() > 0)
			throw new InvalidDataException("No valid daily prices.");
		return days.Values.ToArray();
	}

	private async Task<(Dictionary<DateOnly, string>, bool)> GetActionsAsync(string symbol, DateOnly today,
		CancellationToken token)
	{
		var actions = new Dictionary<DateOnly, string>();
		try
		{
			var root = await CallAsync(new CallToolRequestParams
			{
				Name = "get_corporate_actions",
				Arguments = new Dictionary<string, JsonElement>
				{
					["symbol"] = JsonSerializer.SerializeToElement(symbol),
					["fromDate"] = JsonSerializer.SerializeToElement(Iso(today.AddYears(-1))),
					["toDate"] = JsonSerializer.SerializeToElement(Iso(today))
				}
			}, token);
			var events = Field(root, "actions");
			if (Text(root, "symbol") != symbol || events.ValueKind != JsonValueKind.Array)
				return (actions, true);
			foreach (var item in events.EnumerateArray())
			{
				if (DateOnly.TryParseExact(Text(item, "exDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
					DateTimeStyles.None, out var date))
				{
					var factor = Number(item, "adjustmentFactor");
					actions[date] = (Text(item, "purpose") ?? Text(item, "actionType") ?? "Corporate action")
						+ (factor is > 0 and not 1 ? $" (factor {factor})" : "");
				}
			}
			return (actions, Text(root, "warning") != null || Text(root, "error") != null);
		}
		catch (Exception ex) when (ex is InvalidDataException or JsonException)
		{
			return (actions, true);
		}
	}

	private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
