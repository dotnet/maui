#nullable disable
using System;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using GraphicsGradientStop = Microsoft.Maui.Graphics.PaintGradientStop;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Defines the core behavior and built-in colors for painting an area.
	/// </summary>
	/// <remarks>Derived classes describe different ways of painting an area.</remarks>
	[System.ComponentModel.TypeConverter(typeof(BrushTypeConverter))]
	public abstract partial class Brush : Element
	{
		static readonly ICache<Color, ImmutableBrush> _cache = new Lru64ColorVectorInlineBrushCache(64);

		Action<object, ResourcesChangedEventArgs> _parentResourcesChangedHandler;

		internal Action<object, ResourcesChangedEventArgs> ParentResourcesChangedHandler
			=> _parentResourcesChangedHandler ??= OnParentResourcesChanged;

		public static implicit operator Brush(Paint paint)
		{
			if (paint is SolidPaint solidPaint)
			{
				var color = solidPaint.Color;
				return color is null ? Default : _cache.Get(color);
			}


			if (paint is GradientPaint gradientPaint)
			{
				var gradientStopCollection = gradientPaint.GradientStops;

				GradientStopCollection gradientStops = new GradientStopCollection();

				for (int i = 0; i < gradientStopCollection.Length; i++)
				{
					var gs = gradientStopCollection[i];
					gradientStops.Insert(i, new GradientStop(gs.Color, gs.Offset));
				}

				if (gradientPaint is LinearGradientPaint linearGradientPaint)
				{
					var startPoint = linearGradientPaint.StartPoint;
					var endPoint = linearGradientPaint.EndPoint;

					return new LinearGradientBrush { GradientStops = gradientStops, StartPoint = startPoint, EndPoint = endPoint };
				}

				if (gradientPaint is RadialGradientPaint radialGradientPaint)
				{
					var center = radialGradientPaint.Center;
					var radius = radialGradientPaint.Radius;

					return new RadialGradientBrush { GradientStops = gradientStops, Center = center, Radius = radius };
				}
			}

			if (paint is ImageSourcePaint imageSourcePaint && imageSourcePaint.ImageSource is ImageSource imageSource)
				return new ImageBrush { ImageSource = imageSource };

			return null;
		}

		public static implicit operator Paint(Brush brush)
		{
			if (brush is SolidColorBrush solidColorBrush)
				return new SolidPaint { Color = solidColorBrush.Color };

			if (brush is GradientBrush gradientBrush)
			{
				var gradientStopCollection = gradientBrush.GradientStops;

				GraphicsGradientStop[] gradientStops = new GraphicsGradientStop[gradientStopCollection.Count];

				for (int i = 0; i < gradientStopCollection.Count; i++)
				{
					var gs = gradientStopCollection[i];

					if (gs is not null)
						gradientStops[i] = new GraphicsGradientStop(gs.Offset, gs.Color);
				}

				if (gradientBrush is LinearGradientBrush linearGradientBrush)
				{
					var startPoint = linearGradientBrush.StartPoint;
					var endPoint = linearGradientBrush.EndPoint;

					return new LinearGradientPaint { GradientStops = gradientStops, StartPoint = startPoint, EndPoint = endPoint };
				}

				if (gradientBrush is RadialGradientBrush radialGradientBrush)
				{
					var center = radialGradientBrush.Center;
					var radius = radialGradientBrush.Radius;

					return new RadialGradientPaint { GradientStops = gradientStops, Center = center, Radius = radius };
				}
			}

			if (brush is ImageBrush imageBrush)
				return new ImageSourcePaint { ImageSource = imageBrush.ImageSource };

			return null;
		}

		// Last Paint produced by GetPaint(); reused while IsCachedPaintValid confirms it still matches the brush.
		private protected Paint _cachedPaint;

		/// <summary>
		/// Converts this brush to a <see cref="Paint"/>, reusing the previous conversion while the brush is unchanged.
		/// Use this from interface getters that are read on every map or draw instead of the allocating implicit conversion.
		/// </summary>
		internal Paint GetPaint()
		{
			var paint = _cachedPaint;
			if (paint is null || !IsCachedPaintValid(paint))
			{
				_cachedPaint = paint = this;
				if (this is GradientBrush gradientBrush)
					gradientBrush.CachedPaintStops = gradientBrush.GradientStops;
			}

			return paint;
		}

		private protected virtual bool IsCachedPaintValid(Paint paint) => false;

		static ImmutableBrush defaultBrush;

		/// <summary>
		/// Represents the default (empty) brush.
		/// </summary>
		public static Brush Default => defaultBrush ??= new(null);

		public static implicit operator Brush(Color color) => color is null ? Default : _cache.Get(color);

		/// <summary>
		/// When overridden in a derived class, indicates whether the given brush represents the empty brush.
		/// </summary>
		public abstract bool IsEmpty { get; }

		/// <summary>
		/// Indicates whether the specified <see cref="Brush"/> is <see langword="null"/> or empty.
		/// </summary>
		/// <returns><see langword="true"/> if the brush is null or empty; <see langword="false"/> otherwise.</returns>
		public static bool IsNullOrEmpty(Brush brush)
		{
			return brush == null || brush.IsEmpty;
		}

		/// <summary>
		/// Determines whether the specified brush contains a transparent color.
		/// </summary>
		/// <param name="background">The brush to evaluate.</param>
		/// <returns><see langword="true"/> if the brush contains a transparent color; otherwise, <see langword="false"/>.</returns>
		public static bool HasTransparency(Brush background)
		{

			if (background is SolidColorBrush solidColorBrush)
			{
				return solidColorBrush.Color?.Alpha < 1;
			}

			if (background is GradientBrush gradientBrush && gradientBrush.GradientStops is not null)
			{
				// Check if any gradient stop has transparency
				foreach (var stop in gradientBrush.GradientStops)
				{
					if (stop.Color?.Alpha < 1)
					{
						return true;
					}
				}
			}

			return false;
		}

		// Shared out-of-line helper keeps each named-color getter (all reflectable through
		// BindableProperty metadata) down to a single call.
		[MethodImpl(MethodImplOptions.NoInlining)]
		static SolidColorBrush GetBrush(ref ImmutableBrush brush, Color color) =>
			brush ??= new ImmutableBrush(color);

		static ImmutableBrush aliceBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.AliceBlue"/>.</summary>
		public static SolidColorBrush AliceBlue => GetBrush(ref aliceBlue, Colors.AliceBlue);
		static ImmutableBrush antiqueWhite;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.AntiqueWhite"/>.</summary>
		public static SolidColorBrush AntiqueWhite => GetBrush(ref antiqueWhite, Colors.AntiqueWhite);
		static ImmutableBrush aqua;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Aqua"/>.</summary>
		public static SolidColorBrush Aqua => GetBrush(ref aqua, Colors.Aqua);
		static ImmutableBrush aquamarine;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Aquamarine"/>.</summary>
		public static SolidColorBrush Aquamarine => GetBrush(ref aquamarine, Colors.Aquamarine);
		static ImmutableBrush azure;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Azure"/>.</summary>
		public static SolidColorBrush Azure => GetBrush(ref azure, Colors.Azure);
		static ImmutableBrush beige;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Beige"/>.</summary>
		public static SolidColorBrush Beige => GetBrush(ref beige, Colors.Beige);
		static ImmutableBrush bisque;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Bisque"/>.</summary>
		public static SolidColorBrush Bisque => GetBrush(ref bisque, Colors.Bisque);
		static ImmutableBrush black;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Black"/>.</summary>
		public static SolidColorBrush Black => GetBrush(ref black, Colors.Black);
		static ImmutableBrush blanchedAlmond;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.BlanchedAlmond"/>.</summary>
		public static SolidColorBrush BlanchedAlmond => GetBrush(ref blanchedAlmond, Colors.BlanchedAlmond);
		static ImmutableBrush blue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Blue"/>.</summary>
		public static SolidColorBrush Blue => GetBrush(ref blue, Colors.Blue);
		static ImmutableBrush blueViolet;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.BlueViolet"/>.</summary>
		public static SolidColorBrush BlueViolet => GetBrush(ref blueViolet, Colors.BlueViolet);
		static ImmutableBrush brown;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Brown"/>.</summary>
		public static SolidColorBrush Brown => GetBrush(ref brown, Colors.Brown);
		static ImmutableBrush burlyWood;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.BurlyWood"/>.</summary>
		public static SolidColorBrush BurlyWood => GetBrush(ref burlyWood, Colors.BurlyWood);
		static ImmutableBrush cadetBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.CadetBlue"/>.</summary>
		public static SolidColorBrush CadetBlue => GetBrush(ref cadetBlue, Colors.CadetBlue);
		static ImmutableBrush chartreuse;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Chartreuse"/>.</summary>
		public static SolidColorBrush Chartreuse => GetBrush(ref chartreuse, Colors.Chartreuse);
		static ImmutableBrush chocolate;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Chocolate"/>.</summary>
		public static SolidColorBrush Chocolate => GetBrush(ref chocolate, Colors.Chocolate);
		static ImmutableBrush coral;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Coral"/>.</summary>
		public static SolidColorBrush Coral => GetBrush(ref coral, Colors.Coral);
		static ImmutableBrush cornflowerBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.CornflowerBlue"/>.</summary>
		public static SolidColorBrush CornflowerBlue => GetBrush(ref cornflowerBlue, Colors.CornflowerBlue);
		static ImmutableBrush cornsilk;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Cornsilk"/>.</summary>
		public static SolidColorBrush Cornsilk => GetBrush(ref cornsilk, Colors.Cornsilk);
		static ImmutableBrush crimson;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Crimson"/>.</summary>
		public static SolidColorBrush Crimson => GetBrush(ref crimson, Colors.Crimson);
		static ImmutableBrush cyan;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Cyan"/>.</summary>
		public static SolidColorBrush Cyan => GetBrush(ref cyan, Colors.Cyan);
		static ImmutableBrush darkBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkBlue"/>.</summary>
		public static SolidColorBrush DarkBlue => GetBrush(ref darkBlue, Colors.DarkBlue);
		static ImmutableBrush darkCyan;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkCyan"/>.</summary>
		public static SolidColorBrush DarkCyan => GetBrush(ref darkCyan, Colors.DarkCyan);
		static ImmutableBrush darkGoldenrod;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkGoldenrod"/>.</summary>
		public static SolidColorBrush DarkGoldenrod => GetBrush(ref darkGoldenrod, Colors.DarkGoldenrod);
		static ImmutableBrush darkGray;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkGray"/>.</summary>
		public static SolidColorBrush DarkGray => GetBrush(ref darkGray, Colors.DarkGray);
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkGrey"/>.</summary>
		public static SolidColorBrush DarkGrey => DarkGray;
		static ImmutableBrush darkGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkGreen"/>.</summary>
		public static SolidColorBrush DarkGreen => GetBrush(ref darkGreen, Colors.DarkGreen);
		static ImmutableBrush darkKhaki;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkKhaki"/>.</summary>
		public static SolidColorBrush DarkKhaki => GetBrush(ref darkKhaki, Colors.DarkKhaki);
		static ImmutableBrush darkMagenta;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkMagenta"/>.</summary>
		public static SolidColorBrush DarkMagenta => GetBrush(ref darkMagenta, Colors.DarkMagenta);
		static ImmutableBrush darkOliveGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkOliveGreen"/>.</summary>
		public static SolidColorBrush DarkOliveGreen => GetBrush(ref darkOliveGreen, Colors.DarkOliveGreen);
		static ImmutableBrush darkOrange;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkOrange"/>.</summary>
		public static SolidColorBrush DarkOrange => GetBrush(ref darkOrange, Colors.DarkOrange);
		static ImmutableBrush darkOrchid;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkOrchid"/>.</summary>
		public static SolidColorBrush DarkOrchid => GetBrush(ref darkOrchid, Colors.DarkOrchid);
		static ImmutableBrush darkRed;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkRed"/>.</summary>
		public static SolidColorBrush DarkRed => GetBrush(ref darkRed, Colors.DarkRed);
		static ImmutableBrush darkSalmon;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkSalmon"/>.</summary>
		public static SolidColorBrush DarkSalmon => GetBrush(ref darkSalmon, Colors.DarkSalmon);
		static ImmutableBrush darkSeaGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkSeaGreen"/>.</summary>
		public static SolidColorBrush DarkSeaGreen => GetBrush(ref darkSeaGreen, Colors.DarkSeaGreen);
		static ImmutableBrush darkSlateBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkSlateBlue"/>.</summary>
		public static SolidColorBrush DarkSlateBlue => GetBrush(ref darkSlateBlue, Colors.DarkSlateBlue);
		static ImmutableBrush darkSlateGray;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkSlateGray"/>.</summary>
		public static SolidColorBrush DarkSlateGray => GetBrush(ref darkSlateGray, Colors.DarkSlateGray);
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkSlateGrey"/>.</summary>
		public static SolidColorBrush DarkSlateGrey => DarkSlateGray;
		static ImmutableBrush darkTurquoise;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkTurquoise"/>.</summary>
		public static SolidColorBrush DarkTurquoise => GetBrush(ref darkTurquoise, Colors.DarkTurquoise);
		static ImmutableBrush darkViolet;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DarkViolet"/>.</summary>
		public static SolidColorBrush DarkViolet => GetBrush(ref darkViolet, Colors.DarkViolet);
		static ImmutableBrush deepPink;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DeepPink"/>.</summary>
		public static SolidColorBrush DeepPink => GetBrush(ref deepPink, Colors.DeepPink);
		static ImmutableBrush deepSkyBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DeepSkyBlue"/>.</summary>
		public static SolidColorBrush DeepSkyBlue => GetBrush(ref deepSkyBlue, Colors.DeepSkyBlue);
		static ImmutableBrush dimGray;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DimGray"/>.</summary>
		public static SolidColorBrush DimGray => GetBrush(ref dimGray, Colors.DimGray);
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DimGrey"/>.</summary>
		public static SolidColorBrush DimGrey => DimGray;
		static ImmutableBrush dodgerBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.DodgerBlue"/>.</summary>
		public static SolidColorBrush DodgerBlue => GetBrush(ref dodgerBlue, Colors.DodgerBlue);
		static ImmutableBrush firebrick;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Firebrick"/>.</summary>
		public static SolidColorBrush Firebrick => GetBrush(ref firebrick, Colors.Firebrick);
		static ImmutableBrush floralWhite;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.FloralWhite"/>.</summary>
		public static SolidColorBrush FloralWhite => GetBrush(ref floralWhite, Colors.FloralWhite);
		static ImmutableBrush forestGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.ForestGreen"/>.</summary>
		public static SolidColorBrush ForestGreen => GetBrush(ref forestGreen, Colors.ForestGreen);
		static ImmutableBrush fuchsia;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Fuchsia"/>.</summary>
		public static SolidColorBrush Fuchsia => GetBrush(ref fuchsia, Colors.Fuchsia);
		static ImmutableBrush gainsboro;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Gainsboro"/>.</summary>
		public static SolidColorBrush Gainsboro => GetBrush(ref gainsboro, Colors.Gainsboro);
		static ImmutableBrush ghostWhite;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.GhostWhite"/>.</summary>
		public static SolidColorBrush GhostWhite => GetBrush(ref ghostWhite, Colors.GhostWhite);
		static ImmutableBrush gold;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Gold"/>.</summary>
		public static SolidColorBrush Gold => GetBrush(ref gold, Colors.Gold);
		static ImmutableBrush goldenrod;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Goldenrod"/>.</summary>
		public static SolidColorBrush Goldenrod => GetBrush(ref goldenrod, Colors.Goldenrod);
		static ImmutableBrush gray;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Gray"/>.</summary>
		public static SolidColorBrush Gray => GetBrush(ref gray, Colors.Gray);
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Grey"/>.</summary>
		public static SolidColorBrush Grey => Gray;
		static ImmutableBrush green;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Green"/>.</summary>
		public static SolidColorBrush Green => GetBrush(ref green, Colors.Green);
		static ImmutableBrush greenYellow;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.GreenYellow"/>.</summary>
		public static SolidColorBrush GreenYellow => GetBrush(ref greenYellow, Colors.GreenYellow);
		static ImmutableBrush honeydew;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Honeydew"/>.</summary>
		public static SolidColorBrush Honeydew => GetBrush(ref honeydew, Colors.Honeydew);
		static ImmutableBrush hotPink;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.HotPink"/>.</summary>
		public static SolidColorBrush HotPink => GetBrush(ref hotPink, Colors.HotPink);
		static ImmutableBrush indianRed;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.IndianRed"/>.</summary>
		public static SolidColorBrush IndianRed => GetBrush(ref indianRed, Colors.IndianRed);
		static ImmutableBrush indigo;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Indigo"/>.</summary>
		public static SolidColorBrush Indigo => GetBrush(ref indigo, Colors.Indigo);
		static ImmutableBrush ivory;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Ivory"/>.</summary>
		public static SolidColorBrush Ivory => GetBrush(ref ivory, Colors.Ivory);
		static ImmutableBrush khaki;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Khaki"/>.</summary>
		public static SolidColorBrush Khaki => GetBrush(ref khaki, Colors.Khaki);
		static ImmutableBrush lavender;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Lavender"/>.</summary>
		public static SolidColorBrush Lavender => GetBrush(ref lavender, Colors.Lavender);
		static ImmutableBrush lavenderBlush;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LavenderBlush"/>.</summary>
		public static SolidColorBrush LavenderBlush => GetBrush(ref lavenderBlush, Colors.LavenderBlush);
		static ImmutableBrush lawnGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LawnGreen"/>.</summary>
		public static SolidColorBrush LawnGreen => GetBrush(ref lawnGreen, Colors.LawnGreen);
		static ImmutableBrush lemonChiffon;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LemonChiffon"/>.</summary>
		public static SolidColorBrush LemonChiffon => GetBrush(ref lemonChiffon, Colors.LemonChiffon);
		static ImmutableBrush lightBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightBlue"/>.</summary>
		public static SolidColorBrush LightBlue => GetBrush(ref lightBlue, Colors.LightBlue);
		static ImmutableBrush lightCoral;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightCoral"/>.</summary>
		public static SolidColorBrush LightCoral => GetBrush(ref lightCoral, Colors.LightCoral);
		static ImmutableBrush lightCyan;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightCyan"/>.</summary>
		public static SolidColorBrush LightCyan => GetBrush(ref lightCyan, Colors.LightCyan);
		static ImmutableBrush lightGoldenrodYellow;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightGoldenrodYellow"/>.</summary>
		public static SolidColorBrush LightGoldenrodYellow => GetBrush(ref lightGoldenrodYellow, Colors.LightGoldenrodYellow);
		static ImmutableBrush lightGray;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightGray"/>.</summary>
		public static SolidColorBrush LightGray => GetBrush(ref lightGray, Colors.LightGray);
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightGrey"/>.</summary>
		public static SolidColorBrush LightGrey => LightGray;
		static ImmutableBrush lightGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightGreen"/>.</summary>
		public static SolidColorBrush LightGreen => GetBrush(ref lightGreen, Colors.LightGreen);
		static ImmutableBrush lightPink;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightPink"/>.</summary>
		public static SolidColorBrush LightPink => GetBrush(ref lightPink, Colors.LightPink);
		static ImmutableBrush lightSalmon;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightSalmon"/>.</summary>
		public static SolidColorBrush LightSalmon => GetBrush(ref lightSalmon, Colors.LightSalmon);
		static ImmutableBrush lightSeaGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightSeaGreen"/>.</summary>
		public static SolidColorBrush LightSeaGreen => GetBrush(ref lightSeaGreen, Colors.LightSeaGreen);
		static ImmutableBrush lightSkyBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightSkyBlue"/>.</summary>
		public static SolidColorBrush LightSkyBlue => GetBrush(ref lightSkyBlue, Colors.LightSkyBlue);
		static ImmutableBrush lightSlateGray;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightSlateGray"/>.</summary>
		public static SolidColorBrush LightSlateGray => GetBrush(ref lightSlateGray, Colors.LightSlateGray);
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightSlateGrey"/>.</summary>
		public static SolidColorBrush LightSlateGrey => LightSlateGray;
		static ImmutableBrush lightSteelBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightSteelBlue"/>.</summary>
		public static SolidColorBrush LightSteelBlue => GetBrush(ref lightSteelBlue, Colors.LightSteelBlue);
		static ImmutableBrush lightYellow;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LightYellow"/>.</summary>
		public static SolidColorBrush LightYellow => GetBrush(ref lightYellow, Colors.LightYellow);
		static ImmutableBrush lime;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Lime"/>.</summary>
		public static SolidColorBrush Lime => GetBrush(ref lime, Colors.Lime);
		static ImmutableBrush limeGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.LimeGreen"/>.</summary>
		public static SolidColorBrush LimeGreen => GetBrush(ref limeGreen, Colors.LimeGreen);
		static ImmutableBrush linen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Linen"/>.</summary>
		public static SolidColorBrush Linen => GetBrush(ref linen, Colors.Linen);
		static ImmutableBrush magenta;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Magenta"/>.</summary>
		public static SolidColorBrush Magenta => GetBrush(ref magenta, Colors.Magenta);
		static ImmutableBrush maroon;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Maroon"/>.</summary>
		public static SolidColorBrush Maroon => GetBrush(ref maroon, Colors.Maroon);
		static ImmutableBrush mediumAquararine;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.MediumAquamarine"/>.</summary>
		public static SolidColorBrush MediumAquamarine => GetBrush(ref mediumAquararine, Colors.MediumAquamarine);
		static ImmutableBrush mediumBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.MediumBlue"/>.</summary>
		public static SolidColorBrush MediumBlue => GetBrush(ref mediumBlue, Colors.MediumBlue);
		static ImmutableBrush mediumOrchid;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.MediumOrchid"/>.</summary>
		public static SolidColorBrush MediumOrchid => GetBrush(ref mediumOrchid, Colors.MediumOrchid);
		static ImmutableBrush mediumPurple;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.MediumPurple"/>.</summary>
		public static SolidColorBrush MediumPurple => GetBrush(ref mediumPurple, Colors.MediumPurple);
		static ImmutableBrush mediumSeaGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.MediumSeaGreen"/>.</summary>
		public static SolidColorBrush MediumSeaGreen => GetBrush(ref mediumSeaGreen, Colors.MediumSeaGreen);
		static ImmutableBrush mediumSlateBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.MediumSlateBlue"/>.</summary>
		public static SolidColorBrush MediumSlateBlue => GetBrush(ref mediumSlateBlue, Colors.MediumSlateBlue);
		static ImmutableBrush mediumSpringGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.MediumSpringGreen"/>.</summary>
		public static SolidColorBrush MediumSpringGreen => GetBrush(ref mediumSpringGreen, Colors.MediumSpringGreen);
		static ImmutableBrush mediumTurquoise;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.MediumTurquoise"/>.</summary>
		public static SolidColorBrush MediumTurquoise => GetBrush(ref mediumTurquoise, Colors.MediumTurquoise);
		static ImmutableBrush mediumVioletRed;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.MediumVioletRed"/>.</summary>
		public static SolidColorBrush MediumVioletRed => GetBrush(ref mediumVioletRed, Colors.MediumVioletRed);
		static ImmutableBrush midnightBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.MidnightBlue"/>.</summary>
		public static SolidColorBrush MidnightBlue => GetBrush(ref midnightBlue, Colors.MidnightBlue);
		static ImmutableBrush mintCream;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.MintCream"/>.</summary>
		public static SolidColorBrush MintCream => GetBrush(ref mintCream, Colors.MintCream);
		static ImmutableBrush mistyRose;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.MistyRose"/>.</summary>
		public static SolidColorBrush MistyRose => GetBrush(ref mistyRose, Colors.MistyRose);
		static ImmutableBrush moccasin;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Moccasin"/>.</summary>
		public static SolidColorBrush Moccasin => GetBrush(ref moccasin, Colors.Moccasin);
		static ImmutableBrush navajoWhite;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.NavajoWhite"/>.</summary>
		public static SolidColorBrush NavajoWhite => GetBrush(ref navajoWhite, Colors.NavajoWhite);
		static ImmutableBrush navy;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Navy"/>.</summary>
		public static SolidColorBrush Navy => GetBrush(ref navy, Colors.Navy);
		static ImmutableBrush oldLace;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.OldLace"/>.</summary>
		public static SolidColorBrush OldLace => GetBrush(ref oldLace, Colors.OldLace);
		static ImmutableBrush olive;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Olive"/>.</summary>
		public static SolidColorBrush Olive => GetBrush(ref olive, Colors.Olive);
		static ImmutableBrush oliveDrab;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.OliveDrab"/>.</summary>
		public static SolidColorBrush OliveDrab => GetBrush(ref oliveDrab, Colors.OliveDrab);
		static ImmutableBrush orange;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Orange"/>.</summary>
		public static SolidColorBrush Orange => GetBrush(ref orange, Colors.Orange);
		static ImmutableBrush orangeRed;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.OrangeRed"/>.</summary>
		public static SolidColorBrush OrangeRed => GetBrush(ref orangeRed, Colors.OrangeRed);
		static ImmutableBrush orchid;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Orchid"/>.</summary>
		public static SolidColorBrush Orchid => GetBrush(ref orchid, Colors.Orchid);
		static ImmutableBrush paleGoldenrod;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.PaleGoldenrod"/>.</summary>
		public static SolidColorBrush PaleGoldenrod => GetBrush(ref paleGoldenrod, Colors.PaleGoldenrod);
		static ImmutableBrush paleGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.PaleGreen"/>.</summary>
		public static SolidColorBrush PaleGreen => GetBrush(ref paleGreen, Colors.PaleGreen);
		static ImmutableBrush paleTurquoise;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.PaleTurquoise"/>.</summary>
		public static SolidColorBrush PaleTurquoise => GetBrush(ref paleTurquoise, Colors.PaleTurquoise);
		static ImmutableBrush paleVioletRed;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.PaleVioletRed"/>.</summary>
		public static SolidColorBrush PaleVioletRed => GetBrush(ref paleVioletRed, Colors.PaleVioletRed);
		static ImmutableBrush papayaWhip;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.PapayaWhip"/>.</summary>
		public static SolidColorBrush PapayaWhip => GetBrush(ref papayaWhip, Colors.PapayaWhip);
		static ImmutableBrush peachPuff;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.PeachPuff"/>.</summary>
		public static SolidColorBrush PeachPuff => GetBrush(ref peachPuff, Colors.PeachPuff);
		static ImmutableBrush peru;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Peru"/>.</summary>
		public static SolidColorBrush Peru => GetBrush(ref peru, Colors.Peru);
		static ImmutableBrush pink;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Pink"/>.</summary>
		public static SolidColorBrush Pink => GetBrush(ref pink, Colors.Pink);
		static ImmutableBrush plum;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Plum"/>.</summary>
		public static SolidColorBrush Plum => GetBrush(ref plum, Colors.Plum);
		static ImmutableBrush powderBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.PowderBlue"/>.</summary>
		public static SolidColorBrush PowderBlue => GetBrush(ref powderBlue, Colors.PowderBlue);
		static ImmutableBrush purple;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Purple"/>.</summary>
		public static SolidColorBrush Purple => GetBrush(ref purple, Colors.Purple);
		static ImmutableBrush red;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Red"/>.</summary>
		public static SolidColorBrush Red => GetBrush(ref red, Colors.Red);
		static ImmutableBrush rosyBrown;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.RosyBrown"/>.</summary>
		public static SolidColorBrush RosyBrown => GetBrush(ref rosyBrown, Colors.RosyBrown);
		static ImmutableBrush royalBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.RoyalBlue"/>.</summary>
		public static SolidColorBrush RoyalBlue => GetBrush(ref royalBlue, Colors.RoyalBlue);
		static ImmutableBrush saddleBrown;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.SaddleBrown"/>.</summary>
		public static SolidColorBrush SaddleBrown => GetBrush(ref saddleBrown, Colors.SaddleBrown);
		static ImmutableBrush salmon;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Salmon"/>.</summary>
		public static SolidColorBrush Salmon => GetBrush(ref salmon, Colors.Salmon);
		static ImmutableBrush sandyBrown;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.SandyBrown"/>.</summary>
		public static SolidColorBrush SandyBrown => GetBrush(ref sandyBrown, Colors.SandyBrown);
		static ImmutableBrush seaGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.SeaGreen"/>.</summary>
		public static SolidColorBrush SeaGreen => GetBrush(ref seaGreen, Colors.SeaGreen);
		static ImmutableBrush seaShell;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.SeaShell"/>.</summary>
		public static SolidColorBrush SeaShell => GetBrush(ref seaShell, Colors.SeaShell);
		static ImmutableBrush sienna;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Sienna"/>.</summary>
		public static SolidColorBrush Sienna => GetBrush(ref sienna, Colors.Sienna);
		static ImmutableBrush silver;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Silver"/>.</summary>
		public static SolidColorBrush Silver => GetBrush(ref silver, Colors.Silver);
		static ImmutableBrush skyBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.SkyBlue"/>.</summary>
		public static SolidColorBrush SkyBlue => GetBrush(ref skyBlue, Colors.SkyBlue);
		static ImmutableBrush slateBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.SlateBlue"/>.</summary>
		public static SolidColorBrush SlateBlue => GetBrush(ref slateBlue, Colors.SlateBlue);
		static ImmutableBrush slateGray;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.SlateGray"/>.</summary>
		public static SolidColorBrush SlateGray => GetBrush(ref slateGray, Colors.SlateGray);
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.SlateGrey"/>.</summary>
		public static SolidColorBrush SlateGrey => SlateGray;
		static ImmutableBrush snow;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Snow"/>.</summary>
		public static SolidColorBrush Snow => GetBrush(ref snow, Colors.Snow);
		static ImmutableBrush springGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.SpringGreen"/>.</summary>
		public static SolidColorBrush SpringGreen => GetBrush(ref springGreen, Colors.SpringGreen);
		static ImmutableBrush steelBlue;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.SteelBlue"/>.</summary>
		public static SolidColorBrush SteelBlue => GetBrush(ref steelBlue, Colors.SteelBlue);
		static ImmutableBrush tan;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Tan"/>.</summary>
		public static SolidColorBrush Tan => GetBrush(ref tan, Colors.Tan);
		static ImmutableBrush teal;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Teal"/>.</summary>
		public static SolidColorBrush Teal => GetBrush(ref teal, Colors.Teal);
		static ImmutableBrush thistle;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Thistle"/>.</summary>
		public static SolidColorBrush Thistle => GetBrush(ref thistle, Colors.Thistle);
		static ImmutableBrush tomato;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Tomato"/>.</summary>
		public static SolidColorBrush Tomato => GetBrush(ref tomato, Colors.Tomato);
		static ImmutableBrush transparent;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Transparent"/>.</summary>
		public static SolidColorBrush Transparent => GetBrush(ref transparent, Colors.Transparent);
		static ImmutableBrush turquoise;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Turquoise"/>.</summary>
		public static SolidColorBrush Turquoise => GetBrush(ref turquoise, Colors.Turquoise);
		static ImmutableBrush violet;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Violet"/>.</summary>
		public static SolidColorBrush Violet => GetBrush(ref violet, Colors.Violet);
		static ImmutableBrush wheat;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Wheat"/>.</summary>
		public static SolidColorBrush Wheat => GetBrush(ref wheat, Colors.Wheat);
		static ImmutableBrush white;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.White"/>.</summary>
		public static SolidColorBrush White => GetBrush(ref white, Colors.White);
		static ImmutableBrush whiteSmoke;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.WhiteSmoke"/>.</summary>
		public static SolidColorBrush WhiteSmoke => GetBrush(ref whiteSmoke, Colors.WhiteSmoke);
		static ImmutableBrush yellow;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.Yellow"/>.</summary>
		public static SolidColorBrush Yellow => GetBrush(ref yellow, Colors.Yellow);
		static ImmutableBrush yellowGreen;
		/// <summary>Gets a <see cref="SolidColorBrush"/> of the system-defined color <see cref="Colors.YellowGreen"/>.</summary>
		public static SolidColorBrush YellowGreen => GetBrush(ref yellowGreen, Colors.YellowGreen);

	}
}
