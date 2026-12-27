namespace MarketPulse.Views;

public partial class SettingsPage : ContentPage
{
	public SettingsPage()
	{
		InitializeComponent();
		VersionLabel.Text = $"Version {AppInfo.Current.VersionString}";
#if DEBUG
		DiagnosticsButton.IsVisible = true;
		DiagnosticsButton.Clicked += async (_, _) => await Shell.Current.GoToAsync(nameof(McpDiagnosticsPage));
#endif
	}
}
