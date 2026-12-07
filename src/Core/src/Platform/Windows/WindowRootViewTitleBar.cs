using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Microsoft.Maui.Platform;

/// <summary>
/// Applies <see cref="WindowRootView"/> title bar values to the default title bar templates
/// without binding to reflected property paths.
/// </summary>
internal sealed partial class WindowRootViewTitleBar : DependencyObject
{
	public static readonly DependencyProperty TitleBarProperty =
		DependencyProperty.RegisterAttached("TitleBar", typeof(object), typeof(WindowRootViewTitleBar), new PropertyMetadata(null, OnTitleBarChanged));

	public static readonly DependencyProperty TitleBarContainerProperty =
		DependencyProperty.RegisterAttached("TitleBarContainer", typeof(object), typeof(WindowRootViewTitleBar), new PropertyMetadata(null, OnTitleBarContainerChanged));

	static readonly DependencyProperty[] s_titleBarProperties =
	[
		WindowRootView.TitleProperty,
		WindowRootView.WindowTitleForegroundProperty,
		WindowRootView.WindowTitleMarginProperty,
		WindowRootView.WindowTitleIconVisibilityProperty,
	];

	static readonly DependencyProperty[] s_titleBarContainerProperties =
	[
		WindowRootView.WindowTitleBarContentControlVisibilityProperty,
		WindowRootView.WindowTitleBarContentControlMinHeightProperty,
	];

	static readonly ConditionalWeakTable<FrameworkElement, Observer> s_observers = new();

	public static WindowRootView? GetTitleBar(DependencyObject target) => target.GetValue(TitleBarProperty) as WindowRootView;

	public static void SetTitleBar(DependencyObject target, WindowRootView? value) => target.SetValue(TitleBarProperty, value);

	public static WindowRootView? GetTitleBarContainer(DependencyObject target) => target.GetValue(TitleBarContainerProperty) as WindowRootView;

	public static void SetTitleBarContainer(DependencyObject target, WindowRootView? value) => target.SetValue(TitleBarContainerProperty, value);

	static void OnTitleBarChanged(DependencyObject target, DependencyPropertyChangedEventArgs args) =>
		GetObserver((FrameworkElement)target).Update(args.NewValue as WindowRootView, s_titleBarProperties, ApplyTitleBar);

	static void OnTitleBarContainerChanged(DependencyObject target, DependencyPropertyChangedEventArgs args) =>
		GetObserver((FrameworkElement)target).Update(args.NewValue as WindowRootView, s_titleBarContainerProperties, ApplyTitleBarContainer);

	static Observer GetObserver(FrameworkElement target) =>
		s_observers.GetValue(target, static element => new Observer(element));

	static void ApplyTitleBar(FrameworkElement target, WindowRootView? rootView)
	{
		if (target is not Panel panel)
			return;

		if (rootView is null)
			panel.ClearValue(FrameworkElement.MarginProperty);
		else
			panel.Margin = rootView.WindowTitleMargin;

		var childCount = VisualTreeHelper.GetChildrenCount(panel);
		for (var i = 0; i < childCount; i++)
		{
			var child = VisualTreeHelper.GetChild(panel, i);
			if (child is Microsoft.UI.Xaml.Controls.Image { Name: "AppFontIcon" } icon)
			{
				if (rootView is null)
					icon.ClearValue(UIElement.VisibilityProperty);
				else
					icon.Visibility = rootView.WindowTitleIconVisibility;
			}
			else if (child is TextBlock { Name: "AppTitle" } title)
			{
				if (rootView is null)
				{
					title.ClearValue(TextBlock.TextProperty);
					title.ClearValue(TextBlock.ForegroundProperty);
				}
				else
				{
					title.Text = rootView.WindowTitle;

					if (rootView.WindowTitleForeground is { } foreground)
						title.Foreground = foreground;
					else
						title.ClearValue(TextBlock.ForegroundProperty);
				}
			}
		}
	}

	static void ApplyTitleBarContainer(FrameworkElement target, WindowRootView? rootView)
	{
		if (rootView is null)
		{
			target.ClearValue(UIElement.VisibilityProperty);
			target.ClearValue(FrameworkElement.MinHeightProperty);
		}
		else
		{
			target.Visibility = rootView.WindowTitleBarContentControlVisibility;
			target.MinHeight = rootView.WindowTitleBarContentControlMinHeight;
		}
	}

	sealed class Observer
	{
		readonly FrameworkElement _target;
		readonly List<(DependencyProperty Property, long Token)> _callbacks = new();
		WindowRootView? _rootView;
		WindowRootView? _subscribedRootView;
		DependencyProperty[] _properties = [];
		System.Action<FrameworkElement, WindowRootView?>? _apply;

		public Observer(FrameworkElement target)
		{
			_target = target;
			target.Loaded += OnLoaded;
			target.Unloaded += OnUnloaded;
		}

		public void Update(WindowRootView? rootView, DependencyProperty[] properties, System.Action<FrameworkElement, WindowRootView?> apply)
		{
			Unsubscribe();
			_rootView = rootView;
			_properties = properties;
			_apply = apply;

			if (_target.IsLoaded)
				Subscribe();

			Apply();
		}

		void OnLoaded(object sender, RoutedEventArgs args)
		{
			Subscribe();
			Apply();
		}

		void OnUnloaded(object sender, RoutedEventArgs args) => Unsubscribe();

		void Subscribe()
		{
			if (_subscribedRootView is not null || _rootView is null)
				return;

			_subscribedRootView = _rootView;
			foreach (var property in _properties)
				_callbacks.Add((property, _rootView.RegisterPropertyChangedCallback(property, OnRootViewPropertyChanged)));
		}

		void Unsubscribe()
		{
			if (_subscribedRootView is null)
				return;

			foreach (var (property, token) in _callbacks)
				_subscribedRootView.UnregisterPropertyChangedCallback(property, token);

			_callbacks.Clear();
			_subscribedRootView = null;
		}

		void OnRootViewPropertyChanged(DependencyObject sender, DependencyProperty property) => Apply();

		void Apply() => _apply?.Invoke(_target, _rootView);
	}
}
