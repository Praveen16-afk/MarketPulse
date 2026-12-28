using MarketPulse.ViewModels;

namespace MarketPulse.Views;

public partial class ExplorePage : ContentPage
{
	private readonly ExploreViewModel viewModel;

	public ExplorePage(ExploreViewModel viewModel)
	{
		InitializeComponent();
		this.viewModel = viewModel;
		BindingContext = viewModel;
	}

	private async Task HideKeyboardAsync()
	{
		if (SearchBox.IsSoftInputShowing())
			await SearchBox.HideSoftInputAsync(CancellationToken.None);
		SearchBox.Unfocus();
	}

	private async void DismissKeyboard(object? sender, EventArgs e) => await HideKeyboardAsync();

	private async void OpenSymbol(object? sender, EventArgs e)
	{
		await HideKeyboardAsync();
		if (viewModel.CanOpenSymbol)
			await AppShell.OpenStockAsync(viewModel.Symbol);
	}

	private async void OpenResult(object? sender, TappedEventArgs e)
	{
		if (e.Parameter is string symbol)
		{
			await HideKeyboardAsync();
			await AppShell.OpenStockAsync(symbol);
		}
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		if (Window != null)
			Window.Stopped += OnStopped;
	}

	protected override void OnDisappearing()
	{
		if (Window != null)
			Window.Stopped -= OnStopped;
		viewModel.Cancel();
		base.OnDisappearing();
	}

	private void OnStopped(object? sender, EventArgs e) => viewModel.Cancel();
}
