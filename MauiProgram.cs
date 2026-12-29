using LiveChartsCore.SkiaSharpView.Maui;
using MarketPulse.Data;
using MarketPulse.Services;
using MarketPulse.ViewModels;
using MarketPulse.Views;
using Microsoft.Extensions.Logging;
using SkiaSharp.Views.Maui.Controls.Hosting;

namespace MarketPulse;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.UseSkiaSharp()
			.UseLiveCharts()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
			});

		builder.Services.AddTransient<WelcomeViewModel>();
		builder.Services.AddTransient<WelcomePage>();
		builder.Services.AddTransient<NseMcpService>();
		builder.Services.AddSingleton<MarketCache>();
		builder.Services.AddSingleton<MarketDigestService>();
		builder.Services.AddSingleton<MarketNotifications>();
		builder.Services.AddTransient<UpdatesViewModel>();
		builder.Services.AddTransient<UpdatesPage>();
		builder.Services.AddTransient<DigestDetailsPage>();
		Routing.RegisterRoute(nameof(DigestDetailsPage), typeof(DigestDetailsPage));
		builder.Services.AddTransient<SettingsPage>();
		builder.Services.AddSingleton<WatchlistDatabase>();
		builder.Services.AddTransient<WatchlistViewModel>();
		builder.Services.AddTransient<WatchlistPage>();
		builder.Services.AddTransient<MarketsViewModel>();
		builder.Services.AddTransient<MarketsPage>();
		builder.Services.AddTransient<ExploreViewModel>();
		builder.Services.AddTransient<ExplorePage>();
		builder.Services.AddTransient<StockDetailsViewModel>();
		builder.Services.AddTransient<StockDetailsPage>();
		Routing.RegisterRoute(nameof(StockDetailsPage), typeof(StockDetailsPage));

#if DEBUG
		builder.Services.AddTransient<McpDiagnosticsViewModel>();
		builder.Services.AddTransient<McpDiagnosticsPage>();
		Routing.RegisterRoute(nameof(McpDiagnosticsPage), typeof(McpDiagnosticsPage));
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
