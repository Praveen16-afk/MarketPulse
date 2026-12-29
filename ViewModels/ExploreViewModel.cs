using System.ComponentModel;
using MarketPulse.Data;
using MarketPulse.Models;
using MarketPulse.Services;

namespace MarketPulse.ViewModels;

public sealed class ExploreViewModel : INotifyPropertyChanged
{
	private readonly NseMcpService service;
	private readonly WatchlistDatabase watchlist;
	private HashSet<string> saved = [];
	private CancellationTokenSource? pending;
	private string query = "";
	private bool searched;

	public ExploreViewModel(NseMcpService service, WatchlistDatabase watchlist)
	{
		this.watchlist = watchlist;
		this.service = service;
		service.Cache.Cleared += OnCacheCleared;
		SearchCommand = new Command(async () => await SearchAsync());
	}

	public event PropertyChangedEventHandler? PropertyChanged;
	public Command SearchCommand { get; }
	public IReadOnlyList<StockSearchResult> Results { get; private set; } = [];
	public string? Error { get; private set; }
	public bool HasError => Error != null;
	public bool IsBusy => pending != null;
	public bool IsIdle => !IsBusy;
	public bool CanSearch => IsIdle && Query.Trim().Length > 0;
	public bool HasResults => Results.Count > 0;
	public bool ShowIntro => !searched && IsIdle;
	public bool NoMatches => searched && IsIdle && !HasError && !HasResults;
	public string Symbol => Query.Trim().ToUpperInvariant();
	public bool CanOpenSymbol => CanSearch && Symbol.Length <= 32 && Symbol.Any(char.IsAsciiLetterOrDigit)
		&& Symbol.All(c => char.IsAsciiLetterOrDigit(c) || c is '&' or '-' or '.' or '_')
		&& !Results.Any(r => r.Symbol.Equals(Symbol, StringComparison.OrdinalIgnoreCase));

	public string Query
	{
		get => query;
		set
		{
			value ??= "";
			if (query == value)
				return;

			Cancel();
			query = value;
			searched = false;
			Error = null;
			Results = [];
			Notify();
		}
	}

	private void OnCacheCleared(object? sender, EventArgs e)
	{
		Cancel();
		Results = [];
		searched = false;
		Error = null;
		Notify();
	}

	public async Task UpdateBookmarksAsync()
	{
		saved = await watchlist.GetSavedSymbolsAsync();
		if (HasResults)
		{
			Results = MarkSaved(Results);
			PropertyChanged?.Invoke(this, new(nameof(Results)));
		}
	}

	private StockSearchResult[] MarkSaved(IReadOnlyList<StockSearchResult> rows) =>
		rows.Select(row => row with { IsSaved = saved.Contains(row.Symbol) }).ToArray();

	private async Task SearchAsync()
	{
		if (!CanSearch)
			return;

		var term = Query.Trim();
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
		pending = timeout;
		searched = true;
		Error = null;
		Results = [];
		Notify();
		try
		{
			var results = await service.SearchStocksAsync(term, timeout.Token);
			timeout.Token.ThrowIfCancellationRequested();
			Results = MarkSaved(results);
		}
		catch (Exception ex)
		{
			if (searched)
				Error = ex is TimeoutException or OperationCanceledException
					? "Search timed out. Try again."
					: "Couldn’t search NSE. Check your connection and try again.";
		}
		finally
		{
			pending = null;
			Notify();
		}
	}

	public void Cancel()
	{
		if (pending == null)
			return;
		searched = false;
		pending.Cancel();
	}

	private void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}
