using Android.Util;
using Microsoft.Maui.Graphics.Platform;
using Build = Android.OS.Build;

namespace DrawPathRepro;

public class ReproPage : ContentPage
{
	const string logTag = "DrawPathRepro";
	const int width = 200;
	const int height = 100;
	const int pathY = 30;
	const int lineY = 70;
	const int sampleX = 100;
	const int strokeSize = 10;

	static readonly RectF bounds = new(0, 0, width, height);
	static readonly Color strokeColor = Colors.Red;

	public ReproPage()
	{
		Content = new Label { Text = "DrawPathRepro" };
		Loaded += async (_, _) => await RunAsync();
	}

	async Task RunAsync()
	{
		try
		{
			await Task.Delay(1000);
			Report("sdk", (int)Build.VERSION.SdkInt);

			RunCase("bug.drawpath", fillFirst: true, Stroke.Path, Protection.None);
			RunCase("control.drawline", fillFirst: true, Stroke.Line, Protection.None);
			RunCase("control.drawpath-without-fill", fillFirst: false, Stroke.Path, Protection.None);
			RunCase("fix.save-restore", fillFirst: true, Stroke.Path, Protection.SaveRestoreAroundFill);
			RunCase("fix.reset-fill-paint", fillFirst: true, Stroke.Path, Protection.SolidFillPaintAfterFill);

			Report("completed", true);
		}
		catch (Exception exception)
		{
			Report("completed", false);
			Report("exception", exception.GetType().Name + ": " + exception.Message.ReplaceLineEndings(" "));
		}
		finally
		{
			Log.Info(logTag, "DONE");
		}
	}

	enum Stroke { Path, Line }

	enum Protection { None, SaveRestoreAroundFill, SolidFillPaintAfterFill }

	void RunCase(string name, bool fillFirst, Stroke stroke, Protection protection)
	{
		using var context = new PlatformBitmapExportContext(width, height);
		var canvas = context.Canvas;
		var bitmap = context.Bitmap;

		if (fillFirst)
		{
			if (protection is Protection.SaveRestoreAroundFill)
				canvas.SaveState();

			var gradient = new LinearGradientPaint(new[] { new PaintGradientStop(0, Colors.White), new PaintGradientStop(1, Colors.Yellow) }, new Point(0, 0), new Point(1, 0));
			canvas.SetFillPaint(gradient, bounds);
			canvas.FillRectangle(0, 0, width, height);

			if (protection is Protection.SaveRestoreAroundFill)
				canvas.RestoreState();
			else if (protection is Protection.SolidFillPaintAfterFill)
				canvas.SetFillPaint(Colors.White.AsPaint(), bounds);
		}

		canvas.StrokeColor = strokeColor;
		canvas.StrokeSize = strokeSize;

		var strokeRow = stroke is Stroke.Path ? pathY : lineY;
		if (stroke is Stroke.Path)
		{
			var path = new PathF();
			path.MoveTo(0, pathY);
			path.LineTo(width, pathY);
			canvas.DrawPath(path);
		}
		else
		{
			canvas.DrawLine(0, lineY, width, lineY);
		}

		var strokePixel = bitmap.GetPixel(sampleX, strokeRow);
		var untouchedRow = fillFirst ? (height - 5) : strokeRow;
		var referencePixel = bitmap.GetPixel(sampleX, untouchedRow);
		var isRed = IsNearStrokeColor(strokePixel);
		var matchesFill = fillFirst && AreNear(strokePixel, referencePixel);

		Report($"{name}.strokePixel", ToHex(strokePixel));
		Report($"{name}.fillPixelAtSameX", fillFirst ? ToHex(referencePixel) : "n/a");
		Report($"{name}.isStrokeColor", isRed);
		Report($"{name}.matchesFillGradient", matchesFill);
	}

	static bool IsNearStrokeColor(int argb) => AreNear(argb, unchecked((int)0xFFFF0000));

	static bool AreNear(int first, int second)
	{
		const int tolerance = 12;
		for (var shift = 0; shift < 32; shift += 8)
		{
			if (Math.Abs(((first >> shift) & 0xFF) - ((second >> shift) & 0xFF)) > tolerance)
				return false;
		}

		return true;
	}

	static string ToHex(int argb) => $"#{(uint)argb:X8}";

	static void Report(string key, object value) => Log.Info(logTag, $"RESULT {key}={value}");
}
