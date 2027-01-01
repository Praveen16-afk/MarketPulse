using LiveChartsCore;
using LiveChartsCore.Kernel;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using MarketPulse.ViewModels;
using SkiaSharp;

namespace MarketPulse.Views;

public partial class PriceChart : ContentView
{
	private StockDetailsViewModel Model => (StockDetailsViewModel)BindingContext;
	private bool candles;
	private int selected;
	private Axis timeAxis = null!;

	public PriceChart()
	{
		InitializeComponent();
		CursorLayer.Drawable = this;
		CursorLayer.HandlerChanged += AttachTouch;
		CursorLayer.HandlerChanging += DetachTouch;
		Chart.UpdateFinished += _ => Dispatcher.Dispatch(CursorLayer.Invalidate);
		Loaded += (_, _) =>
		{
			Application.Current!.RequestedThemeChanged -= ThemeChanged;
			Application.Current.RequestedThemeChanged += ThemeChanged;
			if (Plot.IsVisible) Render();
		};
		Unloaded += (_, _) => Application.Current!.RequestedThemeChanged -= ThemeChanged;
	}

	private void ThemeChanged(object? sender, AppThemeChangedEventArgs e) => Dispatcher.Dispatch(Render);

	private async void OpenChart(object? sender, EventArgs e)
	{
		OpenButton.IsVisible = false;
		Panel.IsVisible = true;
		SelectButton(Types, "Line");
		await LoadAsync(Model.Range);
	}

	private async void ChangeRange(object? sender, EventArgs e) => await LoadAsync(((Button)sender!).Text);
	private async void RetryHistory(object? sender, EventArgs e) =>
		await LoadAsync(Model.RequestedRange, Model.RequestedRange == Model.Range);
	private async void RefreshHistory(object? sender, EventArgs e) => await LoadAsync(Model.Range, true);

	private async Task LoadAsync(string range, bool refresh = false)
	{
		if (!Model.IsIdle)
			return;
		if (!refresh && Model.History != null && range == Model.Range && !Model.HasHistoryError)
		{
			SetWindow(-0.5, Model.History.Prices.Count);
			return;
		}
		SelectButton(Ranges, range);
		var old = Model.History;
		await Model.LoadHistoryAsync(range, refresh);
		if (Model.History == null)
			return;
		SelectButton(Ranges, Model.Range);
		if (ReferenceEquals(old, Model.History))
			return;
		selected = Model.History.Prices.Count - 1;
		start = -0.5;
		span = Model.History.Prices.Count;
		Plot.IsVisible = true;
		Render();
	}

	private void ChangeType(object? sender, EventArgs e)
	{
		var type = ((Button)sender!).Text;
		if ((type == "Candles") == candles)
			return;
		candles = type == "Candles";
		SelectButton(Types, type);
		Render();
	}

	private void SelectButton(Grid group, string choice)
	{
		foreach (var button in group.Children.OfType<Button>())
		{
			bool active = button.Text == choice;
			button.Style = (Style)Resources[active ? "Selected" : "Selector"];
			SemanticProperties.SetDescription(button, active ? $"{button.Text}, selected" : button.Text);
		}
	}

	private static SKColor Ink(string key)
	{
		var app = Application.Current!;
		var theme = app.RequestedTheme == AppTheme.Dark ? "Dark" : "Light";
		var color = (Color)app.Resources[key + theme];
		return SKColor.Parse(color.ToArgbHex());
	}

	private void Render()
	{
		if (BindingContext is not StockDetailsViewModel { History: { } history } || !Plot.IsVisible)
			return;
		var prices = history.Prices;
		var last = prices.Count - 1;
		Period.Text = prices.Count == 1 ? $"{prices[0].Date:dd MMM yyyy}  ·  1 session"
			: $"{prices[0].Date:dd MMM yy} – {prices[last].Date:dd MMM yy}  ·  {prices.Count} sessions";
		Notice.Text = history.Note;
		Notice.IsVisible = history.Note != null;
		var accent = Ink("Accent");
		var red = Ink("Negative");
		var wick = prices.Count > 90 ? 0.5f : 1f;
		var label = Ink("TextSecondary");
		CandleValues.IsVisible = SessionVolume.IsVisible = candles;
		cursorColor = Color.FromArgb(label.ToString());
		pointColor = Color.FromArgb(accent.ToString());
		finger = null;

		// The horizontal scale is a trading-session index, with labels from the original dates.
		timeAxis = new Axis
		{
			UnitWidth = 1, MinStep = 1,
			Labeler = i => prices[Math.Clamp((int)Math.Round(i), 0, last)].Date.ToString("dd MMM"),
			TextSize = 12, LabelsPaint = new SolidColorPaint(label), SeparatorsPaint = null
		};
		SetWindow(start, span);
		Chart.XAxes = new[] { timeAxis };
		Chart.YAxes = new Axis[]
		{
			new()
			{
				TextSize = 12, LabelsPaint = new SolidColorPaint(label),
				SeparatorsPaint = new SolidColorPaint(Ink("Divider"), 1),
				Labeler = value => value.ToString("#,0.##"), MinStep = 0.01
			}
		};

		ISeries series = candles
			? new CandlesticksSeries<Models.DailyPrice>
			{
				Values = prices,
				Mapping = (p, i) => new Coordinate(i, (double)p.High, (double)p.Open, (double)p.Close, (double)p.Low),
				UpFill = new SolidColorPaint(accent), UpStroke = new SolidColorPaint(accent, wick),
				DownFill = new SolidColorPaint(red), DownStroke = new SolidColorPaint(red, wick),
				MaxBarWidth = Math.Clamp(154f / (float)span, 1, 20)
			}
			: new LineSeries<Models.DailyPrice>
			{
				Values = prices, Mapping = (p, i) => new Coordinate(i, (double)p.Close),
				LineSmoothness = 0, Stroke = new SolidColorPaint(accent, 2),
				Fill = new SolidColorPaint(accent.WithAlpha(20)),
				GeometrySize = prices.Count <= 8 ? 6 : 0,
				GeometryFill = new SolidColorPaint(accent), GeometryStroke = null
			};
		Chart.Series = new[] { series };
		ShowSession();
		CursorLayer.Invalidate();
	}

	private void ShowSession()
	{
		var day = Model.History!.Prices[selected];
		SessionDate.Text = $"{day.Date:dd MMM yyyy}  ·  Close ₹{day.Close:N2}";
		if (!candles)
			return;
		OpenPrice.Text = $"Open\n{day.Open:N2}";
		HighPrice.Text = $"High\n{day.High:N2}";
		LowPrice.Text = $"Low\n{day.Low:N2}";
		SessionVolume.Text = "Volume " + (day.Volume?.ToString("N0") ?? "N/A");
	}
}
