namespace MarketPulse.ViewModels;

public sealed class WelcomeViewModel
{
	public string Title => AppInfo.Current.Name;
	public string Subtitle => "Your Personal Market Companion";
}
