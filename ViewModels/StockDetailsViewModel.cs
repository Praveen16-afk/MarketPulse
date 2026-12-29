using System.ComponentModel;
using System.Net;
using MarketPulse.Data;
using MarketPulse.Models;
using MarketPulse.Services;

namespace MarketPulse.ViewModels;

public sealed class StockDetailsViewModel : INotifyPropertyChanged
{
	private readonly NseMcpService service;
	private readonly WatchlistDatabase watchlist;
	private string? companyName;
	private bool saving;
	private bool bookmarkLoaded;
	private CancellationTokenSource? pending;
	private CancellationTokenSource? historyRequest;
	private bool cancelled;
	private bool requested;

	public StockDetailsViewModel(NseMcpService service, WatchlistDatabase watchlist)
	{
		this.service = service;
		this.watchlist = watchlist;
		BookmarkCommand = new Command(async () => await ToggleBookmarkAsync());
		RefreshCommand = new Command(async () => await RefreshAsync());
	}

	public event PropertyChangedEventHandler? PropertyChanged;
	public Command RefreshCommand { get; }
	public Command BookmarkCommand { get; }
	public bool Saved { get; private set; }
	public bool CanBookmark => !saving && (Saved || HasQuote);
	public string BookmarkIcon => Saved ? "★" : "☆";
	public string BookmarkLabel => Saved ? "Remove from watchlist" : "Add to watchlist";
	public string? BookmarkError { get; private set; }
	public bool HasBookmarkError => BookmarkError != null;
	public string Symbol { get; private set; } = "";
	public StockQuote? Quote { get; private set; }
	public DateTimeOffset? QuoteFetched { get; private set; }
	public bool CanShowHistory => HasQuote || History != null || service.HasHistory(Symbol);
	public bool HasQuote => Quote != null;
	public bool IsBusy => pending != null;
	public bool IsIdle => !IsBusy && !LoadingHistory;
	public bool LoadingHistory => historyRequest != null;
	public StockHistory? History { get; private set; }
	public string Range { get; private set; } = "1M";
	public string RequestedRange { get; private set; } = "1M";
	public DateTimeOffset? HistoryFetched => History?.Fetched;
	public string? HistoryError { get; private set; }
	public bool HasHistoryError => HistoryError != null;
	public string? Error { get; private set; }
	public bool HasError => Error != null;
	public bool CanRetry => HasError && (!NotFound || HasQuote) && IsIdle;
	public bool NotFound { get; private set; }
	public bool IsStale => HasError && HasQuote;

	public string CompanyText => Quote?.CompanyName ?? companyName ?? "Company name · N/A";
	public string PriceText => Quote?.Price is decimal price ? $"₹{price:N2}" : "N/A";
	public int Direction => Math.Sign(Quote?.Change ?? Quote?.PercentChange ?? 0);
	public string ChangeText
	{
		get
		{
			var change = Quote?.Change?.ToString("+0.00;-0.00;0.00") ?? "N/A";
			var percent = Quote?.PercentChange is decimal p ? $"{p:+0.00;-0.00;0.00}%" : "N/A";
			return $"{change}  ({percent})";
		}
	}
	public string TimeText => Quote?.SourceTime is DateTimeOffset time
		? $"As of {time:dd MMM yyyy, HH:mm:ss} IST" : "As of N/A";

	public Task LoadAsync(string symbol, string? name)
	{
		if (requested)
			return ReadBookmarkAsync();
		requested = true;
		Symbol = symbol.Trim().ToUpperInvariant();
		companyName = name;
		if (service.Cache.Get<StockQuote>(Symbol) is { } cached)
		{
			Quote = cached.Value;
			QuoteFetched = cached.Fetched;
			Notify();
			return ReadBookmarkAsync();
		}
		return Task.WhenAll(ReadBookmarkAsync(), RefreshAsync());
	}

	private async Task ReadBookmarkAsync()
	{
		if (saving)
			return;
		saving = true;
		try
		{
			var entry = await watchlist.FindAsync(Symbol);
			Saved = entry != null;
			companyName ??= entry?.CompanyName;
			bookmarkLoaded = true;
			BookmarkError = null;
		}
		catch (Exception)
		{
			bookmarkLoaded = false;
			BookmarkError = "Couldn’t read your watchlist. Tap the star to retry.";
		}
		finally
		{
			saving = false;
			Notify();
		}
	}

	private async Task ToggleBookmarkAsync()
	{
		if (!CanBookmark)
			return;
		if (!bookmarkLoaded)
		{
			await ReadBookmarkAsync();
			return;
		}
		saving = true;
		Saved = !Saved;
		BookmarkError = null;
		Notify();
		try
		{
			if (Saved)
				await watchlist.SaveAsync(Symbol, Quote?.CompanyName ?? companyName);
			else
				await watchlist.RemoveAsync(Symbol);
		}
		catch (Exception)
		{
			Saved = !Saved;
			BookmarkError = "Couldn’t update your watchlist. Try again.";
		}
		finally
		{
			saving = false;
			Notify();
		}
	}

	private async Task RefreshAsync()
	{
		if (!IsIdle || Symbol.Length == 0)
			return;

		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
		var generation = service.Cache.Generation;
		pending = timeout;
		cancelled = false;
		NotFound = false;
		Error = null;
		Notify();
		try
		{
			var quote = await service.GetStockQuoteAsync(Symbol, timeout.Token);
			timeout.Token.ThrowIfCancellationRequested();
			if (quote == null)
			{
				NotFound = true;
				Error = $"NSE couldn’t find {Symbol}. Go back and check the symbol.";
			}
			else if (quote.Price is not > 0 || quote.SourceTime < Quote?.SourceTime)
				Error = "NSE didn’t return a usable price. Try again.";
			else
			{
				var cached = service.Cache.Put(Symbol, quote, generation, 128);
				Quote = cached.Value;
				QuoteFetched = cached.Fetched;
			}
		}
		catch (Exception ex)
		{
			Error = ex switch
			{
				OperationCanceledException when cancelled => "Quote request cancelled.",
				OperationCanceledException or TimeoutException => "NSE took too long to respond.",
				HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } =>
					"NSE request limit reached. Wait before retrying.",
				HttpRequestException => "Couldn’t reach NSE. Check your connection.",
				_ => "NSE didn’t return a usable quote. Try again."
			};
		}
		finally
		{
			pending = null;
			Notify();
		}
	}

	public async Task LoadHistoryAsync(string range, bool refresh)
	{
		if (!IsIdle || !CanShowHistory)
			return;

		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
		historyRequest = timeout;
		cancelled = false;
		RequestedRange = range;
		HistoryError = null;
		Notify();
		try
		{
			var history = await service.GetStockHistoryAsync(Symbol, range, timeout.Token, refresh);
			timeout.Token.ThrowIfCancellationRequested();
			if (history.Prices.Count == 0)
				HistoryError = "No NSE trading sessions available for this period.";
			else
			{
				History = history;
				Range = range;
			}
		}
		catch (Exception ex)
		{
			HistoryError = ex switch
			{
				OperationCanceledException when cancelled => "History request cancelled.",
				OperationCanceledException or TimeoutException => "NSE history took too long to load.",
				ArgumentOutOfRangeException => "This period is unavailable. Select a shorter range.",
				InvalidDataException => "No usable history for this period. Try again or choose another range.",
				HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } =>
					"NSE request limit reached. Wait before retrying.",
				HttpRequestException => "Couldn’t reach NSE. Check your connection.",
				_ => "History unavailable. Retry or select a shorter range."
			};
			if (History != null)
				HistoryError += $" Showing the previous {Range} chart. It may be stale.";
		}
		finally
		{
			historyRequest = null;
			Notify();
		}
	}

	public void Cancel()
	{
		cancelled = true;
		pending?.Cancel();
		historyRequest?.Cancel();
	}

	private void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}
