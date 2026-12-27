namespace MarketPulse.Views;

public partial class WatchlistPage : ContentPage
{
	public WatchlistPage()
	{
		InitializeComponent();
	}

	private async void OpenExplore(object? sender, EventArgs e)
	{
		await Shell.Current.GoToAsync("//Main/Explore");
	}
}
