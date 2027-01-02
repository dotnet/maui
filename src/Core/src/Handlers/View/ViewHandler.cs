using System;
using Microsoft.Maui.Graphics;
using System.Diagnostics;
#if __IOS__ || MACCATALYST
using PlatformView = UIKit.UIView;
#elif __ANDROID__
using PlatformView = Android.Views.View;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;
#elif !PLATFORM
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui.Handlers
{
	/// <summary>
	/// Base class for handlers that manage views which implement <see cref="IView"/>.
	/// </summary>
	/// <remarks>Handlers map virtual views (.NET MAUI layer) to controls on each platform (iOS, Android, Windows, macOS, etc.), which are known as platform views.
	/// Handlers are also responsible for instantiating the underlying platform view, and mapping the cross-platform control API to the platform view API. </remarks>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	public abstract partial class ViewHandler : ElementHandler, IViewHandler
	{
		internal const string ShowContextFlyoutCommandKey = "ShowContextFlyout";

		/// <summary>
		/// A dictionary that maps the virtual view properties to their platform view counterparts.
		/// </summary>
		public static IPropertyMapper<IView, IViewHandler> ViewMapper =
			new PropertyMapper<IView, IViewHandler>(ElementHandler.ElementMapper)
			{
				// This property is a special one and needs to be set before other properties.
				[nameof(IViewHandler.ContainerView)] = MapContainerView,
#if ANDROID
				// On Android we try to reduce JNI calls by batch-initializing many properties in one call.
				// Properties involved are:
				//     Visibility, MinimumHeight, MinimumWidth, IsEnabled, Opacity, TranslationX, TranslationY,
				//     Scale, ScaleX, ScaleY, Rotation, RotationX, RotationY, AnchorX, AnchorY
				//
				// The single mappers will behave as noop thanks to the `handler.IsConnectingHandler()` check.
				// The end user can still replace the mappers or append code to them, and it will be executed.
				["_InitializeBatchedProperties"] = MapInitializeBatchedProperties,
#endif

				[nameof(IView.AutomationId)] = MapAutomationId,
				[nameof(IView.Clip)] = MapClip,
				[nameof(IView.Shadow)] = MapShadow,
				[nameof(IView.Visibility)] = MapVisibility,
				[nameof(IView.Background)] = MapBackground,
				[nameof(IView.FlowDirection)] = MapFlowDirection,
				[nameof(IView.Width)] = MapWidth,
				[nameof(IView.Height)] = MapHeight,
				[nameof(IView.MinimumHeight)] = MapMinimumHeight,
				[nameof(IView.MaximumHeight)] = MapMaximumHeight,
				[nameof(IView.MinimumWidth)] = MapMinimumWidth,
				[nameof(IView.MaximumWidth)] = MapMaximumWidth,
				[nameof(IView.IsEnabled)] = MapIsEnabled,
				[nameof(IView.Opacity)] = MapOpacity,
				[nameof(IView.Semantics)] = MapSemantics,
				[nameof(IView.TranslationX)] = MapTranslationX,
				[nameof(IView.TranslationY)] = MapTranslationY,
				[nameof(IView.Scale)] = MapScale,
				[nameof(IView.ScaleX)] = MapScaleX,
				[nameof(IView.ScaleY)] = MapScaleY,
				[nameof(IView.Rotation)] = MapRotation,
				[nameof(IView.RotationX)] = MapRotationX,
				[nameof(IView.RotationY)] = MapRotationY,
				[nameof(IView.AnchorX)] = MapAnchorX,
				[nameof(IView.AnchorY)] = MapAnchorY,
#pragma warning disable CS0618 // Type or member is obsolete
				[nameof(IBorder.Border)] = MapBorderView,
#pragma warning restore CS0618 // Type or member is obsolete
#if ANDROID || WINDOWS
				[nameof(IToolbarElement.Toolbar)] = MapToolbar,
#endif
				[nameof(IView.InputTransparent)] = MapInputTransparent,
				[nameof(IToolTipElement.ToolTip)] = MapToolTip,
				[nameof(IContextFlyoutElement.ContextFlyout)] = MapContextFlyout,

#if ANDROID || IOS || MACCATALYST
				[nameof(ISafeAreaElement.SafeAreaEdges)] = MapSafeAreaEdges
#endif
			}.WithFrameworkMappingsSealed();

		// MAUI's own transform mappings, captured right after ViewMapper is built and before app code can append to or
		// replace them (ViewMapper is mutable). The animation engine coalesces one frame's transform updates into one
		// platform rebuild only for properties still mapped to these; a customized mapping runs as usual.
		// Declared before BuiltInTransformMappings: static initializers run in textual order.
		internal static readonly string[] TransformMappingKeys =
		{
			nameof(IView.TranslationX), nameof(IView.TranslationY), nameof(IView.Scale), nameof(IView.ScaleX), nameof(IView.ScaleY),
			nameof(IView.Rotation), nameof(IView.RotationX), nameof(IView.RotationY), nameof(IView.AnchorX), nameof(IView.AnchorY),
		};

		internal static readonly System.Action<IElementHandler, IElement>?[] BuiltInTransformMappings = CaptureTransformMappings();

		static System.Action<IElementHandler, IElement>?[] CaptureTransformMappings()
		{
			var mappings = new System.Action<IElementHandler, IElement>?[TransformMappingKeys.Length];
			for (var i = 0; i < mappings.Length; i++)
				mappings[i] = ViewMapper.GetProperty(TransformMappingKeys[i]);
			return mappings;
		}

		/// <summary>
		/// A dictionary that maps the virtual view commands to their platform view counterparts.
		/// </summary>
		/// <remarks>The concept or a command mapper is very similar to the property mapper with
		/// the addition that you can provide extra data in the form of arguments with the command mapper.</remarks>
		public static CommandMapper<IView, IViewHandler> ViewCommandMapper = new CommandMapper<IView, IViewHandler>()
		{
			[nameof(IView.InvalidateMeasure)] = MapInvalidateMeasure,
			[nameof(IView.Frame)] = MapFrame,
			[nameof(IView.ZIndex)] = MapZIndex,
			[nameof(IView.Focus)] = MapFocus,
			[nameof(IView.Unfocus)] = MapUnfocus,
			[ShowContextFlyoutCommandKey] = MapShowContextFlyout,
		}.WithFrameworkMappingsSealed();

		// The built-in Frame command, captured right after ViewCommandMapper is built and before app code can replace the
		// mapper. MapFrame ignores its args, so the arrange pass boxes the frame only for a command that might read it.
		internal static readonly CommandMapper.FrameworkCell? BuiltInFrameCommand = ViewCommandMapper.GetFrameworkCell(nameof(IView.Frame));

		// Handler types declared outside the framework assemblies might override Invoke and read the args of any command.
		// No handler type declared in Core or Controls overrides it (CoreHandlersDoNotOverrideInvoke and
		// ControlsViewHandlersDoNotOverrideInvoke check that).
		readonly bool _mayOverrideInvoke;

		bool _hasContainer;

		internal DataFlowDirection DataFlowDirection { get; set; }

		/// <summary>
		/// Initializes a new instance of the <see cref="ViewHandler"/> class.
		/// </summary>
		/// <param name="mapper">The default mapper to use for this handler.</param>
		/// <param name="commandMapper">The command mapper to use for this handler.</param>
		protected ViewHandler(IPropertyMapper mapper, CommandMapper? commandMapper = null)
			: base(mapper, commandMapper ?? ViewCommandMapper)
		{
			_mayOverrideInvoke = GetType().Assembly != typeof(ViewHandler).Assembly && !IsFrameworkHandlerType;
		}

		/// <summary>
		/// Whether the runtime type of this handler is declared in a framework assembly whose handlers don't override
		/// <see cref="ElementHandler.Invoke(string, object?)"/>. Overrides must return <see langword="true"/> only for
		/// types declared in their own assembly, never for app subclasses. Evaluated once, from the constructor.
		/// </summary>
		internal virtual bool IsFrameworkHandlerType => false;

		/// <summary>
		/// Invokes the <see cref="IView.Frame"/> command of <paramref name="viewHandler"/>, whose platform view has been
		/// arranged to <paramref name="frame"/>. The frame is boxed for the command only if something might read it.
		/// </summary>
		internal static void InvokeFrame(IViewHandler viewHandler, Rect frame)
		{
			if (viewHandler is not ViewHandler { _mayOverrideInvoke: false } handler)
			{
				viewHandler.Invoke(nameof(IView.Frame), frame);
				return;
			}

			// What ElementHandler.Invoke does, which this handler doesn't override.
			if (handler.VirtualView is IElement virtualView)
				handler._commandMapper?.InvokeBoxingArgsIfRead(handler, virtualView, nameof(IView.Frame), frame, BuiltInFrameCommand);
		}

		/// <summary>
		/// Gets or sets a value that indicates whether the <see cref="PlatformView"/> is contained within a view.
		/// </summary>
		/// <remarks>When set to <see langword="true"/>, <see cref="SetupContainer"/> is called to setup the container view.
		/// When set to <see langword="false"/>, <see cref="RemoveContainer"/> is called to remove the current container view.</remarks>
		public bool HasContainer
		{
			get => _hasContainer;
			set
			{
				if (_hasContainer == value)
					return;

				_hasContainer = value;

				if (value)
					SetupContainer();
				else
					RemoveContainer();
			}
		}

		/// <summary>
		/// Gets a value that indicates whether or not the <see cref="VirtualView"/> needs a container view.
		/// </summary>
		public virtual bool NeedsContainer
		{
			get => VirtualView.NeedsContainer();
		}

		/// <summary>
		/// Constructs the <see cref="ContainerView"/> and adds <see cref="PlatformView"/> to a container.
		/// </summary>
		/// <remarks>This method is called when <see cref="HasContainer"/> is set to <see langword="true"/>.
		/// An override that cannot reach the <see cref="ContainerView"/> setter - that is, one declared outside of this
		/// assembly - should publish the container it created by calling <see cref="SetContainerView(PlatformView?)"/>.</remarks>
		protected abstract void SetupContainer();

		/// <summary>
		/// Deconstructs the <see cref="ContainerView"/> and removes <see cref="PlatformView"/> from its container. 
		/// </summary>
		/// <remarks>This method is called when <see cref="HasContainer"/> is set to <see langword="false"/>.
		/// An override that cannot reach the <see cref="ContainerView"/> setter - that is, one declared outside of this
		/// assembly - should clear the container it removed by calling <see cref="SetContainerView(PlatformView?)"/> with
		/// <see langword="null"/>.</remarks>
		protected abstract void RemoveContainer();

		/// <summary>
		/// Gets the view that acts as a container for the <see cref="PlatformView"/>.
		/// </summary>
		/// <remarks>Note that this can be <see langword="null"/>. Especially when <see cref="HasContainer"/> is set to <see langword="false"/> this value might not be set.</remarks>
		public PlatformView? ContainerView { get; private protected set; }

		/// <summary>
		/// Sets or clears the view returned by <see cref="ContainerView"/>.
		/// </summary>
		/// <param name="containerView">The platform view that wraps <see cref="PlatformView"/>, or <see langword="null"/> to clear the current container view.</param>
		/// <remarks>
		/// <para>This is the supported way for a handler that lives in another assembly - for example a platform backend that
		/// ships outside of .NET MAUI - to participate in the container view lifecycle. Call it from
		/// <see cref="SetupContainer"/> after the container has been created and the <see cref="PlatformView"/> has been
		/// re-parented into it, and call it with <see langword="null"/> from <see cref="RemoveContainer"/> after the
		/// <see cref="PlatformView"/> has been moved back to the original parent.</para>
		/// <para>This method only records the container view; it never re-parents views, and it does not change
		/// <see cref="HasContainer"/>. Attaching and detaching the platform views remains the responsibility of the
		/// <see cref="SetupContainer"/> and <see cref="RemoveContainer"/> overrides, which .NET MAUI invokes when
		/// <see cref="HasContainer"/> changes.</para>
		/// <example>
		/// A handler in an external backend assembly:
		/// <code language="csharp">
		/// public class MyBackendViewHandler&lt;TVirtualView, TPlatformView&gt; : ViewHandler&lt;TVirtualView, TPlatformView&gt;
		///     where TVirtualView : class, IView
		///     where TPlatformView : MyPlatformView
		/// {
		///     public override bool NeedsContainer =>
		///         VirtualView?.Background is not null ||
		///         VirtualView?.Clip is not null ||
		///         VirtualView?.Shadow is not null ||
		///         base.NeedsContainer;
		///
		///     protected override void SetupContainer()
		///     {
		///         if (PlatformView is null || ContainerView is not null)
		///             return;
		///
		///         var wrapper = new MyWrapperView();
		///         var parent = PlatformView.Parent;
		///         parent?.Remove(PlatformView);
		///         wrapper.Content = PlatformView;
		///         parent?.Add(wrapper);
		///
		///         SetContainerView(wrapper);
		///     }
		///
		///     protected override void RemoveContainer()
		///     {
		///         if (ContainerView is not MyWrapperView wrapper)
		///         {
		///             SetContainerView(null);
		///             return;
		///         }
		///
		///         var parent = wrapper.Parent;
		///         parent?.Remove(wrapper);
		///         wrapper.Content = null;
		///         parent?.Add(PlatformView);
		///
		///         SetContainerView(null);
		///     }
		/// }
		/// </code>
		/// </example>
		/// </remarks>
		/// <exception cref="System.ArgumentException">Thrown when <paramref name="containerView"/> is not a container type that this handler supports.</exception>
		protected void SetContainerView(PlatformView? containerView)
		{
			if (containerView is not null)
			{
				ValidateContainerView(containerView);
			}

			ContainerView = containerView;
		}

		/// <summary>
		/// Validates that <paramref name="containerView"/> is a container type this handler supports, throwing if it is not.
		/// </summary>
		/// <param name="containerView">The candidate container view. This is never <see langword="null"/>.</param>
		/// <remarks>
		/// <para>Called by <see cref="SetContainerView(PlatformView?)"/> before the value is stored. Override this when a derived
		/// handler shadows <see cref="ContainerView"/> with a more specific type, so that an unsupported container is rejected
		/// where the mistake is made instead of surfacing later as an <see cref="System.InvalidCastException"/> from the
		/// shadowing getter.</para>
		/// <para>The .NET MAUI iOS and Mac Catalyst handlers use this to require a
		/// <see cref="Platform.WrapperView"/>. An external backend that shadows <see cref="ContainerView"/> with its own
		/// wrapper type should do the same.</para>
		/// <para>Note that <paramref name="containerView"/> is typed as the platform view type of the target framework,
		/// which is <see cref="object"/> on the non-platform (neutral) build. An override must therefore match that type
		/// rather than the backend's own platform type, and test the concrete wrapper type with a pattern match.</para>
		/// <example>
		/// <code language="csharp">
		/// public new MyWrapperView? ContainerView => (MyWrapperView?)base.ContainerView;
		///
		/// // The parameter type is the target framework's platform view type - 'object' on the neutral build.
		/// protected override void ValidateContainerView(object containerView)
		/// {
		///     if (containerView is not MyWrapperView)
		///     {
		///         throw new ArgumentException(
		///             $"The container view must be a {nameof(MyWrapperView)}.",
		///             nameof(containerView));
		///     }
		///
		///     base.ValidateContainerView(containerView);
		/// }
		/// </code>
		/// </example>
		/// </remarks>
		/// <exception cref="System.ArgumentException">Thrown by overrides when <paramref name="containerView"/> is not supported.</exception>
		protected virtual void ValidateContainerView(PlatformView containerView)
		{
		}

		private protected override void OnDisconnecting()
		{
#if WINDOWS
			// Unfocused handlers and triggers can map properties while clearing focus.
			// Run them before ElementHandler clears PlatformView.
			UpdateIsFocused(false);

			// Preserve the Windows wrapper and its visual-tree position across handler reconnects.
			// ReconnectContainer attaches the newly created platform view to this same wrapper.
			// Removing it here would force SetupContainer to create a replacement wrapper.
			if (ContainerView is Platform.WrapperView)
			{
				base.OnDisconnecting();
				return;
			}
#endif

			// The platform view is still reachable here, which is the same precondition RemoveContainer()
			// runs under during normal operation, so existing overrides stay on their supported path.
			// Without this, ContainerView and HasContainer would survive the disconnect and a later
			// reconnect would skip SetupContainer() and keep pointing at the stale container.
			if (HasContainer)
			{
				HasContainer = false;
			}

			ContainerView = null;

			base.OnDisconnecting();
		}

		object? IViewHandler.ContainerView => ContainerView;

		/// <summary>
		/// Gets or sets the platform representation of the view associated to this handler.
		/// </summary>
		/// <remarks>This property holds the reference to platform layer view, e.g. the iOS/macOS, Android or Windows view.
		/// The abstract (.NET MAUI) view is found in <see cref="VirtualView"/>.</remarks>
		public new PlatformView? PlatformView
		{
			get => (PlatformView?)base.PlatformView;
			private protected set => base.PlatformView = value;
		}

		/// <summary>
		/// Gets or sets the .NET MAUI repesentation of the view associated to this handler.
		/// </summary>
		/// <remarks>This property holds the reference to the abstract (.NET MAUI) view.
		/// The platform view is found in <see cref="PlatformView"/>.</remarks>
		public new IView? VirtualView
		{
			get => (IView?)base.VirtualView;
			private protected set => base.VirtualView = value;
		}

		/// <inheritdoc/>
		public abstract Size GetDesiredSize(double widthConstraint, double heightConstraint);

		/// <inheritdoc/>
		public abstract void PlatformArrange(Rect frame);

		private protected abstract PlatformView OnCreatePlatformView();

		private protected sealed override object OnCreatePlatformElement() =>
			OnCreatePlatformView();

#if ANDROID

		static void MapInitializeBatchedProperties(IViewHandler handler, IView view)
		{
			if (handler.PlatformView is PlatformView pv)
			{
				pv.Initialize(view);
			}	
		}
#endif


#if PLATFORM
		private protected abstract void OnConnectHandler(PlatformView platformView);

		partial void ConnectingHandler(PlatformView? platformView);
		partial void ConnectedHandler(PlatformView platformView);

		private protected sealed override void OnConnectHandler(object platformView)
		{
			ConnectingHandler((PlatformView)platformView);
			OnConnectHandler((PlatformView)platformView);
			ConnectedHandler((PlatformView)platformView);
		}

		private protected abstract void OnDisconnectHandler(PlatformView platformView);

		partial void DisconnectingHandler(PlatformView platformView);

		private protected sealed override void OnDisconnectHandler(object platformView)
		{
			DisconnectingHandler((PlatformView)platformView);
			OnDisconnectHandler((PlatformView)platformView);
		}
#endif

		/// <summary>
		/// Maps the abstract <see cref="IView.Width"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapWidth(IViewHandler handler, IView view)
		{
			((PlatformView?)handler.PlatformView)?.UpdateWidth(view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.Height"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapHeight(IViewHandler handler, IView view)
		{
			((PlatformView?)handler.PlatformView)?.UpdateHeight(view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.MinimumHeight"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapMinimumHeight(IViewHandler handler, IView view)
		{
#if ANDROID
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}
#elif !WINDOWS // TODO: Investigate why we can't skip this on Windows
			if (handler.IsConnectingHandler() && double.IsNaN(view.MinimumHeight))
			{
				return;
			}
#endif

			((PlatformView?)handler.PlatformView)?.UpdateMinimumHeight(view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.MaximumHeight"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapMaximumHeight(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler() && double.IsPositiveInfinity(view.MaximumHeight))
			{
				return;
			}

			((PlatformView?)handler.PlatformView)?.UpdateMaximumHeight(view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.MinimumWidth"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapMinimumWidth(IViewHandler handler, IView view)
		{
#if ANDROID
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}
#elif !WINDOWS // TODO: Investigate why we can't skip this on Windows
			if (handler.IsConnectingHandler() && double.IsNaN(view.MinimumWidth))
			{
				return;
			}
#endif

			((PlatformView?)handler.PlatformView)?.UpdateMinimumWidth(view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.MaximumWidth"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapMaximumWidth(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler() && double.IsPositiveInfinity(view.MaximumWidth))
			{
				return;
			}

			((PlatformView?)handler.PlatformView)?.UpdateMaximumWidth(view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.IsEnabled"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapIsEnabled(IViewHandler handler, IView view)
		{
#if ANDROID
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}
#endif

#if IOS || MACCATALYST
			bool mapReadOnlyEntryInteraction = view is IEntry { IsReadOnly: true } &&
				handler.PlatformView is Platform.MauiTextField { ReadOnlyEntryGesturesEnabled: true };
			if (!mapReadOnlyEntryInteraction)
			{
				MapInputTransparentToContainer(handler, view);
			}
#endif
			((PlatformView?)handler.PlatformView)?.UpdateIsEnabled(view);

#if IOS || MACCATALYST
			if (mapReadOnlyEntryInteraction)
			{
				handler.UpdateValue(nameof(IView.InputTransparent));
			}
#endif
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.Visibility"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapVisibility(IViewHandler handler, IView view)
		{
			var isConnectingHandler = handler.IsConnectingHandler();

			if (isConnectingHandler && view.Visibility == Visibility.Visible)
			{
				// Views are visible by default, so we don't need to map this property
				return;
			}

			if (handler.HasContainer)
			{
				((PlatformView?)handler.ContainerView)?.UpdateVisibility(view);
			}

#if ANDROID
			if (isConnectingHandler)
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}
#endif

			((PlatformView?)handler.PlatformView)?.UpdateVisibility(view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.Background"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapBackground(IViewHandler handler, IView view)
		{
			if (handler.PlatformView is not PlatformView platformView)
				return;

			if (view.Background is ImageSourcePaint image)
			{
				var provider = handler.GetRequiredService<IImageSourceServiceProvider>();

				platformView.UpdateBackgroundImageSourceAsync(image.ImageSource, provider)
					.FireAndForget(handler);
			}
			else
			{
				platformView.UpdateBackground(view);
			}
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.FlowDirection"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapFlowDirection(IViewHandler handler, IView view)
		{
#if !(IOS || MACCATALYST)
			// All platforms match parent's flow direction by default, except for iOS/macOS where we have to manually set it.
			if (handler.IsConnectingHandler() && view.FlowDirection == FlowDirection.MatchParent)
			{
				return;
			}
#endif

			((PlatformView?)handler.PlatformView)?.UpdateFlowDirection(view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.Opacity"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapOpacity(IViewHandler handler, IView view)
		{
#if ANDROID
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}
#else
			if (handler.IsConnectingHandler() && view.Opacity == 1)
				return;
#endif

			if (handler.HasContainer)
			{
				((PlatformView?)handler.ContainerView)?.UpdateOpacity(view);
				//We don't want the control opacity to be reduced by the container one, so we always set 100% to the control if it has a container
				((PlatformView?)handler.PlatformView)?.UpdateOpacity(1);
			}
			else
				((PlatformView?)handler.PlatformView)?.UpdateOpacity(view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.AutomationId"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapAutomationId(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler() && view.AutomationId is null)
				return;

			((PlatformView?)handler.PlatformView)?.UpdateAutomationId(view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.Clip"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapClip(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler() && view.Clip is null)
				return;

			if (!handler.IsMappingProperties())
			{
				// ContainerView is already being mapped
				handler.UpdateValue(nameof(IViewHandler.ContainerView));
			}

			((PlatformView?)handler.ContainerView)?.UpdateClip(view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.Shadow"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapShadow(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler() && view.Shadow is null)
				return;

			if (!handler.IsMappingProperties())
			{
				// ContainerView is already being mapped
				handler.UpdateValue(nameof(IViewHandler.ContainerView));
			}

			((PlatformView?)handler.ContainerView)?.UpdateShadow(view);
		}

		static partial void MappingSemantics(IViewHandler handler, IView view);

		/// <summary>
		/// Maps the abstract <see cref="IView.Semantics"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapSemantics(IViewHandler handler, IView view)
		{
			MappingSemantics(handler, view);
			((PlatformView?)handler.PlatformView)?.UpdateSemantics(view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.InvalidateMeasure"/> method to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		/// <param name="args">The arguments passed associated to this event.</param>
		public static void MapInvalidateMeasure(IViewHandler handler, IView view, object? args)
		{
			(handler.PlatformView as PlatformView)?.InvalidateMeasure(view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IViewHandler.ContainerView"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapContainerView(IViewHandler handler, IView view)
		{
			bool hasContainerOldValue = handler.HasContainer;

			if (handler is ViewHandler viewHandler)
			{
#if WINDOWS
				// Reusing a disconnected handler creates a new platform view; preserve the wrapper's visual-tree slot.
				if (hasContainerOldValue)
					viewHandler.ReconnectContainer();
#endif

				var needsContainer = viewHandler.NeedsContainer;

#if IOS || MACCATALYST
				// Swapping the wrapper in and out reparents the platform view and invalidates layout,
				// which is expensive when Clip/Shadow toggle frequently (for example while scrolling).
				// An idle WrapperView is visually inert, so apps can opt in to keeping it until the
				// handler disconnects. This is off by default because it changes the observable
				// HasContainer/ContainerView/ToPlatform() values after Clip/Shadow are cleared.
				if (!needsContainer && hasContainerOldValue &&
					RuntimeFeature.IsiOSIdleWrapperViewRetentionEnabled &&
					viewHandler.CanRetainUnneededContainer)
					needsContainer = true;
#endif

				handler.HasContainer = needsContainer;
			}
			else
				handler.HasContainer = view.NeedsContainer();

#if IOS || MACCATALYST || WINDOWS
			MapInputTransparentToContainer(handler, view);
#endif

			if (hasContainerOldValue != handler.HasContainer)
			{
				handler.UpdateValue(nameof(IView.Visibility));

#if WINDOWS
				handler.UpdateValue(nameof(IView.Opacity));
#endif
			}
		}

#pragma warning disable CS0618 // Type or member is obsolete
		/// <summary>
		/// Maps the abstract <see cref="IBorder.Border"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapBorderView(IViewHandler handler, IView view)
		{
			handler.UpdateValue(nameof(IViewHandler.ContainerView));

			((PlatformView?)handler.ContainerView)?.UpdateBorder(view);
		}
#pragma warning restore CS0618 // Type or member is obsolete

		static partial void MappingFrame(IViewHandler handler, IView view);

		/// <summary>
		/// Maps the abstract <see cref="IView.Frame"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		/// <param name="args">The arguments passed associated to this event.</param>
		public static void MapFrame(IViewHandler handler, IView view, object? args)
		{
			MappingFrame(handler, view);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.ZIndex"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		/// <param name="args">The arguments passed associated to this event.</param>
		public static void MapZIndex(IViewHandler handler, IView view, object? args)
		{
			if (view.Parent is ILayout layout)
			{
				layout.Handler?.Invoke(nameof(ILayoutHandler.UpdateZIndex), view);
			}
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.Focus"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		/// <param name="args">The arguments passed associated to this event.</param>
		public static void MapFocus(IViewHandler handler, IView view, object? args)
		{
			if (args is not FocusRequest request)
				return;

#if ANDROID
			RememberForFocusTracking(handler);
#endif
			((PlatformView?)handler.PlatformView)?.Focus(request);
		}

		/// <summary>
		/// Maps the abstract <see cref="IView.InputTransparent"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapInputTransparent(IViewHandler handler, IView view)
		{
#if ANDROID
			handler.UpdateValue(nameof(IViewHandler.ContainerView));

			if (handler.ContainerView is WrapperView wrapper)
				wrapper.InputTransparent = view.InputTransparent;
#else

#if IOS || MACCATALYST || WINDOWS
			// Containers may be hit testable, so we need to
			// propagate the view's values to its container view.
			MapInputTransparentToContainer(handler, view);
#endif

			((PlatformView?)handler.PlatformView)?.UpdateInputTransparent(handler, view);
#endif
		}

#if IOS || MACCATALYST || WINDOWS
		static void MapInputTransparentToContainer(IViewHandler handler, IView view)
		{
#if WINDOWS
			// LayoutPanel has a specialized mapper that makes the panel transparent to input without
			// disabling its child tree. Other handlers disable their platform view and its subtree, so
			// propagating the same value to their wrapper preserves their existing behavior.
			if (handler is ILayoutHandler)
				return;
#endif

			if (handler.ContainerView is WrapperView wrapper)
				wrapper.UpdateInputTransparent(handler, view);
		}
#endif

		/// <summary>
		/// Maps the abstract <see cref="IView.Unfocus"/> method to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		/// <param name="args">The arguments passed associated to this event.</param>
		public static void MapUnfocus(IViewHandler handler, IView view, object? args)
		{
#if ANDROID
			RememberForFocusTracking(handler);
#endif
			((PlatformView?)handler.PlatformView)?.Unfocus(view);
		}

		/// <summary>Maps a context-flyout presentation request to the platform implementation.</summary>
		/// <param name="handler">The target view's handler.</param>
		/// <param name="view">The target view.</param>
		/// <param name="args">The command arguments.</param>
		/// <exception cref="PlatformNotSupportedException">The platform or OS version is not supported.</exception>
		/// <exception cref="InvalidOperationException">The target or its attached menu is not ready for presentation.</exception>
		public static void MapShowContextFlyout(IViewHandler handler, IView view, object? args)
		{
#if ANDROID
			MauiContextMenu.Show(handler, view);
#elif WINDOWS
			ShowContextFlyoutWindows(handler, view);
#else
#if IOS || MACCATALYST
			if (OperatingSystem.IsIOSVersionAtLeast(15) ||
				OperatingSystem.IsMacCatalystVersionAtLeast(15))
			{
				MauiContextFlyoutPopover.Show(handler, view);
				return;
			}
#endif
			throw new PlatformNotSupportedException("Programmatic context flyouts require Android, Windows, iOS 15 or later, or Mac Catalyst 15 or later.");
#endif
		}

		/// <summary>
		/// Maps the abstract <see cref="IToolTipElement.ToolTip"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="view">The associated <see cref="IView"/> instance.</param>
		public static void MapToolTip(IViewHandler handler, IView view)
		{
#if PLATFORM
			if (view is IToolTipElement tooltipContainer)
			{
				if (handler.IsConnectingHandler() && tooltipContainer.ToolTip is null)
				{
					return;
				}

				handler.ToPlatform().UpdateToolTip(tooltipContainer.ToolTip);
			}
#endif
		}

		/// <summary>
		/// Provides a string representation of the current object for debugging purposes.
		/// </summary>
		/// <remarks>
		/// This method is used by the <see cref="DebuggerDisplayAttribute"/> to display
		/// a concise and informative string representation of the <see cref="ViewHandler"/> instance
		/// during debugging sessions.
		/// </remarks>
		/// <returns>A string containing the type name and key properties of the object.</returns>
		private protected virtual string GetDebuggerDisplay()
		{
			var debugText = DebuggerDisplayHelpers.GetDebugText(nameof(VirtualView), VirtualView, nameof(PlatformView), PlatformView);
			return $"{GetType().FullName}: {debugText}";
		}
	}
}
