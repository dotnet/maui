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

	static void ApplyTitleBar(FrameworkElement target, WindowRootView? rootView, DependencyProperty? property)
	{
		if (target is not Panel panel)
			return;

		if (property is null || property == WindowRootView.WindowTitleMarginProperty)
		{
			if (rootView is null)
				TemplatePropertyValues.Clear(panel, FrameworkElement.MarginProperty);
			else
				TemplatePropertyValues.Set(panel, FrameworkElement.MarginProperty, rootView.WindowTitleMargin);

			if (property is not null)
				return;
		}

		var childCount = VisualTreeHelper.GetChildrenCount(panel);
		for (var i = 0; i < childCount; i++)
		{
			var child = VisualTreeHelper.GetChild(panel, i);
			if (child is Microsoft.UI.Xaml.Controls.Image { Name: "AppFontIcon" } icon)
			{
				if (property is not null && property != WindowRootView.WindowTitleIconVisibilityProperty)
					continue;

				TemplatePropertyValues.Set(icon, UIElement.VisibilityProperty,
					rootView?.WindowTitleIconVisibility ?? UI.Xaml.Visibility.Collapsed,
					initialValue: UI.Xaml.Visibility.Collapsed);
			}
			else if (child is TextBlock { Name: "AppTitle" } title)
			{
				if (property is null || property == WindowRootView.TitleProperty)
				{
					if (rootView is null)
						TemplatePropertyValues.Clear(title, TextBlock.TextProperty);
					else
						TemplatePropertyValues.SetText(title, rootView.WindowTitle);
				}

				if (property is null || property == WindowRootView.WindowTitleForegroundProperty)
				{
					if (rootView?.WindowTitleForeground is { } foreground)
						TemplatePropertyValues.Set(title, TextBlock.ForegroundProperty, foreground);
					else
						TemplatePropertyValues.Clear(title, TextBlock.ForegroundProperty);
				}
			}
		}
	}

	static void ApplyTitleBarContainer(FrameworkElement target, WindowRootView? rootView, DependencyProperty? property)
	{
		if (property is null || property == WindowRootView.WindowTitleBarContentControlVisibilityProperty)
		{
			if (rootView is null)
				TemplatePropertyValues.Clear(target, UIElement.VisibilityProperty);
			else
				TemplatePropertyValues.Set(target, UIElement.VisibilityProperty, rootView.WindowTitleBarContentControlVisibility);
		}

		if (property is null || property == WindowRootView.WindowTitleBarContentControlMinHeightProperty)
		{
			if (rootView is null)
				TemplatePropertyValues.Clear(target, FrameworkElement.MinHeightProperty);
			else
				TemplatePropertyValues.Set(target, FrameworkElement.MinHeightProperty, rootView.WindowTitleBarContentControlMinHeight);
		}
	}

	sealed class Observer
	{
		readonly FrameworkElement _target;
		readonly List<(DependencyProperty Property, long Token)> _callbacks = new();
		WindowRootView? _rootView;
		WindowRootView? _subscribedRootView;
		DependencyProperty[] _properties = [];
		System.Action<FrameworkElement, WindowRootView?, DependencyProperty?>? _apply;

		public Observer(FrameworkElement target)
		{
			_target = target;
			target.Loaded += OnLoaded;
			target.Unloaded += OnUnloaded;
		}

		public void Update(WindowRootView? rootView, DependencyProperty[] properties, System.Action<FrameworkElement, WindowRootView?, DependencyProperty?> apply)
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

		void OnUnloaded(object sender, RoutedEventArgs args)
		{
			if (!_target.IsLoaded)
				Unsubscribe();
		}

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

		void OnRootViewPropertyChanged(DependencyObject sender, DependencyProperty property)
		{
			if (ReferenceEquals(sender, _subscribedRootView))
				Apply(property);
		}

		void Apply(DependencyProperty? property = null) => _apply?.Invoke(_target, _rootView, property);
	}
}
