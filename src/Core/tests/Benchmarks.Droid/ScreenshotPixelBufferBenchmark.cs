using System.Runtime.InteropServices;
using Android.Graphics;
using Java.Nio;
using Microsoft.Maui.Media;

namespace Benchmarks.Droid;

[MemoryDiagnoser]
public class ScreenshotPixelBufferBenchmark
{
	Bitmap? _bitmap;

	[Params(360, 1080, 1440)]
	public int Width { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		var height = Width * 16 / 9;
		var pixels = new int[Width * height];
		for (var i = 0; i < pixels.Length; i++)
			pixels[i] = unchecked((int)(0xFF102030u + (uint)i * 0x01030507u));

		_bitmap = Bitmap.CreateBitmap(pixels, Width, height, Bitmap.Config.Argb8888);
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		_bitmap?.Dispose();
		_bitmap = null;
	}

	[Benchmark(Baseline = true)]
	public byte[] AllocateDirectAndMarshal()
	{
		var bitmap = _bitmap!;
		using var buffer = ByteBuffer.AllocateDirect(bitmap.ByteCount);
		bitmap.CopyPixelsToBuffer(buffer);
		var pixels = new byte[bitmap.ByteCount];
		Marshal.Copy(buffer.GetDirectBufferAddress(), pixels, 0, pixels.Length);
		return pixels;
	}

	[Benchmark]
	public byte[] PinnedManagedBuffer()
		=> ScreenshotResult.CopyPixelsToManagedArray(_bitmap!);
}
