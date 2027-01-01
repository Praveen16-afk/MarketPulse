using Android.Views;
using LiveChartsCore.Drawing;
using LiveChartsCore.SkiaSharpView;
using MarketPulse.Models;
using NativeView = Android.Views.View;

namespace MarketPulse.Views;

public partial class PriceChart : IDrawable
{
	private Color cursorColor = Colors.Gray, pointColor = Colors.Green;
	private double start, span, pinchSpan, pinchAnchor;
	private float downX, downY, pinchDistance;
	private double? finger;
	private bool horizontal, pinching, scrolling;
	private int slop;

	private void AttachTouch(object? sender, EventArgs e)
	{
		if (CursorLayer.Handler?.PlatformView is NativeView view)
		{
			slop = ViewConfiguration.Get(view.Context!)!.ScaledTouchSlop;
			view.Touch += OnTouch;
		}
	}

	private void DetachTouch(object? sender, HandlerChangingEventArgs e)
	{
		if (e.OldHandler?.PlatformView is NativeView view)
			view.Touch -= OnTouch;
	}

	// Reserve horizontal single-finger motion for inspection. A second pointer controls
	// the LiveCharts time axis, leaving vertical swipes to the surrounding ScrollView.
	private void OnTouch(object? sender, NativeView.TouchEventArgs args)
	{
		if (sender is not NativeView view || args.Event is not MotionEvent touch ||
			Model.History == null || view.Width == 0 || Chart.CoreChart.DrawMarginSize.Width <= 0)
			return;
		args.Handled = true;
		var x = touch.GetX();
		var y = touch.GetY();
		switch (touch.ActionMasked)
		{
			case MotionEventActions.Down:
				horizontal = pinching = scrolling = false;
				downX = x;
				downY = y;
				view.Parent?.RequestDisallowInterceptTouchEvent(true);
				break;
			case MotionEventActions.PointerDown when touch.PointerCount == 2:
				pinching = true;
				pinchDistance = Distance(touch);
				pinchSpan = span;
				pinchAnchor = start + span * Fraction((x + touch.GetX(1)) / 2, view.Width);
				break;
			case MotionEventActions.Move when pinching:
				if (touch.PointerCount == 2)
				{
					var center = Fraction((x + touch.GetX(1)) / 2, view.Width);
					var width = Math.Clamp(pinchSpan * pinchDistance / Distance(touch),
						Math.Min(5, Model.History.Prices.Count), Model.History.Prices.Count);
					SetWindow(pinchAnchor - width * center, width);
				}
				break;
			case MotionEventActions.Move:
				if (scrolling) return;
				if (!horizontal)
				{
					var dx = Math.Abs(x - downX);
					var dy = Math.Abs(y - downY);
					if (Math.Max(dx, dy) < slop)
						return;
					if (dy > dx)
					{
						scrolling = true;
						view.Parent?.RequestDisallowInterceptTouchEvent(false);
						return;
					}
					horizontal = true;
				}
				Inspect(Fraction(x, view.Width));
				break;
			case MotionEventActions.Up:
			case MotionEventActions.Cancel:
				view.Parent?.RequestDisallowInterceptTouchEvent(false);
				if (touch.ActionMasked == MotionEventActions.Up && !scrolling && !pinching)
					Inspect(Fraction(x, view.Width));
				break;
		}
	}

	private static float Distance(MotionEvent e) =>
		Math.Max(1, float.Hypot(e.GetX(1) - e.GetX(), e.GetY(1) - e.GetY()));

	private double Fraction(float x, int width)
	{
		var chart = Chart.CoreChart;
		return Math.Clamp((x * chart.ControlSize.Width / width - chart.DrawMarginLocation.X)
			/ chart.DrawMarginSize.Width, 0, 1);
	}

	private void Inspect(double fraction)
	{
		finger = fraction;
		SelectNearest(start + fraction * span);
		CursorLayer.Invalidate();
	}

	private void SelectNearest(double index)
	{
		var next = Math.Clamp((int)Math.Round(index), (int)Math.Ceiling(start), (int)Math.Floor(start + span));
		if (next == selected)
			return;
		selected = next;
		ShowSession();
	}

	private void SetWindow(double left, double width)
	{
		var count = Model.History!.Prices.Count;
		span = width;
		start = Math.Clamp(left, -0.5, count - 0.5 - span);
		finger = null;
		SelectNearest(selected);
		timeAxis.MinLimit = start;
		timeAxis.MaxLimit = start + span;
		var first = Math.Ceiling(start);
		var last = Math.Floor(start + span);
		timeAxis.CustomSeparators = last - first >= 2
			? [first, Math.Floor((first + last) / 2), last] : first == last ? [first] : [first, last];
		if (Chart.Series?.FirstOrDefault() is CandlesticksSeries<DailyPrice> bars)
			bars.MaxBarWidth = Math.Clamp(154f / (float)span, 1, 20);
	}

	// Redraw only the transparent overlay while scrubbing, never the price series.
	void IDrawable.Draw(ICanvas canvas, RectF dirtyRect)
	{
		if (BindingContext is not ViewModels.StockDetailsViewModel { History: { } history } ||
			!Plot.IsVisible || selected >= history.Prices.Count || span <= 0 || Chart.Width <= 0)
			return;
		var chart = Chart.CoreChart;
		if (chart.ControlSize.Width <= 0 || chart.DrawMarginSize.Width <= 0)
			return;
		var scale = (float)(Chart.Width / chart.ControlSize.Width);
		var left = chart.DrawMarginLocation.X * scale;
		var top = chart.DrawMarginLocation.Y * scale;
		var height = chart.DrawMarginSize.Height * scale;
		var width = chart.DrawMarginSize.Width * scale;
		var x = left + (float)((selected - start) / span) * width;
		var line = finger.HasValue ? left + (float)finger.Value * width : x;
		canvas.StrokeColor = cursorColor;
		canvas.StrokeSize = 1;
		canvas.DrawLine(line, top, line, top + height);
		var day = history.Prices[selected];
		if (candles)
		{
			var w = Math.Clamp(width / (float)span, 5, 28);
			canvas.FillColor = cursorColor;
			canvas.Alpha = 0.24f;
			canvas.FillRoundedRectangle(x - w / 2, top, w, height, 3);
			canvas.Alpha = 1;
		}
		else
		{
			var point = Chart.ScaleDataToPixels(new LvcPointD(selected, (double)day.Close));
			var y = (float)point.Y * scale;
			canvas.FillColor = pointColor;
			canvas.FillCircle(x, y, 5);
			canvas.StrokeColor = Colors.White;
			canvas.StrokeSize = 1.5f;
			canvas.DrawCircle(x, y, 5);
		}
	}
}
