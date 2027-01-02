#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using WRect = global::Windows.Foundation.Rect;
using WSize = global::Windows.Foundation.Size;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Hosts a custom pull-to-refresh indicator as the content of the <see cref="RefreshVisualizer"/> of a <see cref="RefreshContainer"/>.
	/// </summary>
	/// <remarks>
	/// Only created when a custom indicator is requested. RefreshContainer keeps its visualizer instance, gesture, threshold
	/// and positioning; only the visualizer's content is swapped and restored. The visualizer rotates, scales and fades
	/// its content, which suits a spinner but not arbitrary indicators, so this host cancels the rotation and scale on its
	/// inner panel and resets the opacity on every state change. The vertical movement while pulling is kept.
	/// </remarks>
	internal sealed partial class MauiRefreshIndicatorHost : MauiPanel, ICrossPlatformLayout
	{
		static readonly ConditionalWeakTable<RefreshContainer, MauiRefreshIndicatorHost> Hosts = new();

		readonly WeakReference<RefreshContainer> _container;
		readonly IndicatorPanel _panel;
		WeakReference<IView>? _indicator;
		UIElement? _indicatorElement;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Callers pass a callback that only holds a weak reference to the virtual view.")]
		Action<double, bool, bool>? _onChanged;
		WeakReference<RefreshVisualizer>? _visualizer;
		UIElement? _originalContent;
		Binding? _originalContentBinding;
		long _visualizerCallbackToken;
		long _pullDirectionCallbackToken;
		long? _orientationCallbackToken;
		bool _observingVisualizer;
		bool _observingPullDirection;
		bool _counterAnimationsStarted;
		bool _hasOriginalLocalContent;
		bool _restoreDefaultContent;

		MauiRefreshIndicatorHost(RefreshContainer container)
		{
			_container = new WeakReference<RefreshContainer>(container);
			IsHitTestVisible = false;
			_panel = new IndicatorPanel { CrossPlatformLayout = this };
			CachedChildren.Add(_panel);
			Loaded += OnLoaded;
			GettingFocus += OnGettingFocus;
		}

		internal IView? Indicator => _indicator is not null && _indicator.TryGetTarget(out var indicator) ? indicator : null;

		internal FrameworkElement? IndicatorPlatformView => _indicatorElement as FrameworkElement;

		internal RefreshVisualizer? Visualizer => _visualizer is not null && _visualizer.TryGetTarget(out var visualizer) ? visualizer : null;

		internal static MauiRefreshIndicatorHost? GetHost(RefreshContainer container) =>
			Hosts.TryGetValue(container, out var host) ? host : null;

		/// <summary>
		/// Returns the host for <paramref name="container"/>, creating it if needed. Record the host before calling
		/// <see cref="Attach"/>, because creating the indicator's platform view can run template code that removes the
		/// indicator again.
		/// </summary>
		internal static MauiRefreshIndicatorHost GetOrCreate(RefreshContainer container)
		{
			if (!Hosts.TryGetValue(container, out var host))
			{
				host = new MauiRefreshIndicatorHost(container);
				Hosts.AddOrUpdate(container, host);
			}

			return host;
		}

		/// <summary>
		/// Shows <paramref name="indicator"/> instead of the native refresh visualizer content.
		/// </summary>
		/// <param name="indicator">The cross-platform view to show.</param>
		/// <param name="mauiContext">The context used to create the indicator's platform view.</param>
		/// <param name="onChanged">
		/// Receives the coarse pull progress, whether the control is refreshing and whether the indicator is active.
		/// It is stored by a native view, so it must not hold a strong reference to the virtual view.
		/// It is not called during this method; call <see cref="ReportCurrentState"/> afterwards.
		/// </param>
		internal void Attach(IView indicator, IMauiContext mauiContext, Action<double, bool, bool> onChanged)
		{
			if (_container.TryGetTarget(out var container))
				Hosts.AddOrUpdate(container, this);

			_onChanged = onChanged;

			if (!ReferenceEquals(Indicator, indicator))
			{
				RemoveIndicatorView();
				_indicator = new WeakReference<IView>(indicator);
				// ToPlatform returns the handler's container view when the root needs a wrapper (for example for a shadow).
				var platformView = indicator.ToPlatform(mauiContext);

				// Creating the platform view runs template code, which can detach or replace this indicator.
				if (!ReferenceEquals(Indicator, indicator))
					return;

				if (platformView.Parent is IndicatorPanel previousPanel)
					previousPanel.CachedChildren.Remove(platformView);
				_indicatorElement = platformView;
				_panel.CachedChildren.Add(platformView);
				_panel.InvalidateMeasure();
			}

			RemoveFromTabNavigation();
			ConnectVisualizer(report: false);
		}

		/// <summary>
		/// Restores the native visualizer content if <paramref name="indicator"/> is still the custom indicator, so a
		/// virtual view leaving a reused handler doesn't remove the indicator of the view that replaced it.
		/// </summary>
		internal void Detach(IView indicator)
		{
			if (!ReferenceEquals(Indicator, indicator))
				return;

			_container.TryGetTarget(out var container);
			StopObservingVisualizer(container);
			StopObservingPullDirection(container);

			DisconnectVisualizer();
			RemoveIndicatorView();
			_indicator = null;
			_onChanged = null;

			if (container is not null && Hosts.TryGetValue(container, out var current) && ReferenceEquals(current, this))
				Hosts.Remove(container);
		}

		/// <summary>Reports the current pull state to the callback passed to <see cref="Attach"/>.</summary>
		internal void ReportCurrentState()
		{
			if (Indicator is not null && Visualizer is RefreshVisualizer visualizer)
				Report(visualizer.State);
		}

		void RemoveIndicatorView()
		{
			// The panel only ever holds the current indicator.
			_panel.CachedChildren.Clear();
			_indicatorElement = null;
		}

		void ConnectVisualizer(bool report)
		{
			if (!_container.TryGetTarget(out var container))
				return;

			// The visualizer can be created by the native template or replaced by the app at any time.
			if (!_observingVisualizer)
			{
				_observingVisualizer = true;
				_visualizerCallbackToken = container.RegisterPropertyChangedCallback(RefreshContainer.VisualizerProperty, OnVisualizerChanged);
			}

			if (container.Visualizer is not RefreshVisualizer visualizer)
			{
				DisconnectVisualizer();
				if (report && container.Visualizer is null)
					Report(RefreshVisualizerState.Idle);
				return;
			}

			StartObservingPullDirection(container);

			if (!ReferenceEquals(Visualizer, visualizer))
			{
				var indicator = Indicator;
				DisconnectVisualizer();
				// Restoring the old Content can synchronously detach us or connect another visualizer.
				if (indicator is null || !ReferenceEquals(Indicator, indicator) ||
					_visualizer is not null || !ReferenceEquals(container.Visualizer, visualizer))
					return;

				var connection = new WeakReference<RefreshVisualizer>(visualizer);
				_visualizer = connection;
				_originalContentBinding = visualizer.GetBindingExpression(RefreshVisualizer.ContentProperty)?.ParentBinding;
				if (_originalContentBinding is null)
				{
					_hasOriginalLocalContent = visualizer.ReadLocalValue(RefreshVisualizer.ContentProperty) != DependencyProperty.UnsetValue;
					if (_hasOriginalLocalContent)
						_originalContent = visualizer.Content;
					_restoreDefaultContent = visualizer.Content is null && VisualTreeHelper.GetChildrenCount(visualizer) == 0;
				}
				visualizer.Content = this;
				// A Content callback can synchronously detach the host or connect another visualizer.
				if (!ReferenceEquals(_visualizer, connection))
					return;

				visualizer.RefreshStateChanged += OnRefreshStateChanged;
				// The visualizer resets the content's opacity when its orientation changes, without raising RefreshStateChanged.
				_orientationCallbackToken = visualizer.RegisterPropertyChangedCallback(RefreshVisualizer.OrientationProperty, OnNativeLayoutChanged);
				StartCounterAnimations();
			}

			ResetNativeEffects();
			if (report)
				Report(visualizer.State);
		}

		void DisconnectVisualizer()
		{
			var visualizer = Visualizer;
			var orientationCallbackToken = _orientationCallbackToken;
			var originalBinding = _originalContentBinding;
			var originalContent = _originalContent;
			var hadLocalContent = _hasOriginalLocalContent;
			var restoreDefaultContent = _restoreDefaultContent;

			StopCounterAnimations();
			_visualizer = null;
			_orientationCallbackToken = null;
			_originalContent = null;
			_originalContentBinding = null;
			_hasOriginalLocalContent = false;
			_restoreDefaultContent = false;

			if (visualizer is not null)
			{
				if (orientationCallbackToken is long token)
				{
					visualizer.RefreshStateChanged -= OnRefreshStateChanged;
					visualizer.UnregisterPropertyChangedCallback(RefreshVisualizer.OrientationProperty, token);
				}
				if (ReferenceEquals(visualizer.Content, this))
				{
					if (originalBinding is not null)
						visualizer.SetBinding(RefreshVisualizer.ContentProperty, originalBinding);
					else
					{
						if (hadLocalContent)
							visualizer.Content = originalContent;
						else
							visualizer.ClearValue(RefreshVisualizer.ContentProperty);

						if (restoreDefaultContent && visualizer.Content is null && CreateDefaultContent(visualizer) is SymbolIcon icon)
							visualizer.Content = icon;
					}
				}
			}
		}

		// A visualizer whose template was applied without content creates a default icon and stores it in Content. When
		// the custom indicator was set before the template was applied, recreate that icon so the opted-out visualizer
		// matches one that never had a custom indicator. Otherwise restore null and let the template create it.
		static SymbolIcon? CreateDefaultContent(RefreshVisualizer visualizer)
		{
			if (VisualTreeHelper.GetChildrenCount(visualizer) == 0)
				return null;

			// Matches DEFAULT_INDICATOR_SIZE in WinUI's RefreshVisualizer.
			const double DefaultIndicatorSize = 30;
			return new SymbolIcon(Symbol.Refresh) { Width = DefaultIndicatorSize, Height = DefaultIndicatorSize };
		}

		void OnVisualizerChanged(DependencyObject sender, DependencyProperty dp)
		{
			if (_observingVisualizer && Indicator is not null)
				ConnectVisualizer(report: true);
		}

		// RefreshContainer passes its pull direction to the visualizer, which then resets the content's opacity without
		// raising RefreshStateChanged.
		void StartObservingPullDirection(RefreshContainer container)
		{
			if (_observingPullDirection)
				return;

			_observingPullDirection = true;
			_pullDirectionCallbackToken = container.RegisterPropertyChangedCallback(RefreshContainer.PullDirectionProperty, OnNativeLayoutChanged);
		}

		void StopObservingPullDirection(RefreshContainer? container)
		{
			if (!_observingPullDirection)
				return;

			_observingPullDirection = false;
			container?.UnregisterPropertyChangedCallback(RefreshContainer.PullDirectionProperty, _pullDirectionCallbackToken);
		}

		void OnNativeLayoutChanged(DependencyObject sender, DependencyProperty dp)
		{
			ResetNativeEffects();
			// The order of property changed callbacks isn't documented, so reset again once the native control has handled it.
			DispatcherQueue?.TryEnqueue(() =>
			{
				if (Visualizer is not null)
					ResetNativeEffects();
			});
		}

		// The visualizer also resets the content's opacity when its template is applied, which happens before the
		// content is loaded.
		void OnLoaded(object sender, RoutedEventArgs e)
		{
			if (Visualizer is not null)
				ResetNativeEffects();
			RemoveFromTabNavigation();
		}

		// The indicator is decorative, so keep any focusable template content out of keyboard navigation.
		void RemoveFromTabNavigation()
		{
			if (_indicatorElement is UIElement element)
				RemoveFromTabNavigation(element);
		}

		// Template content can add focusable controls at any time, so also move keyboard focus that would enter the
		// indicator on to the next element outside it.
		void OnGettingFocus(UIElement sender, GettingFocusEventArgs args)
		{
			if (args.Cancel || args.NewFocusedElement is not DependencyObject target || !IsInIndicator(target))
				return;

			RemoveFromTabNavigation();

			// FindNextElementOptions cannot be used with tab navigation, so search without them and only accept a result
			// outside the indicator in this XamlRoot.
			if (args.Direction is FocusNavigationDirection.Next or FocusNavigationDirection.Previous)
			{
				var next = FocusManager.FindNextElement(args.Direction);
				if (next is UIElement element && ReferenceEquals(element.XamlRoot, XamlRoot) && !IsInIndicator(element) && args.TrySetNewFocusedElement(element))
					return;
			}

			args.TryCancel();
		}

		bool IsInIndicator(DependencyObject element)
		{
			for (var current = element; current is not null; current = VisualTreeHelper.GetParent(current))
			{
				if (ReferenceEquals(current, this))
					return true;
			}

			return false;
		}

		static void RemoveFromTabNavigation(DependencyObject element)
		{
			if (element is Control control)
				control.IsTabStop = false;

			var count = VisualTreeHelper.GetChildrenCount(element);
			for (var i = 0; i < count; i++)
				RemoveFromTabNavigation(VisualTreeHelper.GetChild(element, i));
		}

		void StopObservingVisualizer(RefreshContainer? container)
		{
			if (!_observingVisualizer)
				return;

			_observingVisualizer = false;
			container?.UnregisterPropertyChangedCallback(RefreshContainer.VisualizerProperty, _visualizerCallbackToken);
		}

		// The visualizer rotates and scales its content around the content's center point. Applying the inverse to the
		// inner panel, around the same point, leaves the indicator upright and at its own size.
		void StartCounterAnimations()
		{
			if (_counterAnimationsStarted)
				return;

			_counterAnimationsStarted = true;
			var hostVisual = ElementCompositionPreview.GetElementVisual(this);
			var panelVisual = ElementCompositionPreview.GetElementVisual(_panel);
			var compositor = hostVisual.Compositor;

			var center = compositor.CreateExpressionAnimation("host.CenterPoint");
			center.SetReferenceParameter("host", hostVisual);
			panelVisual.StartAnimation("CenterPoint", center);

			var rotation = compositor.CreateExpressionAnimation("-host.RotationAngle");
			rotation.SetReferenceParameter("host", hostVisual);
			panelVisual.StartAnimation("RotationAngle", rotation);

			var scale = compositor.CreateExpressionAnimation("Vector3(1 / host.Scale.X, 1 / host.Scale.Y, 1)");
			scale.SetReferenceParameter("host", hostVisual);
			panelVisual.StartAnimation("Scale", scale);
		}

		void StopCounterAnimations()
		{
			if (!_counterAnimationsStarted)
				return;

			_counterAnimationsStarted = false;
			var panelVisual = ElementCompositionPreview.GetElementVisual(_panel);
			panelVisual.StopAnimation("CenterPoint");
			panelVisual.StopAnimation("RotationAngle");
			panelVisual.StopAnimation("Scale");
		}

		// The visualizer sets the opacity of its content directly whenever it updates the content: before raising
		// RefreshStateChanged, when the content or pull direction changes and when its template is applied. Reset it at
		// each of those points so the indicator controls its own appearance.
		void ResetNativeEffects() =>
			ElementCompositionPreview.GetElementVisual(this).Opacity = 1f;

		void OnRefreshStateChanged(RefreshVisualizer sender, RefreshStateChangedEventArgs args)
		{
			ResetNativeEffects();
			RemoveFromTabNavigation();
			Report(args.NewState);
		}

		void Report(RefreshVisualizerState state)
		{
			// RefreshVisualizer only exposes its state; the interaction ratio is internal, so progress is coarse.
			var (progress, refreshing, active) = state switch
			{
				RefreshVisualizerState.Interacting => (0.5, false, true),
				RefreshVisualizerState.Pending => (1d, false, true),
				RefreshVisualizerState.Refreshing => (1d, true, true),
				RefreshVisualizerState.Peeking => (0d, false, true),
				_ => (0d, false, false),
			};

			_onChanged?.Invoke(progress, refreshing, active);
		}

		Size ICrossPlatformLayout.CrossPlatformMeasure(double widthConstraint, double heightConstraint) =>
			Indicator?.Measure(widthConstraint, heightConstraint) ?? Size.Zero;

		Size ICrossPlatformLayout.CrossPlatformArrange(Rect bounds)
		{
			if (Indicator is IView indicator)
			{
				var size = indicator.DesiredSize;
				var x = bounds.X + (bounds.Width - size.Width) / 2;
				var y = bounds.Y + (bounds.Height - size.Height) / 2;
				indicator.Arrange(new Rect(x, y, size.Width, size.Height));
			}

			return bounds.Size;
		}

		protected override WSize MeasureOverride(WSize availableSize)
		{
			_panel.Measure(availableSize);
			return _panel.DesiredSize;
		}

		protected override WSize ArrangeOverride(WSize finalSize)
		{
			_panel.Arrange(new WRect(0, 0, finalSize.Width, finalSize.Height));
			return finalSize;
		}

		protected override AutomationPeer OnCreateAutomationPeer() => new DecorativeAutomationPeer(this);

		sealed partial class IndicatorPanel : MauiPanel
		{
			protected override AutomationPeer OnCreateAutomationPeer() => new DecorativeAutomationPeer(this);
		}

		// The indicator is decorative, so hide it and its descendants from UI Automation.
		sealed partial class DecorativeAutomationPeer : FrameworkElementAutomationPeer
		{
			public DecorativeAutomationPeer(FrameworkElement owner) : base(owner)
			{
			}

			protected override IList<AutomationPeer> GetChildrenCore() => Array.Empty<AutomationPeer>();

			protected override bool IsControlElementCore() => false;

			protected override bool IsContentElementCore() => false;
		}
	}
}
