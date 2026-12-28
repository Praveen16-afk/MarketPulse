namespace MarketPulse;

public partial class AppShell : Shell
{
	internal const string WelcomeCompleted = "WelcomeCompleted";
	private bool openingStock;

	public AppShell()
	{
		InitializeComponent();
		if (Preferences.Default.Get(WelcomeCompleted, false))
			CurrentItem = MainTabs;
	}

	internal static async Task OpenStockAsync(string symbol)
	{
		if (Current is not AppShell shell || shell.openingStock || shell.CurrentPage is Views.StockDetailsPage)
			return;

		shell.openingStock = true;
		try
		{
			await shell.GoToAsync(nameof(Views.StockDetailsPage), new ShellNavigationQueryParameters
			{
				["Symbol"] = symbol
			});
		}
		finally
		{
			shell.openingStock = false;
		}
	}
}
