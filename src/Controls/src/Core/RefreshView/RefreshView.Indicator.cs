#nullable enable
using System.Diagnostics.CodeAnalysis;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	public partial class RefreshView
	{
		/// <summary>Bindable property for <see cref="IndicatorTemplate"/>.</summary>
		[Experimental(RefreshViewDiagnostics.Experimental)]
		[BindableProperty<DataTemplate>]
		public static readonly BindableProperty IndicatorTemplateProperty =
			BindableProperty<DataTemplate?>.CreateCompatible(nameof(IndicatorTemplate), typeof(RefreshView), null,
				propertyChanged: static (bindable, _, _) => ((RefreshView)bindable).UpdateIndicator());

		/// <summary>
		/// Gets or sets the template used to create a custom pull-to-refresh indicator that replaces the platform spinner.
		/// The default is <see langword="null"/>, which uses the platform spinner.
		/// </summary>
		/// <remarks>
		/// The <see cref="BindableObject.BindingContext"/> of the created view is a <see cref="RefreshIndicatorContext"/>
		/// that reports the pull <see cref="RefreshIndicatorContext.State"/> and <see cref="RefreshIndicatorContext.Progress"/>.
		/// Prefer compiled bindings, for example <c>x:DataType="RefreshIndicatorContext"</c> in XAML or
		/// <c>Binding.Create(static (RefreshIndicatorContext c) =&gt; c.State)</c> in code; they are trim- and AOT-safe.
		/// Because this API is experimental, the code generated for compiled bindings reports <c>MAUIREFRESH0001</c>, which
		/// <c>#pragma warning disable</c> does not cover; suppress it in the project file with <c>&lt;NoWarn&gt;$(NoWarn);MAUIREFRESH0001&lt;/NoWarn&gt;</c>.
		/// Use <c>RelativeSource AncestorType={x:Type RefreshView}</c> to bind to the page's binding context.
		/// A <see cref="DataTemplateSelector"/> is evaluated once, when the indicator is created.
		/// The indicator is decorative: it does not receive input and is hidden from accessibility services.
		/// <see cref="RefreshColor"/> does not apply to custom indicators.
		/// Supported on Android, iOS, Mac Catalyst and Windows. On other platforms the template is still created but never displayed.
		/// On iOS and Mac Catalyst, changing the content to another scroll view may replace the native refresh control
		/// even when this property is <see langword="null"/>. For migration and the compatibility switch,
		/// see <c>MauiRefreshView.RefreshControl</c>.
		/// On iOS and Mac Catalyst, <see cref="RefreshIndicatorState.Armed"/> and <see cref="RefreshIndicatorState.Completing"/> are not reported (the state returns to <see cref="RefreshIndicatorState.Idle"/> when refreshing ends), and <see cref="RefreshIndicatorContext.Progress"/> is estimated from the pull distance because the platform does not expose its refresh threshold or when it will start refreshing.
		/// On Windows, <see cref="RefreshIndicatorContext.Progress"/> is coarse because the platform only reports its pull state: it is 0.5 while pulling and 1 once releasing will start a refresh.
		/// <see cref="RefreshIndicatorState.Completing"/> is not reported on Windows, and the indicator moves with the pull but is not rotated, scaled or faded by the platform.
		/// On Windows the indicator is laid out within the platform's refresh area, so larger templates are constrained to it.
		/// </remarks>
		[Experimental(RefreshViewDiagnostics.Experimental)]
		public DataTemplate? IndicatorTemplate
		{
			get => GetValue((BindableProperty<DataTemplate?>)IndicatorTemplateProperty);
			set => SetValue((BindableProperty<DataTemplate?>)IndicatorTemplateProperty, value);
		}

#pragma warning disable MAUIREFRESH0001
		RefreshIndicatorContext? _indicatorContext;
		View? _indicatorView;

		internal View? IndicatorView => _indicatorView;

		internal RefreshIndicatorContext? IndicatorContext => _indicatorContext;

		// Preserve the context's public properties for string-based bindings in indicator templates.
		[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(RefreshIndicatorContext))]
		void UpdateIndicator()
		{
			RemoveIndicator();

			var template = IndicatorTemplate;
			if (template is null)
				return;

			_indicatorContext ??= new RefreshIndicatorContext();
			if (template.CreateContent(_indicatorContext, this) is not View view)
				return;

			view.BindingContext = _indicatorContext;
			_indicatorView = view;
			AddLogicalChild(view);
			ConnectIndicator();
		}

		void RemoveIndicator()
		{
			var view = _indicatorView;
			if (view is null)
				return;

			DisconnectPlatformIndicator();
			_indicatorView = null;
			_indicatorContext?.Reset();
			RemoveLogicalChild(view);
			view.Handler?.DisconnectHandler();
		}

		private protected override void OnHandlerChangingCore(HandlerChangingEventArgs args)
		{
			if (_indicatorView is not null && args.OldHandler is not null)
			{
				DisconnectPlatformIndicator();
				_indicatorView.Handler?.DisconnectHandler();
				_indicatorContext?.Reset();
			}

			base.OnHandlerChangingCore(args);
		}

		private protected override void OnHandlerChangedCore()
		{
			base.OnHandlerChangedCore();

			if (_indicatorView is not null)
				ConnectIndicator();
		}

		void ConnectIndicator()
		{
			var view = _indicatorView;
			ConnectPlatformIndicator();

			// Template code that runs while the indicator's platform view is created can remove the indicator, and handler
			// creation then reconnects the removed view. Disconnect it again unless the app moved it to another parent.
			if (view is not null && !ReferenceEquals(_indicatorView, view) && view.Parent is null)
				view.Handler?.DisconnectHandler();
		}

		/// <inheritdoc/>
		protected override LayoutConstraint ComputeConstraintForView(View view)
		{
			// On every platform the indicator is sized by its platform host rather than by this view's bounds, so it must
			// not inherit fixed constraints. A fixed indicator stops measure invalidation (iOS then keeps its old size).
			// The default path has no indicator, so this never changes the result there.
			if (view is not null && ReferenceEquals(view, _indicatorView))
				return LayoutConstraint.None;

			return base.ComputeConstraintForView(view);
		}

		internal void OnPlatformIndicatorChanged(double rawProgress, bool isRefreshing, bool isActive, bool supportsArmed) =>
			_indicatorContext?.Update(rawProgress, isRefreshing, isActive, supportsArmed);
#pragma warning restore MAUIREFRESH0001

		partial void ConnectPlatformIndicator();

		partial void DisconnectPlatformIndicator();
	}
}
