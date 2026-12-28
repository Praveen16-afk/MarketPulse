using System.ComponentModel;
using System.Net;
using MarketPulse.Models;
using MarketPulse.Services;

namespace MarketPulse.ViewModels;

public sealed class StockDetailsViewModel : INotifyPropertyChanged
{
	private readonly NseMcpService service;
	private CancellationTokenSource? pending;
	private bool cancelled;
	private bool requested;

	public StockDetailsViewModel(NseMcpService service)
	{
		this.service = service;
		RefreshCommand = new Command(async () => await RefreshAsync());
	}

	public event PropertyChangedEventHandler? PropertyChanged;
	public Command RefreshCommand { get; }
	public string Symbol { get; private set; } = "";
	public StockQuote? Quote { get; private set; }
	public bool HasQuote => Quote != null;
	public bool IsBusy => pending != null;
	public bool IsIdle => !IsBusy;
	public string? Error { get; private set; }
	public bool HasError => Error != null;
	public bool CanRetry => HasError && !NotFound && IsIdle;
	public bool NotFound { get; private set; }
	public bool IsStale => HasError && HasQuote;

	public string CompanyText => string.IsNullOrWhiteSpace(Quote?.CompanyName) ? "Company name · N/A" : Quote.CompanyName;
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

	public Task LoadAsync(string symbol)
	{
		if (requested)
			return Task.CompletedTask;
		requested = true;
		Symbol = symbol.Trim().ToUpperInvariant();
		return RefreshAsync();
	}

	private async Task RefreshAsync()
	{
		if (IsBusy || Symbol.Length == 0)
			return;

		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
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
			else
				Quote = quote;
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

	public void Cancel()
	{
		cancelled = true;
		pending?.Cancel();
	}

	private void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}
