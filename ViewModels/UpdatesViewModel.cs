using System.ComponentModel;
using MarketPulse.Models;
using MarketPulse.Services;

namespace MarketPulse.ViewModels;

public sealed record DigestEntry(MarketDigest Digest, bool StartsDate)
{
	public string Date => Digest.Generated.ToString("dddd, dd MMM yyyy");
}

public sealed class UpdatesViewModel : INotifyPropertyChanged
{
	private readonly MarketDigestService service;
	private CancellationTokenSource? pending;
	private bool weekly;

	public UpdatesViewModel(MarketDigestService service, MarketCache cache)
	{
		this.service = service;
		cache.Cleared += OnCleared;
		GenerateCommand = new Command(async () => await GenerateAsync());
	}

	public event PropertyChangedEventHandler? PropertyChanged;
	public Command GenerateCommand { get; }
	public MarketDigest? Latest { get; private set; }
	public IReadOnlyList<DigestEntry> Earlier { get; private set; } = [];
	public bool HasEarlier => Earlier.Count > 0;
	public bool HasLatest => Latest != null;
	public bool IsEmpty => !HasLatest && IsIdle && !HasError;
	public bool IsLoading => pending != null;
	public bool IsIdle => !IsLoading;
	public string? Error { get; private set; }
	public bool HasError => Error != null;
	public bool Weekly
	{
		get => weekly;
		set
		{
			if (weekly == value) return;
			weekly = value;
			Error = null;
			Notify();
		}
	}
	public string Description => Weekly
		? "Compare two completed weeks of watchlist closes. Requests missing history for up to five stocks."
		: "Uses cached indices, movers and watchlist closes. Refresh Markets or Watchlist first for newer data.";

	public void Reload()
	{
		var items = service.GetHistory();
		Latest = items.FirstOrDefault();
		Earlier = items.Skip(1).Select((item, index) => new DigestEntry(item,
			index == 0 || items[index].Generated.Date != item.Generated.Date)).ToArray();
		Notify();
	}

	private async Task GenerateAsync()
	{
		if (IsLoading) return;
		using var request = new CancellationTokenSource();
		pending = request;
		Error = null;
		Notify();
		try
		{
			await service.GenerateAsync(Weekly ? DigestType.Weekly : DigestType.Manual, request.Token);
		}
		catch (OperationCanceledException) when (request.IsCancellationRequested) { }
		catch (Exception ex)
		{
			Error = ex is InvalidDataException ? ex.Message : "Couldn’t generate a digest. Please try again.";
		}
		finally
		{
			pending = null;
			Reload();
		}
	}

	private void OnCleared(object? sender, EventArgs args)
	{
		Cancel();
		Error = null;
		Reload();
	}

	public void Cancel() => pending?.Cancel();
	private void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}
