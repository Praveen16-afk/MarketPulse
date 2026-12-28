using System.ComponentModel;
using System.Net;
using System.Text.Json;
using MarketPulse.Data;
using MarketPulse.Models;
using MarketPulse.Services;
using ModelContextProtocol;

namespace MarketPulse.ViewModels;

public sealed class MarketsViewModel : INotifyPropertyChanged
{
	private readonly NseMcpService service;
	private readonly WatchlistDatabase watchlist;
	private HashSet<string> saved = [];
	private CancellationTokenSource? pending;
	private bool visited;
	private bool cancelled;
	private MarketFeed<MarketIndex>? indices;
	private MarketFeed<StockMover>? gainers;
	private MarketFeed<StockMover>? losers;

	public event PropertyChangedEventHandler? PropertyChanged;
	public Command RefreshCommand { get; }
	public Command RetryCommand => RefreshCommand;
	public Command<string> SelectMoversCommand { get; }

	public IReadOnlyList<MarketIndex> Indices => indices?.Items ?? [];
	public IReadOnlyList<StockMover> Gainers => gainers?.Items ?? [];
	public IReadOnlyList<StockMover> Losers => losers?.Items ?? [];
	public bool ShowGainers { get; private set; } = true;
	public IReadOnlyList<StockMover> Movers => (ShowGainers ? Gainers : Losers)
		.Select(m => m with { IsSaved = saved.Contains(m.Symbol) }).ToArray();
	public bool NoMovers => (ShowGainers ? Gainers : Losers).Count == 0;
	public bool NoIndices => Indices.Count == 0;
	public bool HasData => LastSuccessfulFetch != null;
	public bool IsLoading => pending != null && !HasData;
	public bool IsRefreshing => pending != null && HasData;
	public bool IsIdle => pending == null;
	public bool IsStale { get; private set; }
	public string? Error { get; private set; }
	public bool HasError => Error != null;
	public DateTimeOffset? LastSuccessfulFetch { get; private set; }
	public string FetchLabel => $"Fetched {LastSuccessfulFetch:dd MMM yyyy, HH:mm:ss} IST";
	public string IndexTime => SourceLabel(indices?.SourceTime);
	public string MoversTime => SourceLabel((ShowGainers ? gainers : losers)?.SourceTime);

	private static string SourceLabel(DateTimeOffset? time) =>
		time is null ? "NSE time unavailable" : $"NSE · {time:dd MMM yyyy, HH:mm} IST";

	public MarketsViewModel(NseMcpService service, WatchlistDatabase watchlist)
	{
		this.watchlist = watchlist;
		this.service = service;
		RefreshCommand = new Command(async () => await RefreshAsync());
		SelectMoversCommand = new Command<string>(selection =>
		{
			ShowGainers = selection == "Gainers";
			Notify();
		});
	}

	public async Task LoadOnceAsync()
	{
		var fetch = !visited;
		visited = true;
		var task = fetch ? RefreshAsync() : Task.CompletedTask;
		saved = await watchlist.GetSavedSymbolsAsync();
		PropertyChanged?.Invoke(this, new(nameof(Movers)));
		await task;
	}

	public void Cancel()
	{
		cancelled = true;
		pending?.Cancel();
	}

	private async Task RefreshAsync()
	{
		if (pending != null)
			return;

		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
		cancelled = false;
		pending = timeout;
		Error = null;
		Notify();

		MarketFeed<MarketIndex>? nextIndices = null;
		MarketFeed<StockMover>? nextGainers = null, nextLosers = null;
		var issues = new List<string>();
		try
		{
			try
			{
				await service.ConnectAsync(true, timeout.Token);
				nextIndices = await ReadAsync("Indices", service.GetIndicesAsync, 6);
				nextGainers = await ReadAsync("Gainers", service.GetGainersAsync, 5);
				nextLosers = await ReadAsync("Losers", service.GetLosersAsync, 5);
			}
			finally
			{
				await service.DisconnectAsync();
			}
			timeout.Token.ThrowIfCancellationRequested();
		}
		catch (Exception ex)
		{
			issues.Add(ex switch
			{
				OperationCanceledException when cancelled => "Refresh cancelled.",
				TimeoutException or OperationCanceledException => "NSE took too long to respond.",
				HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } =>
					"NSE request limit reached. Wait before retrying.",
				HttpRequestException => "Couldn’t reach NSE. Check your connection.",
				_ => "Couldn’t load market data from NSE."
			});
		}

		// Never give a cached section a new fetch time after a failed refresh.
		var anyData = nextIndices != null || nextGainers != null || nextLosers != null;
		IsStale = HasData && (timeout.IsCancellationRequested || nextIndices == null || nextGainers == null ||
			nextLosers == null || nextIndices.Items.Count < Indices.Count ||
			nextGainers.Items.Count < Gainers.Count || nextLosers.Items.Count < Losers.Count);
		if (anyData && !IsStale && !cancelled)
		{
			indices = nextIndices;
			gainers = nextGainers;
			losers = nextLosers;
			LastSuccessfulFetch = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromMinutes(330));
		}

		Error = issues.Count > 0 ? string.Join(" ", issues.Distinct()) : null;
		pending = null;
		Notify();

		async Task<MarketFeed<T>?> ReadAsync<T>(string label, Func<CancellationToken, Task<MarketFeed<T>>> read, int count)
		{
			timeout.Token.ThrowIfCancellationRequested();
			try
			{
				var feed = await read(timeout.Token);
				if (!string.IsNullOrWhiteSpace(feed.Warning))
					issues.Add(feed.Warning);
				if (feed.Items.Count > 0)
				{
					if (feed.Items.Count < count)
						issues.Add($"{label} incomplete.");
					return feed;
				}
			}
			catch (Exception ex) when (ex is InvalidDataException or JsonException or McpProtocolException)
			{
				// Continue with the remaining sections if one tool returns unusable data.
			}
			issues.Add($"{label} unavailable.");
			return null;
		}
	}

	private void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}
