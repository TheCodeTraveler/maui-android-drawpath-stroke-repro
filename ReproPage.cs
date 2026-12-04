namespace DrawPathRepro;

public class ReproPage : ContentPage
{
	const int width = 200;
	const int height = 100;
	const int strokeY = 30;
	const int fillTop = 50;
	const int sampleX = 100;
	const int fillSampleY = 95;
	const int strokeSize = 10;

	static readonly RectF gradientBounds = new(0, 0, width, height);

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
			Surface.Report("platform", Surface.PlatformName);
			Surface.ReportPlatformDetails();

			RunCase("bug.drawpath", fillFirst: true, Stroke.Path, Protection.None);
			RunCase("control.drawline", fillFirst: true, Stroke.Line, Protection.None);
			RunCase("control.drawpath-without-fill", fillFirst: false, Stroke.Path, Protection.None);
			RunCase("fix.save-restore", fillFirst: true, Stroke.Path, Protection.SaveRestoreAroundFill);
			RunCase("fix.reset-fill-paint", fillFirst: true, Stroke.Path, Protection.SolidFillPaintAfterFill);

			Surface.Report("completed", true);
		}
		catch (Exception exception)
		{
			Surface.Report("completed", false);
			Surface.Report("exception", exception.GetType().Name + ": " + exception.Message.ReplaceLineEndings(" "));
		}
		finally
		{
			Surface.Write("DONE");
		}
	}

	enum Stroke { Path, Line }

	enum Protection { None, SaveRestoreAroundFill, SolidFillPaintAfterFill }

	// The gradient fills only the bottom half, so the stroke row stays transparent until the stroke itself paints it.
	static void RunCase(string name, bool fillFirst, Stroke stroke, Protection protection)
	{
		using var surface = new Surface(width, height);
		var canvas = surface.Canvas;

		if (fillFirst)
		{
			if (protection is Protection.SaveRestoreAroundFill)
				canvas.SaveState();

			var gradient = new LinearGradientPaint(new[] { new PaintGradientStop(0, Colors.White), new PaintGradientStop(1, Colors.Yellow) }, new Point(0, 0), new Point(1, 0));
			canvas.SetFillPaint(gradient, gradientBounds);
			canvas.FillRectangle(0, fillTop, width, height - fillTop);

			if (protection is Protection.SaveRestoreAroundFill)
				canvas.RestoreState();
			else if (protection is Protection.SolidFillPaintAfterFill)
				canvas.SetFillPaint(Colors.White.AsPaint(), gradientBounds);
		}

		var pixelBeforeStroke = surface.GetPixel(sampleX, strokeY);

		canvas.StrokeColor = Colors.Red;
		canvas.StrokeSize = strokeSize;

		if (stroke is Stroke.Path)
		{
			var path = new PathF();
			path.MoveTo(0, strokeY);
			path.LineTo(width, strokeY);
			canvas.DrawPath(path);
		}
		else
		{
			canvas.DrawLine(0, strokeY, width, strokeY);
		}

		var pixelAfterStroke = surface.GetPixel(sampleX, strokeY);
		var fillPixel = surface.GetPixel(sampleX, fillSampleY);

		Surface.Report($"{name}.pixelBeforeStroke", ToHex(pixelBeforeStroke));
		Surface.Report($"{name}.pixelAfterStroke", ToHex(pixelAfterStroke));
		Surface.Report($"{name}.fillPixel", fillFirst ? ToHex(fillPixel) : "n/a");
		Surface.Report($"{name}.isBeforeTransparent", pixelBeforeStroke == 0);
		Surface.Report($"{name}.isAfterOpaque", ((uint)pixelAfterStroke >> 24) >= 0xF0);
		Surface.Report($"{name}.isStrokeColor", AreNear(pixelAfterStroke, unchecked((int)0xFFFF0000)));
		Surface.Report($"{name}.matchesFillGradient", fillFirst && AreNear(pixelAfterStroke, fillPixel));
	}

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
}
