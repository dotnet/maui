#nullable enable
#if __IOS__ || MACCATALYST
using PlatformView = Microsoft.Maui.Platform.MauiCheckBox;
#elif __ANDROID__
using PlatformView = AndroidX.AppCompat.Widget.AppCompatCheckBox;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.CheckBox;
#elif !PLATFORM
using PlatformView = System.Object;
#endif

using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers
{
	/// <summary>
	/// Represents the view handler for the abstract <see cref="ICheckBox"/> view and its platform-specific implementation.
	/// </summary>
	/// <seealso href="https://learn.microsoft.com/dotnet/maui/user-interface/handlers/">Conceptual documentation on handlers</seealso>
	public partial class CheckBoxHandler : ICheckBoxHandler
	{
		public static IPropertyMapper<ICheckBox, ICheckBoxHandler> Mapper = new PropertyMapper<ICheckBox, ICheckBoxHandler>(ViewHandler.ViewMapper)
		{
#if MONOANDROID
			[nameof(ICheckBox.Background)] = MapBackground,
#elif WINDOWS
			[nameof(ICheckBox.Background)] = static (handler, view) =>
			{
				ViewHandler.MapBackground(handler, view);
				if (handler.PlatformView is { } native)
				{
					var paint = view.Background;
					native.UpdateBackgroundStateResources(paint.IsNullOrEmpty() || paint is ImageSourcePaint ? null : native.Background);
				}
			},
#endif
#if __ANDROID__ || __IOS__ || MACCATALYST
			[nameof(IView.FlowDirection)] = static (handler, view) =>
			{
				ViewHandler.MapFlowDirection(handler, view);
				if (handler is CheckBoxHandler checkBoxHandler)
				{
					checkBoxHandler.InvalidateContentLayout();
				}
			},
#endif
			[nameof(ICheckBox.IsChecked)] = MapIsChecked,
			[nameof(ICheckBox.Foreground)] = MapForeground,
			[nameof(ICheckBoxContent.Content)] = static (handler, view) =>
			{
				if (handler is CheckBoxHandler checkBoxHandler)
				{
					checkBoxHandler.UpdateContent((view as ICheckBoxContent)?.Content);
				}
			},
		}.WithFrameworkMappingsSealed();

		partial void UpdateContent(object? content);

#if __ANDROID__ || __IOS__ || MACCATALYST
		const double ContentSpacing = 8;

		static Size MeasureContent(IView content, Size glyph, double width, double height)
		{
			var child = content.Measure(System.Math.Max(0, width - glyph.Width - ContentSpacing), height);
			return new Size(glyph.Width + ContentSpacing + child.Width, System.Math.Max(glyph.Height, child.Height));
		}

		static Rect GetContentBounds(double glyphWidth, Rect bounds, bool isRightToLeft)
		{
			var offset = glyphWidth + ContentSpacing;
			var x = isRightToLeft ? bounds.X : bounds.X + System.Math.Min(offset, bounds.Width);
			return new Rect(x, bounds.Y, System.Math.Max(0, bounds.Width - offset), bounds.Height);
		}
#endif

		public static CommandMapper<ICheckBox, CheckBoxHandler> CommandMapper = new(ViewCommandMapper)
		{
		};

		public CheckBoxHandler() : base(Mapper, CommandMapper)
		{

		}

		public CheckBoxHandler(IPropertyMapper? mapper)
			: base(mapper ?? Mapper, CommandMapper)
		{
		}

		public CheckBoxHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
			: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
		{
		}

		ICheckBox ICheckBoxHandler.VirtualView => VirtualView;

		PlatformView ICheckBoxHandler.PlatformView => PlatformView;

#if MONOANDROID
		/// <summary>
		/// Maps the abstract <see cref="IView.Background"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="check">The associated <see cref="ICheckBox"/> instance.</param>
		public static partial void MapBackground(ICheckBoxHandler handler, ICheckBox check);
#endif

		/// <summary>
		/// Maps the abstract <see cref="ICheckBox.IsChecked"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="check">The associated <see cref="ICheckBox"/> instance.</param>
		public static partial void MapIsChecked(ICheckBoxHandler handler, ICheckBox check);

		/// <summary>
		/// Maps the abstract <see cref="ICheckBox.Foreground"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="check">The associated <see cref="ICheckBox"/> instance.</param>
		public static partial void MapForeground(ICheckBoxHandler handler, ICheckBox check);
	}
}