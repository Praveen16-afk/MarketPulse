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
