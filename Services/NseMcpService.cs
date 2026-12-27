using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace MarketPulse.Services;

public sealed class NseMcpService
{
	private McpClient? client;
	private HttpClientTransport? transport;
	private bool intraday;
	private string QuoteTool => intraday ? "cm_get_stock_quote" : "get_bulk_quote";

	public bool CanQuote { get; private set; }

	public async Task<string> ConnectAsync(bool useIntraday, CancellationToken token)
	{
		await DisconnectAsync();
		intraday = useIntraday;
		transport = new HttpClientTransport(new HttpClientTransportOptions
		{
			Endpoint = new Uri(intraday
				? "https://mcp.nseindia.in/cmmkt/mcp"
				: "https://mcp.nseindia.in/bhavcopy/cm/mcp"),
			TransportMode = HttpTransportMode.StreamableHttp,
			EnableStandaloneGetStream = false,
			MaxReconnectionAttempts = 0
		});

		client = await McpClient.CreateAsync(transport, new McpClientOptions
		{
			ClientInfo = new() { Name = "MarketPulse", Version = "1.0" },
			ProtocolVersion = "2025-11-25"
		}, cancellationToken: token);
		return client.ServerInfo?.Name ?? "NSE MCP";
	}

	public async Task<string[]> DiscoverAsync(CancellationToken token)
	{
		CanQuote = false;
		var tools = await Client.ListToolsAsync(cancellationToken: token);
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
		var result = await Client.CallToolAsync(request, cancellationToken: token);
		var text = result.StructuredContent?.GetRawText()
			?? result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text;
		if (result.IsError == true || string.IsNullOrWhiteSpace(text))
			throw new InvalidDataException(string.IsNullOrWhiteSpace(text) ? "NSE returned no data." : text);

		var root = JsonElement.Parse(text);
		if (!HasQuote(root, intraday))
			throw new InvalidDataException($"No usable TCS quote from {QuoteTool}.\n{text}");

		return text;
	}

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

	private McpClient Client => client ?? throw new InvalidOperationException("Test the connection first.");

	public async Task DisconnectAsync()
	{
		CanQuote = false;
		await using var previousTransport = transport;
		await using var previousClient = client;
		client = null;
		transport = null;
	}
}
