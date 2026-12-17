#nullable disable
using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using CoreGraphics;
using Microsoft.Maui.Controls.Platform;
using UIKit;
using ContentSemantics = Microsoft.Maui.Platform.SemanticExtensions;

namespace Microsoft.Maui.Controls.Handlers.Compatibility
{
	[Obsolete("Frame is obsolete as of .NET 9. Please use Border instead.")]
	public class FrameRenderer : VisualElementRenderer<Frame>, Microsoft.Maui.Platform.IStockDecorativeAccessibilityHandler
	{
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The mapper is static shared handler metadata and is not retained by renderer instances.")]
		public static IPropertyMapper<Frame, FrameRenderer> Mapper
			= new PropertyMapper<Frame, FrameRenderer>(VisualElementRendererMapper)
			{
				[VisualElement.BackgroundColorProperty.PropertyName] = (h, _) => h.SetupLayer(),
				[VisualElement.BackgroundProperty.PropertyName] = (h, _) => h.SetupLayer(),
				[Microsoft.Maui.Controls.Frame.BorderColorProperty.PropertyName] = (h, _) => h.SetupLayer(),
				[Microsoft.Maui.Controls.Frame.CornerRadiusProperty.PropertyName] = (h, _) => h.SetupLayer(),
				[Microsoft.Maui.Controls.Frame.IsClippedToBoundsProperty.PropertyName] = (h, _) => h.SetupLayer(),
				[VisualElement.IsVisibleProperty.PropertyName] = (h, _) => h.SetupLayer(),
				[Controls.Frame.HasShadowProperty.PropertyName] = (h, _) => h.UpdateShadow(),
				[Microsoft.Maui.Controls.Frame.ContentProperty.PropertyName] = (h, _) => h.UpdateContent(),
			}.TrackFrameworkMappings();

		static readonly WeakReference<Action<IElementHandler, IElement>> DefaultContentMapping =
			PropertyMapper.GetWeakMappingReference(Mapper, nameof(IContentView.Content));

		bool HasCustomContentMapping =>
			!PropertyMapper.IsSameMapping(DefaultContentMapping, _mapper.GetProperty(nameof(IContentView.Content)));

		public static CommandMapper<Frame, FrameRenderer> CommandMapper
			= new CommandMapper<Frame, FrameRenderer>(VisualElementRendererCommandMapper);

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The frame content view is owned by the renderer and disposed in Dispose.")]
		FrameView _actualView;
		CGSize _previousSize;
		bool _isDisposed;

		readonly struct ContentMappingScope : IContentMappingScope
		{
			[ThreadStatic]
			internal static FrameRenderer MappingRenderer;
			[ThreadStatic]
			internal static (IContentView View, IView Content, bool IsElement, bool GroupsChildren)? MappedRole;

			readonly FrameRenderer _renderer;
			readonly FrameRenderer _previousRenderer;
			readonly (IContentView View, IView Content, bool IsElement, bool GroupsChildren)? _previousRole;
			readonly ContentSemantics.ContentRoleWriteScope _roleWrite;
			readonly bool _bulk;

			internal ContentMappingScope(FrameRenderer renderer, bool bulk)
			{
				_renderer = renderer;
				_previousRenderer = MappingRenderer;
				_previousRole = MappedRole;
				_roleWrite = new(renderer._actualView, bulk ? renderer : null);
				_bulk = bulk;
				MappingRenderer = renderer;
				MappedRole = null;
			}

			public bool Complete(IContentView updatedOwner)
			{
				if (_renderer._isDisposed || _renderer._actualView is not { } native)
					return false;

				if (MappedRole is not { } role
					|| !ReferenceEquals(_renderer.Element, role.View)
					|| !ReferenceEquals(role.View.PresentedContent, role.Content))
				{
					// A replacement mapper can skip UpdateContent, but its explicit host role still wins.
					if (updatedOwner is null || !ReferenceEquals(_renderer.Element, updatedOwner)
						|| !_renderer.HasCustomContentMapping)
						return false;

					var content = updatedOwner.PresentedContent;
					var replacementRole = _roleWrite.Role;
					if (_bulk && replacementRole.HasValue)
						replacementRole = native.IsAccessibilityElement;
					if (ContentSemantics.RefreshContentSemantics(_renderer)
						&& !_renderer._isDisposed && ReferenceEquals(_renderer._actualView, native)
						&& ReferenceEquals(_renderer.Element, updatedOwner)
						&& ReferenceEquals(updatedOwner.PresentedContent, content))
						ContentSemantics.RestoreContentMappedRole(native, updatedOwner, replacementRole);
					return true;
				}

				MappedRole = null;
				bool isElement = native.IsAccessibilityElement;
				bool groupsChildren = native.ShouldGroupAccessibilityChildren;
				bool? mappedRole = _roleWrite.Role;
				ContentSemantics.RefreshContentSemantics(_renderer);
				if (!_renderer._isDisposed && ReferenceEquals(_renderer._actualView, native)
					&& ReferenceEquals(_renderer.Element, role.View)
					&& ReferenceEquals(role.View.PresentedContent, role.Content))
				{
					// The native child tree is now final, but a mapper's host override still wins.
					ContentSemantics.SaveContentMappedRole(native, role.View, mappedRole);
					if (mappedRole.HasValue || isElement != role.IsElement)
						native.IsAccessibilityElement = isElement;
					if (groupsChildren != role.GroupsChildren)
						native.ShouldGroupAccessibilityChildren = groupsChildren;
					else if (isElement && (mappedRole.HasValue || isElement != role.IsElement))
						native.ShouldGroupAccessibilityChildren = false;
				}

				return true;
			}

			public void Dispose()
			{
				_roleWrite.Dispose();
				MappingRenderer = _previousRenderer;
				MappedRole = _previousRole;
			}
		}

		private protected override IContentMappingScope BeginContentMapping(bool bulk) =>
			new ContentMappingScope(this, bulk);

		private protected override UIView GetCompatibilityContentHost(bool stockOnly) =>
			!stockOnly || GetType() == typeof(FrameRenderer) ? _actualView : null;

		internal UIView NativeFrameView => _actualView;

		UIView Microsoft.Maui.Platform.IStockDecorativeAccessibilityHandler.GetStockAccessibilityContentHost(UIView platformView) =>
			GetType() == typeof(FrameRenderer)
			&& Element?.GetType() == typeof(Frame)
			&& ReferenceEquals(platformView, this)
			&& !HasLegacyRendererCallbacks
			&& _mapper is PropertyMapper { HasOnlyFrameworkMappings: true }
			? _actualView : null;

		public FrameRenderer() : base(Mapper, CommandMapper)
		{
			_actualView = new FrameView();
			AddSubview(_actualView);
		}

		public FrameRenderer(IPropertyMapper mapper)
			: this(mapper, CommandMapper)
		{
		}

		public FrameRenderer(IPropertyMapper mapper, CommandMapper commandMapper) : base(mapper, commandMapper)
		{
			AutoPackage = false;
		}

		public override void AddSubview(UIView view)
		{
			if (view != _actualView)
				_actualView.AddSubview(view);
			else
				base.AddSubview(view);
		}

		protected override void OnElementChanged(ElementChangedEventArgs<Frame> e)
		{
			base.OnElementChanged(e);

			if (e.NewElement != null)
			{
				_actualView.CrossPlatformLayout = e.NewElement;

				SetupLayer();
				UpdateShadow();
			}
		}

		protected override void OnElementPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			base.OnElementPropertyChanged(sender, e);
		}

		void UpdateContent()
		{
			var nativeFrame = _actualView;
			nativeFrame.ClearSubviews();

			var frame = Element;
			var content = frame?.Content;
			var context = MauiContext;
			if (content != null && context != null)
			{
				var nativeContent = content.ToPlatform(context);
				if (_isDisposed || nativeFrame.Handle == IntPtr.Zero
					|| !ReferenceEquals(_actualView, nativeFrame)
					|| !ReferenceEquals(Element, frame)
					|| !ReferenceEquals(MauiContext, context)
					|| !ReferenceEquals(frame.Content, content))
					return;

				nativeFrame.AddSubview(nativeContent);
			}

			bool captureRole = ReferenceEquals(ContentMappingScope.MappingRenderer, this)
				&& HasCustomContentMapping;
			if (RuntimeFeature.IsAccessibilityContentHierarchyEnabled
				&& (captureRole || ContentSemantics.IsMappingContentRole(this, nameof(IContentView.Content))))
			{
				var view = Element;
				if (ContentSemantics.RefreshContentSemantics(this) && captureRole
					&& !_isDisposed && _actualView is { } native
					&& view is IContentView owner && ReferenceEquals(Element, owner)
					&& ReferenceEquals(owner.PresentedContent, content))
				{
					ContentMappingScope.MappedRole = (owner, owner.PresentedContent, native.IsAccessibilityElement, native.ShouldGroupAccessibilityChildren);
					ContentSemantics.ResetContentRoleWrite(native);
				}
			}
		}

		public override void TraitCollectionDidChange(UITraitCollection previousTraitCollection)
		{
#pragma warning disable CA1422 // Validate platform compatibility
			base.TraitCollectionDidChange(previousTraitCollection);
#pragma warning restore CA1422 // Validate platform compatibility
			// Make sure the control adheres to changes in UI theme
			if (OperatingSystem.IsIOSVersionAtLeast(13) && previousTraitCollection?.UserInterfaceStyle != TraitCollection.UserInterfaceStyle)
				SetupLayer();
		}

		public virtual void SetupLayer()
		{
			if (_actualView == null)
				return;
			if (Element is not Frame element)
				return;

			float cornerRadius = element.CornerRadius;

			if (cornerRadius == -1f)
				cornerRadius = 5f; // default corner radius

			_actualView.Layer.CornerRadius = cornerRadius;
			_actualView.Layer.MasksToBounds = cornerRadius > 0;

			if (element.BackgroundColor == null)
				_actualView.Layer.BackgroundColor = Microsoft.Maui.Platform.ColorExtensions.BackgroundColor.CGColor;
			else
			{
				// BackgroundColor gets set on the base class too which messes with
				// the corner radius, shadow, etc. so override that behaviour here
				BackgroundColor = UIColor.Clear;
				_actualView.Layer.BackgroundColor = element.BackgroundColor.ToCGColor();
			}

			_actualView.Layer.RemoveBackgroundLayer();

			if (!Brush.IsNullOrEmpty(element.Background))
			{
				var backgroundLayer = this.GetBackgroundLayer(element.Background);

				if (backgroundLayer != null)
				{
					_actualView.Layer.BackgroundColor = UIColor.Clear.CGColor;

					backgroundLayer.BackgroundColor = ColorExtensions.BackgroundColor.CGColor;
					backgroundLayer.CornerRadius = cornerRadius;

					Layer.InsertBackgroundLayer(backgroundLayer, 0);
				}
			}

			if (element.BorderColor == null)
			{
				_actualView.Layer.BorderColor = UIColor.Clear.CGColor;
				_actualView.Layer.BorderWidth = 0;
			}
			else
			{
				var borderWidth = (int)(element is IBorderElement be ? be.BorderWidth : 1);
				borderWidth = Math.Max(1, borderWidth);

				_actualView.Layer.BorderColor = element.BorderColor.ToCGColor();
				_actualView.Layer.BorderWidth = borderWidth;
			}

			Layer.RasterizationScale = UIScreen.MainScreen.Scale;
			Layer.ShouldRasterize = true;
			Layer.MasksToBounds = false;

			_actualView.Layer.RasterizationScale = UIScreen.MainScreen.Scale;
			_actualView.Layer.ShouldRasterize = true;
			_actualView.Layer.MasksToBounds = element.IsClippedToBoundsSet(true);
		}

		void UpdateShadow()
		{
			if (Element is IElement element)
				element.Handler?.UpdateValue(nameof(IView.Shadow));
		}

		public override void LayoutSubviews()
		{
			if (_previousSize != Bounds.Size)
			{
				SetNeedsDisplay();
			}

			base.LayoutSubviews();
		}

		public override CGSize SizeThatFits(CGSize size)
		{
			return _actualView.SizeThatFits(size);
		}

		public override void Draw(CGRect rect)
		{
			if (_actualView != null)
				_actualView.Frame = Bounds;

			base.Draw(rect);

			_previousSize = Bounds.Size;
		}

		protected override void Dispose(bool disposing)
		{
			if (_isDisposed)
				return;

			_isDisposed = true;

			base.Dispose(disposing);

			if (disposing)
			{
				if (_actualView != null)
				{
					for (var i = 0; i < _actualView.GestureRecognizers?.Length; i++)
						_actualView.GestureRecognizers.Remove(_actualView.GestureRecognizers[i]);

					for (var j = 0; j < _actualView.Subviews.Length; j++)
						_actualView.Subviews.Remove(_actualView.Subviews[j]);

					_actualView.RemoveFromSuperview();
					_actualView.Dispose();
					_actualView = null;
				}
			}
		}

		[Microsoft.Maui.Controls.Internals.Preserve(Conditional = true)]
		class FrameView : Microsoft.Maui.Platform.ContentView
		{
			public override void RemoveFromSuperview()
			{
				for (var i = Subviews.Length - 1; i >= 0; i--)
				{
					var item = Subviews[i];
					item.RemoveFromSuperview();
				}
			}

			public override bool PointInside(CGPoint point, UIEvent uievent)
			{
				foreach (var view in Subviews)
				{
					if (view.HitTest(ConvertPointToView(point, view), uievent) != null)
						return true;
				}

				return false;
			}
		}
	}
}
