using System.ComponentModel;
using MarketPulse.Data;
using MarketPulse.Models;
using MarketPulse.Services;

namespace MarketPulse.ViewModels;

public sealed record WatchlistRow(WatchlistItem Item, Cached<ClosingQuote>? Snapshot)
{
	public ClosingQuote? Quote => Snapshot?.Value;
	public DateTimeOffset? Fetched => Snapshot?.Fetched;
	public string Symbol => Item.Symbol;
	public bool HasName => !string.IsNullOrWhiteSpace(Item.CompanyName);
	public string TradingDay => Quote?.Date.ToString("dd MMM yyyy") ?? "Close unavailable";
	public string Price => Quote?.Close is decimal close ? $"₹{close:N2}" : "N/A";
	public string Change => Quote?.PercentChange is decimal change ? $"{change:+0.00;-0.00;0.00}%" : "N/A";
	public int Direction => Math.Sign(Quote?.PercentChange ?? 0);
}

public sealed class WatchlistViewModel : INotifyPropertyChanged
{
	private readonly WatchlistDatabase database;
	private readonly NseMcpService service;
	private readonly HashSet<string> requested = [];
	private CancellationTokenSource? pending;
	private bool loaded;
	private bool removing;

	public WatchlistViewModel(WatchlistDatabase database, NseMcpService service)
	{
		this.database = database;
		this.service = service;
		service.Cache.Cleared += OnCacheCleared;
		RefreshCommand = new Command(async () => await LoadAsync(true));
	}

	public event PropertyChangedEventHandler? PropertyChanged;
	public Command RefreshCommand { get; }
	public IReadOnlyList<WatchlistRow> Rows { get; private set; } = [];
	public bool IsEmpty => loaded && Rows.Count == 0;
	public bool HasRows => Rows.Count > 0;
	public bool IsRefreshing { get; private set; }
	public bool IsLoading => pending != null && !IsRefreshing;
	public string? Error { get; private set; }
	public bool HasError => Error != null;

	private void OnCacheCleared(object? sender, EventArgs e)
	{
		Cancel();
		Rows = Rows.Select(row => row with { Snapshot = null }).ToArray();
		Error = HasRows ? "Market cache cleared. Pull to refresh." : null;
		Notify();
	}

	public async Task LoadAsync(bool refresh = false)
	{
		if (pending != null || removing)
			return;
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
		var generation = service.Cache.Generation;
		pending = timeout;
		IsRefreshing = refresh;
		Notify();
		try
		{
			var items = await database.GetAllAsync();
			timeout.Token.ThrowIfCancellationRequested();
			Rows = items.Select(item => new WatchlistRow(item, service.Cache.Get<ClosingQuote>(item.Symbol))).ToArray();
			loaded = true;
			var symbols = items.Select(item => item.Symbol).ToHashSet();
			requested.IntersectWith(symbols);
			var needed = Rows.Where(row => refresh || (row.Quote == null && !requested.Contains(row.Symbol)))
				.Select(row => row.Symbol).ToArray();
			if (needed.Length == 0)
			{
				if (IsEmpty) Error = null;
				return;
			}

			// Show the local list immediately. Only fetch newly saved symbols or explicit refreshes.
			Error = null;
			Notify();
			requested.UnionWith(needed);
			var data = await service.GetClosingQuotesAsync(needed, timeout.Token);
			timeout.Token.ThrowIfCancellationRequested();
			var next = data.Where(q => q.Close > 0).GroupBy(q => q.Symbol)
				.ToDictionary(g => g.Key, g => g.OrderByDescending(q => q.Date).First());
			var updated = 0;
			Rows = Rows.Select(row =>
			{
				if (!next.TryGetValue(row.Symbol, out var quote) || quote.Date < row.Quote?.Date)
					return row;
				updated++;
				return row with { Snapshot = service.Cache.Put(row.Symbol, quote, generation, 256) };
			}).ToArray();
			if (updated < needed.Length || Rows.Any(r => r.Quote == null))
				Error = "Some closes are stale or unavailable. Pull to retry.";
		}
		catch (Exception ex)
		{
			if (generation != service.Cache.Generation)
				return;
			Error = ex switch
			{
				SQLite.SQLiteException or IOException => "Couldn’t read your watchlist. Pull to retry.",
				TimeoutException or OperationCanceledException => "Refresh interrupted. Cached closes may be stale.",
				_ => Rows.Any(row => row.Quote != null) ? "Couldn’t update NSE closes. Cached prices may be stale."
					: "NSE closes unavailable. Your saved stocks are still here."
			};
		}
		finally
		{
			pending = null;
			IsRefreshing = false;
			Notify();
		}
	}

	public async Task RemoveAsync(string symbol)
	{
		if (removing)
			return;
		removing = true;
		try
		{
			await database.RemoveAsync(symbol);
			Rows = Rows.Where(row => row.Symbol != symbol).ToArray();
			requested.Remove(symbol);
			if (IsEmpty) Error = null;
		}
		catch (Exception)
		{
			Error = "Couldn’t remove the stock. Try again.";
		}
		finally
		{
			removing = false;
			Notify();
		}
	}

	public void Cancel() => pending?.Cancel();
	private void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}
