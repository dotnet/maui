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
#if MONOANDROID || WINDOWS || __IOS__ || MACCATALYST
			[nameof(ICheckBox.Background)] = MapBackground,
#endif
#if __ANDROID__ || __IOS__ || MACCATALYST
			[nameof(IViewHandler.ContainerView)] = static (handler, view) =>
			{
				var hadContainer = handler.HasContainer;
				PropertyMapper.GetPropertyDirect(ViewMapper, nameof(IViewHandler.ContainerView))?.Invoke(handler, view);
				if (hadContainer != handler.HasContainer)
				{
					handler.UpdateValue(nameof(IView.Opacity));
				}
			},
#endif
#if __ANDROID__
			[nameof(IView.FlowDirection)] = static (handler, view) =>
			{
				ViewMapper.UpdateProperty(handler, view, nameof(IView.FlowDirection));
				if (handler is CheckBoxHandler checkBoxHandler)
				{
					checkBoxHandler.UpdateContentFlowDirection(view);
				}
			},
			[nameof(IView.Opacity)] = static (handler, view) =>
			{
				if (handler.IsConnectingHandler() && handler.ContainerView is CheckBoxContentHost host &&
					handler.PlatformView is { } native && view.Opacity != 1)
				{
					// Android's batched initialization applies opacity to the glyph.
					host.UpdateOpacity(view);
					native.UpdateOpacity(1);
				}
				else
				{
					ViewHandler.MapOpacity(handler, view);
				}
			},
#endif
#if __ANDROID__
			[nameof(IView.MinimumWidth)] = MapMinimumWidth,
			[nameof(IView.MinimumHeight)] = MapMinimumHeight,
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

		internal void DetachContentBeforeLogicalRemoval() => DetachPlatformContent();

		partial void DetachPlatformContent();

#if __ANDROID__ || __IOS__ || MACCATALYST
		const double ContentSpacing = 8;

		static Size MeasureContent(IView content, Size glyph, double width, double height)
		{
			var child = content.Measure(System.Math.Max(0, width - glyph.Width - ContentSpacing), height);
			return new Size(glyph.Width + ContentSpacing + child.Width, System.Math.Max(glyph.Height, child.Height));
		}

		static Rect GetContentBounds(double glyphWidth, Rect bounds, bool contentStartsAtLeft)
		{
			var offset = glyphWidth + ContentSpacing;
			var x = contentStartsAtLeft ? bounds.X : bounds.X + System.Math.Min(offset, bounds.Width);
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