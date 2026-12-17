#if __IOS__ || MACCATALYST
using PlatformView = Microsoft.Maui.Platform.MauiShapeView;
#elif MONOANDROID
using PlatformView = Microsoft.Maui.Platform.MauiShapeView;
#elif WINDOWS
using PlatformView = Microsoft.Maui.Graphics.Win2D.W2DGraphicsView;
#elif (NETSTANDARD || !PLATFORM) || (NET6_0_OR_GREATER && !IOS && !ANDROID)
using PlatformView = System.Object;
#endif


namespace Microsoft.Maui.Handlers
{
	public partial class ShapeViewHandler : IShapeViewHandler
	{
		public static IPropertyMapper<IShapeView, IShapeViewHandler> Mapper = CreateDefaultMapper();

		internal static PropertyMapper<IShapeView, IShapeViewHandler> CreateDefaultMapper() => new PropertyMapper<IShapeView, IShapeViewHandler>(ViewHandler.ViewMapper)
		{
			[nameof(IShapeView.Background)] = MapBackground,
			[nameof(IView.FlowDirection)] = MapFlowDirection,
			[nameof(IShapeView.Shape)] = MapShape,
			[nameof(IShapeView.Aspect)] = MapAspect,
			[nameof(IShapeView.Fill)] = MapFill,
			[nameof(IShapeView.Stroke)] = MapStroke,
			[nameof(IShapeView.StrokeThickness)] = MapStrokeThickness,
			[nameof(IShapeView.StrokeDashPattern)] = MapStrokeDashPattern,
			[nameof(IShapeView.StrokeDashOffset)] = MapStrokeDashOffset,
			[nameof(IShapeView.StrokeLineCap)] = MapStrokeLineCap,
			[nameof(IShapeView.StrokeLineJoin)] = MapStrokeLineJoin,
			[nameof(IShapeView.StrokeMiterLimit)] = MapStrokeMiterLimit
		}.TrackFrameworkMappings();

		public static CommandMapper<IShapeView, IShapeViewHandler> CommandMapper = new(ViewCommandMapper)
		{
		};

		public ShapeViewHandler() : base(Mapper, CommandMapper)
		{
		}

		public ShapeViewHandler(IPropertyMapper? mapper)
			: base(mapper ?? Mapper, CommandMapper)
		{
		}

		public ShapeViewHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
			: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
		{
		}

		IShapeView IShapeViewHandler.VirtualView => VirtualView;

		PlatformView IShapeViewHandler.PlatformView => PlatformView;

#if __IOS__ || MACCATALYST
		internal virtual bool IsStockShapeHandler => GetType() == typeof(ShapeViewHandler);
#endif

#if WINDOWS || IOS || MACCATALYST || ANDROID
		public static void MapBackground(IShapeViewHandler handler, IShapeView shapeView)
		{
			// If Fill and Background are not null, will use Fill for the Shape background
			// and Background for the ShapeView background.
			if (shapeView.Background is not null && shapeView.Fill is not null)
			{
				handler.UpdateValue(nameof(IViewHandler.ContainerView));
				handler.ToPlatform().UpdateBackground(shapeView);
			}

			if (shapeView.Background is not null || shapeView.Fill is not null)
			{
				handler.PlatformView?.InvalidateShape(shapeView);
			}
		}

		public static void MapFlowDirection(IShapeViewHandler handler, IShapeView shapeView)
  		{
			handler.PlatformView?.UpdateFlowDirection(shapeView);
   			handler.PlatformView?.InvalidateShape(shapeView);
  		}
#endif
	}
}