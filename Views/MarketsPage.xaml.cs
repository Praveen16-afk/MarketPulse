using MarketPulse.ViewModels;

namespace MarketPulse.Views;

public partial class MarketsPage : ContentPage
{
	private readonly MarketsViewModel viewModel;

	public MarketsPage(MarketsViewModel viewModel)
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
		await viewModel.LoadOnceAsync();
	}

	protected override void OnDisappearing()
	{
		if (Window != null)
			Window.Stopped -= OnStopped;
		viewModel.Cancel();
		base.OnDisappearing();
	}

	private void OnStopped(object? sender, EventArgs e) => viewModel.Cancel();

	private async void OpenMover(object? sender, TappedEventArgs e)
	{
		if (e.Parameter is Models.StockMover mover)
			await AppShell.OpenStockAsync(mover.Symbol, mover.CompanyName);
	}
}
