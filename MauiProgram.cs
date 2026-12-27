using MarketPulse.Services;
using MarketPulse.ViewModels;
using MarketPulse.Views;
using Microsoft.Extensions.Logging;

namespace MarketPulse;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
			});

		builder.Services.AddTransient<WelcomeViewModel>();
		builder.Services.AddTransient<WelcomePage>();
		Routing.RegisterRoute(nameof(StockDetailsPage), typeof(StockDetailsPage));

#if DEBUG
		builder.Services.AddTransient<NseMcpService>();
		builder.Services.AddTransient<McpDiagnosticsViewModel>();
		builder.Services.AddTransient<McpDiagnosticsPage>();
		Routing.RegisterRoute(nameof(McpDiagnosticsPage), typeof(McpDiagnosticsPage));
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
