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
	private Cached<MarketFeed<MarketIndex>>? indices;
	private Cached<MarketFeed<StockMover>>? gainers;
	private Cached<MarketFeed<StockMover>>? losers;

	public event PropertyChangedEventHandler? PropertyChanged;
	public Command RefreshCommand { get; }
	public Command RetryCommand => RefreshCommand;
	public Command<string> SelectMoversCommand { get; }

	public IReadOnlyList<MarketIndex> Indices => indices?.Value.Items ?? [];
	public IReadOnlyList<StockMover> Gainers => gainers?.Value.Items ?? [];
	public IReadOnlyList<StockMover> Losers => losers?.Value.Items ?? [];
	public bool ShowGainers { get; private set; } = true;
	public IReadOnlyList<StockMover> Movers { get; private set; } = [];
	public bool NoMovers => (ShowGainers ? Gainers : Losers).Count == 0;
	public bool NoIndices => Indices.Count == 0;
	public bool HasData => indices != null || gainers != null || losers != null;
	public bool IsLoading => pending != null && !HasData;
	public bool IsRefreshing => pending != null && HasData;
	public bool IsIdle => pending == null;
	public bool IsStale { get; private set; }
	public string? Error { get; private set; }
	public bool HasError => Error != null;
	public DateTimeOffset? IndexFetched => indices?.Fetched;
	public DateTimeOffset? MoversFetched => (ShowGainers ? gainers : losers)?.Fetched;
	public string IndexTime => SourceLabel(indices?.Value.SourceTime);
	public string MoversTime => SourceLabel((ShowGainers ? gainers : losers)?.Value.SourceTime);

	private static string SourceLabel(DateTimeOffset? time) =>
		time is null ? "NSE time unavailable" : $"NSE · {time:dd MMM yyyy, HH:mm} IST";

	public MarketsViewModel(NseMcpService service, WatchlistDatabase watchlist)
	{
		this.watchlist = watchlist;
		this.service = service;
		service.Cache.Cleared += OnCacheCleared;
		RefreshCommand = new Command(async () => await RefreshAsync());
		SelectMoversCommand = new Command<string>(selection =>
		{
			if (ShowGainers == (selection == "Gainers")) return;
			ShowGainers = selection == "Gainers";
			Notify();
		});
	}

	public async Task LoadOnceAsync()
	{
		indices = service.Cache.Get<MarketFeed<MarketIndex>>("indices");
		gainers = service.Cache.Get<MarketFeed<StockMover>>("gainers");
		losers = service.Cache.Get<MarketFeed<StockMover>>("losers");
		var fetch = !visited && !HasData;
		visited = true;
		Notify();
		var task = fetch ? RefreshAsync() : Task.CompletedTask;
		saved = await watchlist.GetSavedSymbolsAsync();
		if (UpdateMovers()) PropertyChanged?.Invoke(this, new(nameof(Movers)));
		await task;
	}

	private void OnCacheCleared(object? sender, EventArgs args)
	{
		Cancel();
		indices = null;
		gainers = losers = null;
		IsStale = false;
		Error = visited ? "Market cache cleared. Refresh to load prices." : null;
		Notify();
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
		var generation = service.Cache.Generation;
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

		if (generation == service.Cache.Generation && !cancelled)
		{
			// A partial refresh must not re-date or erase a more complete section.
			IsStale = false;
			indices = Merge("indices", indices, nextIndices);
			gainers = Merge("gainers", gainers, nextGainers);
			losers = Merge("losers", losers, nextLosers);
			Error = issues.Count > 0 ? string.Join(" ", issues.Distinct()) : null;
		}
		else if (generation == service.Cache.Generation && !HasData)
			Error = "Refresh cancelled. Retry to load prices.";
		pending = null;
		Notify();

		Cached<MarketFeed<T>>? Merge<T>(string key, Cached<MarketFeed<T>>? old, MarketFeed<T>? next)
		{
			if (next == null || (old != null && (next.Items.Count < old.Value.Items.Count ||
				next.SourceTime < old.Value.SourceTime)))
			{
				if (old != null)
				{
					IsStale = true;
					issues.Add("Previous values retained for unavailable sections.");
				}
				return old;
			}
			return service.Cache.Put(key, next, generation, 2);
		}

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

	private bool UpdateMovers()
	{
		var source = ShowGainers ? Gainers : Losers;
		var rows = source.Select(m => saved.Contains(m.Symbol) ? m with { IsSaved = true } : m).ToArray();
		if (rows.SequenceEqual(Movers)) return false;
		Movers = rows;
		return true;
	}

	private void Notify()
	{
		UpdateMovers();
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
	}
}
