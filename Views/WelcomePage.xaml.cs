using MarketPulse.ViewModels;

namespace MarketPulse.Views;

public partial class WelcomePage : ContentPage
{
	public WelcomePage(WelcomeViewModel viewModel)
	{
		InitializeComponent();
		BindingContext = viewModel;
	}

	private async void ExploreMarkets(object? sender, EventArgs e)
	{
		await Shell.Current.GoToAsync("//Main/Markets");
		Preferences.Default.Set(AppShell.WelcomeCompleted, true);
	}
}
