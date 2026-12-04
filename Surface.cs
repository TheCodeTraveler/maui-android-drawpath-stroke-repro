using Microsoft.Maui.Graphics.Platform;
#if ANDROID
using Android.Util;
#elif IOS
using CoreGraphics;
#endif

namespace DrawPathRepro;

// Each platform's PlatformBitmapExportContext owns a real PlatformCanvas, which is the class under test.
sealed class Surface : IDisposable
{
	const string logTag = "DrawPathRepro";

	readonly PlatformBitmapExportContext context;

	public Surface(int width, int height)
	{
#if ANDROID
		context = new PlatformBitmapExportContext(width, height);
#else
		context = new PlatformBitmapExportContext(width, height, 1);
#endif
		Canvas = context.Canvas;
	}

	public ICanvas Canvas { get; }

	public static string PlatformName => DeviceInfo.Platform.ToString();

	public static void Report(string key, object value) => Write($"RESULT {key}={value}");

	public static void Write(string message)
	{
#if ANDROID
		Log.Info(logTag, message);
#else
		Console.WriteLine($"{logTag} {message}");
#endif
	}

#if ANDROID
	public static void ReportPlatformDetails() => Report("sdk", (int)Android.OS.Build.VERSION.SdkInt);

	public int GetPixel(int x, int y) => context.Bitmap.GetPixel(x, y);
#else
	public static void ReportPlatformDetails()
	{
	}

	// The context is flipped, so memory row y is canvas row y. Bytes are A, R, G, B (premultiplied, first).
	public int GetPixel(int x, int y)
	{
		using var image = context.CGImage;
		using var data = image.DataProvider?.CopyData() ?? throw new InvalidOperationException("The bitmap has no pixel data.");
		var offset = (int)image.BytesPerRow * y + 4 * x;
		var bytes = data.AsSpan();
		return (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
	}
#endif

	public void Dispose() => context.Dispose();
}
