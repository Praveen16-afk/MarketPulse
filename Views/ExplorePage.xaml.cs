namespace MarketPulse.Views;

public partial class ExplorePage : ContentPage
{
	public ExplorePage()
	{
		InitializeComponent();
	}

	private async void ShowStockDetails(object? sender, EventArgs e)
	{
		await Shell.Current.GoToAsync(nameof(StockDetailsPage));
	}
}
