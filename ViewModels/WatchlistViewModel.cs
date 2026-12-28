using System.ComponentModel;
using MarketPulse.Data;
using MarketPulse.Models;
using MarketPulse.Services;

namespace MarketPulse.ViewModels;

public sealed record WatchlistRow(WatchlistItem Item, ClosingQuote? Quote)
{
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
	private readonly Dictionary<string, ClosingQuote> quotes = new();
	private readonly HashSet<string> requested = [];
	private CancellationTokenSource? pending;
	private bool loaded;
	private bool removing;

	public WatchlistViewModel(WatchlistDatabase database, NseMcpService service)
	{
		this.database = database;
		this.service = service;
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

	public async Task LoadAsync(bool refresh = false)
	{
		if (pending != null || removing)
			return;
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
		pending = timeout;
		IsRefreshing = refresh;
		Notify();
		try
		{
			var items = await database.GetAllAsync();
			timeout.Token.ThrowIfCancellationRequested();
			Rows = items.Select(item => new WatchlistRow(item, quotes.GetValueOrDefault(item.Symbol))).ToArray();
			loaded = true;
			var symbols = items.Select(item => item.Symbol).ToHashSet();
			requested.IntersectWith(symbols);
			var needed = symbols.Where(s => refresh || !requested.Contains(s)).ToArray();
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
			foreach (var quote in data)
				if (!quotes.TryGetValue(quote.Symbol, out var old) || quote.Date >= old.Date)
					quotes[quote.Symbol] = quote;
			Rows = Rows.Select(row => row with { Quote = quotes.GetValueOrDefault(row.Symbol) }).ToArray();
			if (data.Where(q => q.Close != null).Select(q => q.Symbol).Distinct().Count() < needed.Length
				|| Rows.Any(r => r.Quote?.Close == null))
				Error = "Some closes are unavailable or out of date. Pull to retry.";
		}
		catch (Exception ex)
		{
			Error = ex switch
			{
				SQLite.SQLiteException or IOException => "Couldn’t read your watchlist. Pull to retry.",
				TimeoutException or OperationCanceledException => "Refresh interrupted. Pull to retry.",
				_ => "Couldn’t update NSE closes. Previous prices may be out of date."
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
			quotes.Remove(symbol);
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
