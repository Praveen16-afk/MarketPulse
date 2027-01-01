namespace MarketPulse;

public partial class App : Application
{
	private const string ThemeKey = "appearance";

	public App()
	{
		InitializeComponent();
		UserAppTheme = Preferences.Default.Get(ThemeKey, "") switch
		{
			"Light" => AppTheme.Light,
			"Dark" => AppTheme.Dark,
			_ => AppTheme.Unspecified
		};
	}

	internal void SetTheme(AppTheme theme)
	{
		Preferences.Default.Set(ThemeKey, theme.ToString());
		UserAppTheme = theme;
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new AppShell());
		Services.NseMcpService.SetForeground(true);
		window.Resumed += (_, _) => Services.NseMcpService.SetForeground(true);
		window.Stopped += (_, _) => Services.NseMcpService.SetForeground(false);
		window.Destroying += (_, _) => Services.NseMcpService.SetForeground(false);
		return window;
	}
}
