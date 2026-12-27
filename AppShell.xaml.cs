namespace MarketPulse;

public partial class AppShell : Shell
{
	internal const string WelcomeCompleted = "WelcomeCompleted";

	public AppShell()
	{
		InitializeComponent();
		if (Preferences.Default.Get(WelcomeCompleted, false))
			CurrentItem = MainTabs;
	}
}
