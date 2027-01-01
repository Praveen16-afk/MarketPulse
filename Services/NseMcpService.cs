using System.Globalization;
using System.Text.Json;
using MarketPulse.Models;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace MarketPulse.Services;

public sealed partial class NseMcpService(MarketCache cache)
{
	internal MarketCache Cache { get; } = cache;
	private McpClient? client;
	private HttpClientTransport? transport;
	private const string StockQuoteTool = "cm_get_stock_quote";
	private const string BulkQuoteTool = "get_bulk_quote";
#if DEBUG
	private bool intraday;
	private string QuoteTool => intraday ? StockQuoteTool : BulkQuoteTool;

	public bool CanQuote { get; private set; }
#endif

	// Reuse connections without sharing cookies or following redirects away from NSE.
	private static readonly HttpClient http = new(new HttpClientHandler
	{
		AllowAutoRedirect = false,
		UseCookies = false
	});

	// A worker-only process has no foreground window. There is no background NSE opt-in.
	private static readonly object requestGate = new();
	private static CancellationTokenSource? foreground;

	internal static void SetForeground(bool visible)
	{
		CancellationTokenSource? old;
		lock (requestGate)
		{
			if (visible == (foreground != null)) return;
			old = foreground;
			foreground = visible ? new() : null;
		}
		old?.Cancel();
		old?.Dispose();
	}

	internal static void CancelActiveRequests()
	{
		CancellationTokenSource? old;
		lock (requestGate)
		{
			old = foreground;
			if (old != null) foreground = new();
		}
		old?.Cancel();
		old?.Dispose();
	}

	private static CancellationTokenSource Request(CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		lock (requestGate)
			return foreground == null ? throw new OperationCanceledException("MarketPulse is in the background.")
				: CancellationTokenSource.CreateLinkedTokenSource(token, foreground.Token);
	}

	public async Task<string> ConnectAsync(bool useIntraday, CancellationToken token)
	{
		await DisconnectAsync();
		using var request = Request(token);
#if DEBUG
		intraday = useIntraday;
#endif
		transport = new HttpClientTransport(new HttpClientTransportOptions
		{
			Endpoint = new Uri(useIntraday
				? "https://mcp.nseindia.in/cmmkt/mcp"
				: "https://mcp.nseindia.in/bhavcopy/cm/mcp"),
			TransportMode = HttpTransportMode.StreamableHttp,
			EnableStandaloneGetStream = false,
			MaxReconnectionAttempts = 0
		}, http, loggerFactory: null, ownsHttpClient: false);

		client = await McpClient.CreateAsync(transport, new McpClientOptions
		{
			ClientInfo = new() { Name = "MarketPulse", Version = AppInfo.Current.VersionString },
			ProtocolVersion = "2025-11-25"
		}, cancellationToken: request.Token);
		return client.ServerInfo?.Name ?? "NSE MCP";
	}

#if DEBUG
	public async Task<string[]> DiscoverAsync(CancellationToken token)
	{
		CanQuote = false;
		using var request = Request(token);
		var tools = await Client.ListToolsAsync(cancellationToken: request.Token);
		// Only enable the verified read-only request for the selected server.
		var quote = tools.FirstOrDefault(tool => tool.Name == QuoteTool);
		CanQuote = quote != null &&
			quote.JsonSchema.TryGetProperty("properties", out var properties) &&
			properties.TryGetProperty(intraday ? "symbol" : "symbols", out var parameter) &&
			parameter.TryGetProperty("type", out var type) &&
			type.GetString() == (intraday ? "string" : "array");
		return tools.Select(tool => tool.Name).Order(StringComparer.Ordinal).ToArray();
	}

	public async Task<string> GetSampleAsync(CancellationToken token)
	{
		if (!CanQuote)
			throw new InvalidOperationException("Discover a compatible quote tool first.");

		var request = new CallToolRequestParams
		{
			Name = QuoteTool,
			Arguments = new Dictionary<string, JsonElement>
			{
				[intraday ? "symbol" : "symbols"] = JsonElement.Parse(intraday ? "\"TCS\"" : "[\"TCS\"]")
			}
		};
		var root = await CallAsync(request, token);
		var text = root.GetRawText();
		if (!HasQuote(root, intraday))
			throw new InvalidDataException($"No usable TCS quote from {QuoteTool}.\n{text}");

		return text;
	}

#endif
	private async Task<JsonElement> CallAsync(CallToolRequestParams request, CancellationToken token)
	{
		using var active = Request(token);
		var result = await Client.CallToolAsync(request, cancellationToken: active.Token);
		var text = result.StructuredContent?.GetRawText()
			?? result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text;
		if (result.IsError == true || string.IsNullOrWhiteSpace(text))
			throw new InvalidDataException("NSE returned no usable data.");

		return JsonElement.Parse(text);
	}

	public async Task<IReadOnlyList<StockSearchResult>> SearchStocksAsync(string query, CancellationToken token)
	{
		var root = await LookupAsync(false, "search_symbols", "query", query.Trim(), token);
		var rows = Field(root, "results");
		if (rows.ValueKind != JsonValueKind.Array)
			throw new InvalidDataException("NSE did not return a search result list.");

		var results = new List<StockSearchResult>();
		foreach (var row in rows.EnumerateArray())
		{
			var symbol = Text(row, "symbol");
			if (string.IsNullOrWhiteSpace(symbol))
				continue;

			DateOnly? date = DateOnly.TryParseExact(Text(row, "last_date"), "yyyy-MM-dd",
				CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
			results.Add(new(symbol, Number(row, "last_close"), date));
		}
		return results.DistinctBy(r => r.Symbol, StringComparer.OrdinalIgnoreCase)
			.OrderByDescending(r => r.Symbol.Equals(query.Trim(), StringComparison.OrdinalIgnoreCase))
			.ToArray();
	}

	public async Task<IReadOnlyList<ClosingQuote>> GetClosingQuotesAsync(IEnumerable<string> symbols,
		CancellationToken token)
	{
		var keys = symbols.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
		var quotes = new List<ClosingQuote>();
		if (keys.Length == 0)
			return quotes;
		try
		{
			await ConnectAsync(false, token);
			foreach (var batch in keys.Chunk(50))
			{
				token.ThrowIfCancellationRequested();
				var root = await CallAsync(new CallToolRequestParams
				{
					Name = BulkQuoteTool,
					Arguments = new Dictionary<string, JsonElement>
					{
						["symbols"] = JsonSerializer.SerializeToElement(batch)
					}
				}, token);
				var rows = Field(root, "quotes");
				if (rows.ValueKind != JsonValueKind.Array)
					throw new InvalidDataException("NSE closing quotes unavailable.");
				foreach (var row in rows.EnumerateArray())
				{
					var symbol = Text(row, "symbol");
					if (symbol == null || !batch.Contains(symbol) ||
						!DateOnly.TryParseExact(Text(row, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
							DateTimeStyles.None, out var date))
						continue;
					quotes.Add(new(symbol, date, Number(row, "close"), Number(row, "pct_change")));
				}
			}
			return quotes;
		}
		finally
		{
			await DisconnectAsync();
		}
	}

	public async Task<StockQuote?> GetStockQuoteAsync(string symbol, CancellationToken token)
	{
		symbol = symbol.Trim().ToUpperInvariant();
		var root = await LookupAsync(true, StockQuoteTool, "symbol", symbol, token);
		return ParseStockQuote(root, symbol);
	}

	private async Task<JsonElement> LookupAsync(bool useIntraday, string tool, string key, string value,
		CancellationToken token)
	{
		try
		{
			await ConnectAsync(useIntraday, token);
			return await CallAsync(new CallToolRequestParams
			{
				Name = tool,
				Arguments = new Dictionary<string, JsonElement> { [key] = JsonSerializer.SerializeToElement(value) }
			}, token);
		}
		finally
		{
			await DisconnectAsync();
		}
	}

	internal static StockQuote? ParseStockQuote(JsonElement root, string symbol)
	{
		// NSE can report an unknown symbol in a successful MCP response.
		if (Text(root, "error")?.Contains("not found", StringComparison.OrdinalIgnoreCase) == true)
			return null;

		var stock = Field(root, "stock");
		if (!string.Equals(Text(stock, "symbol"), symbol, StringComparison.OrdinalIgnoreCase))
			throw new InvalidDataException("NSE did not return the requested stock.");

		return new StockQuote(symbol, Number(stock, "lastTradedPrice"),
			Number(stock, "change"), Number(stock, "perChange"),
			Number(stock, "openPrice"), Number(stock, "highPrice"), Number(stock, "lowPrice"),
			Number(stock, "preClosePrice"), Number(stock, "volume"),
			Number(stock, "fiftyTwoWeekHigh"), Number(stock, "fiftyTwoWeekLow"),
			SourceTime(stock, "latestTimestamp", "yyyy-MM-dd HH:mm:ss"),
			// Optional metadata. Never substitute the traded value for market capitalization.
			Text(stock, "companyName"), Number(stock, "marketCap"));
	}

	public async Task<MarketFeed<MarketIndex>> GetIndicesAsync(CancellationToken token)
	{
		var root = await CallAsync(new CallToolRequestParams
		{
			Name = "cm_get_live_indices",
			Arguments = new Dictionary<string, JsonElement>
			{
				["group"] = JsonElement.Parse("\"all\""),
				["nameFilter"] = JsonElement.Parse("\"NIFTY\"")
			}
		}, token);
		return ParseIndices(root);
	}

	public Task<MarketFeed<StockMover>> GetGainersAsync(CancellationToken token) =>
		GetMoversAsync(true, token);

	public Task<MarketFeed<StockMover>> GetLosersAsync(CancellationToken token) =>
		GetMoversAsync(false, token);

	private async Task<MarketFeed<StockMover>> GetMoversAsync(bool gainers, CancellationToken token)
	{
		var root = await CallAsync(new CallToolRequestParams
		{
			Name = gainers ? "cm_get_live_gainers" : "cm_get_live_losers",
			Arguments = new Dictionary<string, JsonElement>()
		}, token);
		return ParseMovers(root, gainers);
	}

	private static readonly (string Key, string Label)[] FeaturedIndices =
	[
		("NIFTY 50", "Nifty 50"), ("NIFTY BANK", "Bank Nifty"),
		("NIFTY IT", "Nifty IT"), ("NIFTY 500", "Nifty 500"),
		("NIFTY NEXT 50", "Nifty Next 50"), ("NIFTY MIDCAP 100", "Nifty Midcap 100")
	];

	internal static MarketFeed<MarketIndex> ParseIndices(JsonElement root)
	{
		var groups = Field(root, "indices");
		var rows = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
		if (groups.ValueKind == JsonValueKind.Object)
		{
			foreach (var group in groups.EnumerateObject())
			{
				if (group.Value.ValueKind != JsonValueKind.Array)
					continue;
				foreach (var row in group.Value.EnumerateArray())
					if (Text(row, "indexName") is { } name)
						rows.TryAdd(name, row);
			}
		}

		var indices = new List<MarketIndex>();
		foreach (var (key, label) in FeaturedIndices)
		{
			if (!rows.TryGetValue(key, out var row))
				continue;
			var index = new MarketIndex(label, Number(row, "last"), Number(row, "change"), Number(row, "percChange"));
			if (index.Value != null || index.Change != null || index.PercentChange != null)
				indices.Add(index);
		}
		return new(indices, SourceTime(root, "nseTimestamp"), Text(root, "warning"));
	}

	internal static MarketFeed<StockMover> ParseMovers(JsonElement root, bool gainers)
	{
		// The raw lists overlap by segment and are not guaranteed to be sorted.
		var segment = Field(Field(root, "data"), "allSec");
		var rows = Field(segment, "data");
		var movers = new List<StockMover>();
		if (rows.ValueKind == JsonValueKind.Array)
		{
			foreach (var row in rows.EnumerateArray())
			{
				var symbol = Text(row, "symbol");
				var percent = Number(row, "perChange");
				if (string.IsNullOrEmpty(symbol) || !(gainers ? percent > 0 : percent < 0))
					continue;
				movers.Add(new(symbol, Text(row, "companyName"), Number(row, "ltp"), percent));
			}
		}

		var ranked = gainers
			? movers.OrderByDescending(m => m.PercentChange)
			: movers.OrderBy(m => m.PercentChange);
		return new(ranked.DistinctBy(m => m.Symbol, StringComparer.OrdinalIgnoreCase).Take(5).ToArray(),
			SourceTime(segment, "timestamp"), Text(root, "warning"));
	}

	private static JsonElement Field(JsonElement row, string name) =>
		row.ValueKind == JsonValueKind.Object && row.TryGetProperty(name, out var field) ? field : default;

	private static string? Text(JsonElement row, string name)
	{
		var field = Field(row, name);
		return field.ValueKind == JsonValueKind.String ? field.GetString()?.Trim() : null;
	}

	private static decimal? Number(JsonElement row, string name)
	{
		var field = Field(row, name);
		if (field.ValueKind == JsonValueKind.Number && field.TryGetDecimal(out var number))
			return number;
		return field.ValueKind == JsonValueKind.String &&
			decimal.TryParse(field.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out number)
			? number : null;
	}

	// NSE publishes these wall-clock times in India Standard Time. updatedAt is a cache timestamp.
	private static DateTimeOffset? SourceTime(JsonElement row, string name, string format = "dd-MMM-yyyy HH:mm:ss") =>
		DateTimeOffset.TryParseExact(Text(row, name) + " +05:30", format + " zzz",
			CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;

#if DEBUG
	private static bool HasQuote(JsonElement root, bool intraday)
	{
		if (root.ValueKind != JsonValueKind.Object ||
			!root.TryGetProperty(intraday ? "stock" : "quotes", out var quote))
			return false;

		if (!intraday)
		{
			if (quote.ValueKind != JsonValueKind.Array || quote.GetArrayLength() == 0)
				return false;
			quote = quote[0];
		}

		return quote.ValueKind == JsonValueKind.Object &&
			quote.TryGetProperty("symbol", out var symbol) && symbol.ValueEquals("TCS") &&
			quote.TryGetProperty(intraday ? "lastTradedPrice" : "close", out var price) &&
			price.ValueKind == JsonValueKind.Number;
	}

#endif
	private McpClient Client => client ?? throw new InvalidOperationException("Test the connection first.");

	public async Task DisconnectAsync()
	{
#if DEBUG
		CanQuote = false;
#endif
		await using var previousTransport = transport;
		await using var previousClient = client;
		client = null;
		transport = null;
	}
}
