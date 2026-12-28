using MarketPulse.ViewModels;

namespace MarketPulse.Views;

public partial class StockDetailsPage : ContentPage, IQueryAttributable
{
	private readonly StockDetailsViewModel viewModel;
	private string symbol = "";
	private string? companyName;

	public StockDetailsPage(StockDetailsViewModel viewModel)
	{
		InitializeComponent();
		this.viewModel = viewModel;
		BindingContext = viewModel;
	}

	public void ApplyQueryAttributes(IDictionary<string, object> query)
	{
		if (query.TryGetValue("Symbol", out var value) && value is string ticker)
			symbol = ticker;
		if (query.TryGetValue("CompanyName", out var name))
			companyName = name as string;
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (Window != null)
			Window.Stopped += OnStopped;
		await viewModel.LoadAsync(symbol, companyName);
	}

	protected override void OnDisappearing()
	{
		if (Window != null)
			Window.Stopped -= OnStopped;
		viewModel.Cancel();
		base.OnDisappearing();
	}

	private void OnStopped(object? sender, EventArgs e) => viewModel.Cancel();
}
