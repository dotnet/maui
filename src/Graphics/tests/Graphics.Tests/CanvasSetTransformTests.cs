using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class CanvasSetTransformTests
{
	[Fact]
	public void AbsoluteTransformsDoNotRequireExistingCanvasImplementationsToAddMethods()
	{
		Assert.False(typeof(ICanvas).GetMethod(nameof(ICanvas.SetTransform)).IsAbstract);
		Assert.False(typeof(ICanvas).GetMethod(nameof(ICanvas.ResetTransform)).IsAbstract);
	}

	[Fact]
	public void ScalingCanvasAppliesTranslationInLogicalUnitsAndKeepsBaseScale()
	{
		var (inner, calls) = RecordingCanvas.Create();
		var canvas = new ScalingCanvas(inner);
		canvas.Scale(2, 4);
		canvas.CaptureBaseTransform();
		canvas.Scale(3, 3);

		canvas.SetTransform(Matrix3x2.CreateTranslation(10, 20));
		canvas.FillRectangle(1, 2, 3, 4);

		var transform = Assert.Single(calls, c => c.Name == nameof(ICanvas.SetTransform));
		Assert.Equal(Matrix3x2.CreateTranslation(20, 80), (Matrix3x2)transform.Args[0]);
		var rectangle = Assert.Single(calls, c => c.Name == nameof(ICanvas.FillRectangle));
		Assert.Equal(new object[] { 2f, 8f, 6f, 16f }, rectangle.Args);
	}

	[Fact]
	public void ScalingCanvasRestoresSavedScaleAfterResetTransform()
	{
		var (inner, calls) = RecordingCanvas.Create();
		var canvas = new ScalingCanvas(inner);
		canvas.Scale(2, 2);
		canvas.CaptureBaseTransform();
		canvas.Scale(3, 3);
		canvas.SaveState();

		canvas.ResetTransform();
		Assert.Equal(2f, canvas.GetScale());
		Assert.Single(calls, c => c.Name == nameof(ICanvas.ResetTransform));

		canvas.RestoreState();
		Assert.Equal(6f, canvas.GetScale());
	}

	[Fact]
	public void PictureCanvasReplaysSetTransformAndResetTransformInOrder()
	{
		using var picture = new PictureCanvas(0, 0, 100, 100);
		var transform = Matrix3x2.CreateSkew(0.5f, 0) * Matrix3x2.CreateTranslation(5, 6);
		picture.SetTransform(transform);
		picture.ResetTransform();

		var (target, calls) = RecordingCanvas.Create();
		picture.Picture.Draw(target);

		var replayed = calls.FindAll(c => c.Name is nameof(ICanvas.SetTransform) or nameof(ICanvas.ResetTransform));
		Assert.Collection(replayed,
			call =>
			{
				Assert.Equal(nameof(ICanvas.SetTransform), call.Name);
				Assert.Equal(transform, (Matrix3x2)call.Args[0]);
			},
			call => Assert.Equal(nameof(ICanvas.ResetTransform), call.Name));
	}

	[Fact]
	public void SkiaCanvasDoesNotSupportAbsoluteTransforms()
	{
		using var bitmap = new SKBitmap(10, 10);
		using var platformCanvas = new SKCanvas(bitmap);
		using var canvas = new SkiaCanvas { Canvas = platformCanvas };

		Assert.Throws<NotSupportedException>(() => canvas.SetTransform(Matrix3x2.CreateTranslation(1, 1)));
		Assert.Throws<NotSupportedException>(() => canvas.ResetTransform());
	}

	public record CanvasCall(string Name, object[] Args);

	public class RecordingCanvas : DispatchProxy
	{
		readonly List<CanvasCall> _calls = new();

		public static (ICanvas Canvas, List<CanvasCall> Calls) Create()
		{
			var canvas = Create<ICanvas, RecordingCanvas>();
			return (canvas, ((RecordingCanvas)(object)canvas)._calls);
		}

		protected override object Invoke(MethodInfo targetMethod, object[] args)
		{
			_calls.Add(new CanvasCall(targetMethod.Name, args ?? Array.Empty<object>()));
			return targetMethod.ReturnType == typeof(bool) ? true : null;
		}
	}
}
