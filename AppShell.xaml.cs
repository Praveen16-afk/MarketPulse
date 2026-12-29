namespace MarketPulse;

public partial class AppShell : Shell
{
	internal const string WelcomeCompleted = "WelcomeCompleted";
	private bool openingStock;

	public AppShell()
	{
		InitializeComponent();
		if (MainActivity.OpeningReminder)
		{
			// A cold reminder tap must not first visit Markets and trigger its foreground fetch.
			MainTabs.CurrentItem = MainTabs.Items.First(tab => tab.Items.Any(page => page.Route == "Updates"));
			CurrentItem = MainTabs;
		}
		else if (Preferences.Default.Get(WelcomeCompleted, false))
			CurrentItem = MainTabs;
	}

	internal static async Task OpenStockAsync(string symbol, string? companyName = null)
	{
		if (Current is not AppShell shell || shell.openingStock || shell.CurrentPage is Views.StockDetailsPage)
			return;

		shell.openingStock = true;
		try
		{
			var parameters = new ShellNavigationQueryParameters { ["Symbol"] = symbol };
			if (!string.IsNullOrWhiteSpace(companyName))
				parameters["CompanyName"] = companyName;
			await shell.GoToAsync(nameof(Views.StockDetailsPage), parameters);
		}
		finally
		{
			shell.openingStock = false;
		}
	}
}
