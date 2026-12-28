using MarketPulse.ViewModels;

namespace MarketPulse.Views;

public partial class WatchlistPage : ContentPage
{
	private readonly WatchlistViewModel viewModel;
	private bool confirming;

	public WatchlistPage(WatchlistViewModel viewModel)
	{
		InitializeComponent();
		this.viewModel = viewModel;
		BindingContext = viewModel;
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (Window != null)
			Window.Stopped += OnStopped;
		await viewModel.LoadAsync();
	}

	protected override void OnDisappearing()
	{
		if (Window != null)
			Window.Stopped -= OnStopped;
		viewModel.Cancel();
		base.OnDisappearing();
	}

	private void OnStopped(object? sender, EventArgs e) => viewModel.Cancel();

	private async void OpenStock(object? sender, TappedEventArgs e)
	{
		if (e.Parameter is WatchlistRow row)
			await AppShell.OpenStockAsync(row.Symbol, row.Item.CompanyName);
	}

	private async void RemoveStock(object? sender, EventArgs e)
	{
		if (confirming || sender is not Button { CommandParameter: string symbol })
			return;
		confirming = true;
		try
		{
			if (await DisplayAlertAsync("Remove stock?", $"Remove {symbol} from your watchlist?", "Remove", "Cancel"))
				await viewModel.RemoveAsync(symbol);
		}
		finally
		{
			confirming = false;
		}
	}

	private async void OpenExplore(object? sender, EventArgs e)
	{
		await Shell.Current.GoToAsync("//Main/Explore");
	}
}
