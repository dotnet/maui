#nullable enable
using System.Diagnostics.CodeAnalysis;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	public partial class RefreshView
	{
		/// <summary>Bindable property for <see cref="IndicatorTemplate"/>.</summary>
		[Experimental(RefreshViewDiagnostics.Experimental)]
		public static readonly BindableProperty IndicatorTemplateProperty =
			BindableProperty.Create(nameof(IndicatorTemplate), typeof(DataTemplate), typeof(RefreshView), null,
				propertyChanged: static (bindable, _, _) => ((RefreshView)bindable).UpdateIndicator());

		/// <summary>
		/// Gets or sets the template used to create a custom pull-to-refresh indicator that replaces the platform spinner.
		/// The default is <see langword="null"/>, which keeps the platform spinner unchanged.
		/// </summary>
		/// <remarks>
		/// The <see cref="BindableObject.BindingContext"/> of the created view is a <see cref="RefreshIndicatorContext"/>
		/// that reports the pull <see cref="RefreshIndicatorContext.State"/> and <see cref="RefreshIndicatorContext.Progress"/>.
		/// Use <c>RelativeSource AncestorType={x:Type RefreshView}</c> to bind to the page's binding context.
		/// A <see cref="DataTemplateSelector"/> is evaluated once, when the indicator is created.
		/// The indicator is decorative: it does not receive input and is hidden from accessibility services.
		/// <see cref="RefreshColor"/> does not apply to custom indicators.
		/// Supported on Android, iOS and Mac Catalyst. On other platforms, including Windows, the template is still created but never displayed, and the platform indicator is shown.
		/// On iOS and Mac Catalyst, <see cref="RefreshIndicatorState.Armed"/> is not reported, and <see cref="RefreshIndicatorContext.Progress"/> is estimated from the pull distance because the platform does not expose its refresh threshold or when it will start refreshing.
		/// </remarks>
		[Experimental(RefreshViewDiagnostics.Experimental)]
		public DataTemplate? IndicatorTemplate
		{
			get => (DataTemplate?)GetValue(IndicatorTemplateProperty);
			set => SetValue(IndicatorTemplateProperty, value);
		}

#pragma warning disable MAUIREFRESH0001
		RefreshIndicatorContext? _indicatorContext;
		View? _indicatorView;

		internal View? IndicatorView => _indicatorView;

		internal RefreshIndicatorContext? IndicatorContext => _indicatorContext;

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
			ConnectPlatformIndicator();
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
				ConnectPlatformIndicator();
		}

		internal void OnPlatformIndicatorChanged(double rawProgress, bool isRefreshing, bool isActive, bool supportsArmed) =>
			_indicatorContext?.Update(rawProgress, isRefreshing, isActive, supportsArmed);
#pragma warning restore MAUIREFRESH0001

		partial void ConnectPlatformIndicator();

		partial void DisconnectPlatformIndicator();
	}
}
