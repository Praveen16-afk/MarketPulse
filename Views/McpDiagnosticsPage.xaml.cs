using MarketPulse.ViewModels;

namespace MarketPulse.Views;

public partial class McpDiagnosticsPage : ContentPage
{
	public McpDiagnosticsPage(McpDiagnosticsViewModel viewModel)
	{
		InitializeComponent();
		BindingContext = viewModel;
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		if (Window != null) Window.Stopped += OnStopped;
	}

	private async void OnStopped(object? sender, EventArgs args) =>
		await ((McpDiagnosticsViewModel)BindingContext).CloseAsync();

	protected override async void OnDisappearing()
	{
		if (Window != null) Window.Stopped -= OnStopped;
		base.OnDisappearing();
		await ((McpDiagnosticsViewModel)BindingContext).CloseAsync();
	}
}
