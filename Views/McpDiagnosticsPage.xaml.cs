using MarketPulse.ViewModels;

namespace MarketPulse.Views;

public partial class McpDiagnosticsPage : ContentPage
{
	public McpDiagnosticsPage(McpDiagnosticsViewModel viewModel)
	{
		InitializeComponent();
		BindingContext = viewModel;
	}

	protected override async void OnDisappearing()
	{
		base.OnDisappearing();
		await ((McpDiagnosticsViewModel)BindingContext).CloseAsync();
	}
}
