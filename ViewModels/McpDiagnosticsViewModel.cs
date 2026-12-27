using System.ComponentModel;
using MarketPulse.Services;

namespace MarketPulse.ViewModels;

public sealed class McpDiagnosticsViewModel : INotifyPropertyChanged
{
	private readonly NseMcpService service;
	private CancellationTokenSource? pending;
	private int serverIndex;
	private bool connected;

	public event PropertyChangedEventHandler? PropertyChanged;
	public Command Connect { get; }
	public Command Discover { get; }
	public Command TestData { get; }
	public bool IsBusy => pending != null;
	public bool IsIdle => !IsBusy;
	public string Status { get; private set; } = "Not connected";
	public string Tools { get; private set; } = "";
	public string Response { get; private set; } = "";
	public string Error { get; private set; } = "";
	public bool HasTools => Tools.Length > 0;
	public bool HasResponse => Response.Length > 0;
	public bool HasError => Error.Length > 0;

	public int ServerIndex
	{
		get => serverIndex;
		set
		{
			if (value == serverIndex || value < 0 || IsBusy)
				return;

			serverIndex = value;
			Reset();
			Refresh();
		}
	}

	public McpDiagnosticsViewModel(NseMcpService service)
	{
		this.service = service;
		Connect = new Command(async () => await RunAsync("Connecting…", ConnectAsync), () => IsIdle);
		Discover = new Command(async () => await RunAsync("Discovering tools…", DiscoverAsync),
			() => IsIdle && connected);
		TestData = new Command(async () => await RunAsync("Requesting TCS…", SampleAsync),
			() => IsIdle && connected && service.CanQuote);
	}

	private async Task ConnectAsync(CancellationToken token)
	{
		var name = await service.ConnectAsync(ServerIndex == 0, token);
		connected = true;
		Status = $"Connected to {name}";
	}

	private async Task DiscoverAsync(CancellationToken token)
	{
		var names = await service.DiscoverAsync(token);
		Tools = string.Join("\n", names);
		Status = $"Connected · {names.Length} tools found";
		if (!service.CanQuote)
			Error = "The expected quote tool or its inputs are unavailable on this server.";
	}

	private async Task SampleAsync(CancellationToken token)
	{
		Response = await service.GetSampleAsync(token);
		Status = "Connected · TCS quote received";
	}

	private async Task RunAsync(string status, Func<CancellationToken, Task> action)
	{
		if (IsBusy)
			return;

		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
		pending = timeout;
		if (action == ConnectAsync)
			Reset();
		Response = Error = "";
		Status = status;
		Refresh();
		try
		{
			await action(timeout.Token);
		}
		catch (InvalidDataException ex)
		{
			Status = "Connected · Data unavailable";
			Error = ex.Message;
		}
		catch (Exception ex)
		{
			Reset();
			Error = ex switch
			{
				OperationCanceledException or TimeoutException => "Request timed out or was cancelled.",
				HttpRequestException { StatusCode: System.Net.HttpStatusCode.TooManyRequests }
					=> "NSE rate limit reached. Wait before trying again.",
				_ => $"{ex.GetType().Name} · {ex.Message}"
			};
			await service.DisconnectAsync();
		}
		finally
		{
			pending = null;
			Refresh();
		}
	}

	public async Task CloseAsync()
	{
		pending?.Cancel();
		Reset();
		await service.DisconnectAsync();
		Refresh();
	}

	private void Reset()
	{
		connected = false;
		Status = "Not connected";
		Tools = Response = Error = "";
	}

	private void Refresh()
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
		Connect.ChangeCanExecute();
		Discover.ChangeCanExecute();
		TestData.ChangeCanExecute();
	}
}
