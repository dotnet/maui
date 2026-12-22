#nullable disable
using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;

using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents a container that provides pull-to-refresh functionality for scrollable content.
	/// </summary>
	[ContentProperty(nameof(Content))]
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	[ElementHandler(typeof(RefreshViewHandler))]
	public partial class RefreshView : ContentView, IElementConfiguration<RefreshView>, IRefreshView, ICommandElement
	{
		readonly Lazy<PlatformConfigurationRegistry<RefreshView>> _platformConfigurationRegistry;
		public event EventHandler Refreshing;

		/// <summary>
		/// Initializes a new instance of the <see cref="RefreshView"/> class.
		/// </summary>
		public RefreshView()
		{
			IsClippedToBounds = true;
#pragma warning disable CS0618 // Type or member is obsolete
			VerticalOptions = HorizontalOptions = LayoutOptions.FillAndExpand;
#pragma warning restore CS0618 // Type or member is obsolete

			_platformConfigurationRegistry = new Lazy<PlatformConfigurationRegistry<RefreshView>>(() => new PlatformConfigurationRegistry<RefreshView>(this));
		}

		/// <summary>Bindable property for <see cref="IsRefreshing"/>.</summary>
		[BindableProperty<bool>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty IsRefreshingProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsRefreshing), typeof(RefreshView), false, BindingMode.TwoWay, coerceValue: OnIsRefreshingPropertyCoerced, propertyChanged: OnIsRefreshingPropertyChanged);

		static void OnIsRefreshingPropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			bool value = newValue;

			if (!value)
				return;

			var refreshView = (RefreshView)bindable;
			refreshView.Refreshing?.Invoke(bindable, EventArgs.Empty);
			refreshView.Command?.Execute(refreshView.CommandParameter);
		}

		static bool OnIsRefreshingPropertyCoerced(BindableObject bindable, bool value)
		{
			RefreshView view = (RefreshView)bindable;
			bool newValue = value;

			// IsRefreshing can always be toggled to false
			if (!newValue)
				return value;

			if (!view.IsEnabled || !view.IsRefreshEnabled)
				return false;

			if (view.Command == null)
				return value;

			return value;
		}

		/// <summary>
		/// Gets or sets a value indicating whether the view is currently refreshing.
		/// </summary>
		public bool IsRefreshing
		{
			get { return GetValue((BindableProperty<bool>)IsRefreshingProperty); }
			set { SetValue((BindableProperty<bool>)IsRefreshingProperty, value); }
		}

		/// <summary>Bindable property for <see cref="Command"/>.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty CommandProperty =
			BindableProperty<ICommand>.CreateCompatible(nameof(Command), typeof(RefreshView),
			propertyChanging: CommandElement.OnCommandChanging,
			propertyChanged: CommandElement.OnCommandChanged);


		/// <summary>
		/// Gets or sets the command to execute when a refresh is triggered.
		/// </summary>
		public ICommand Command
		{
			get { return GetValue((BindableProperty<ICommand>)CommandProperty); }
			set { SetValue((BindableProperty<ICommand>)CommandProperty, value); }
		}

		/// <summary>Bindable property for <see cref="CommandParameter"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty CommandParameterProperty =
			BindableProperty<object>.CreateCompatible(nameof(CommandParameter), typeof(RefreshView),
				null,
				propertyChanged: CommandElement.OnCommandParameterChanged);

		/// <summary>
		/// Gets or sets the parameter to pass to the refresh command.
		/// </summary>
		public object CommandParameter
		{
			get { return GetValue(CommandParameterProperty); }
			set { SetValue(CommandParameterProperty, value); }
		}

		/// <summary>Bindable property for <see cref="RefreshColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty RefreshColorProperty =
			BindableProperty<Color>.CreateCompatible(nameof(RefreshColor), typeof(RefreshView), null);

		/// <summary>
		/// Gets or sets the color of the refresh indicator.
		/// </summary>
		public Color RefreshColor
		{
			get { return GetValue((BindableProperty<Color>)RefreshColorProperty); }
			set { SetValue((BindableProperty<Color>)RefreshColorProperty, value); }
		}

		/// <summary>Bindable property for <see cref="IsRefreshEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsRefreshEnabledProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsRefreshEnabled), typeof(RefreshView), true,
				propertyChanged: OnIsRefreshEnabledPropertyChanged, coerceValue: CoerceIsRefreshEnabledProperty);

		bool _isRefreshEnabledExplicit = (bool)IsRefreshEnabledProperty.DefaultValue;

		static bool CoerceIsRefreshEnabledProperty(BindableObject bindable, bool value)
		{
			if (bindable is RefreshView refreshView)
			{
				refreshView._isRefreshEnabledExplicit = value;
				return refreshView._isRefreshEnabledExplicit && CommandElement.GetCanExecute(refreshView, CommandProperty);
			}

			return false;
		}

		static void OnIsRefreshEnabledPropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			var refreshView = (RefreshView)bindable;
			if (refreshView == null)
				return;

			// If IsRefreshEnabled becomes false and we're refreshing, stop the refresh
			if (!newValue && refreshView.IsRefreshing)
				refreshView.IsRefreshing = false;
		}

		/// <summary>
		/// Gets or sets a value indicating whether the pull-to-refresh gesture is enabled.
		/// When false, the refresh gesture is disabled but child controls remain interactive.
		/// </summary>
		public bool IsRefreshEnabled
		{
			get { return GetValue((BindableProperty<bool>)IsRefreshEnabledProperty); }
			set { SetValue((BindableProperty<bool>)IsRefreshEnabledProperty, value); }
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, RefreshView> On<T>() where T : IConfigPlatform
		{
			return _platformConfigurationRegistry.Value.On<T>();
		}

		bool IRefreshView.IsRefreshEnabled => IsRefreshEnabled;

		ICommand ICommandElement.Command => Command;

		object ICommandElement.CommandParameter => CommandParameter;

		protected override bool IsEnabledCore => base.IsEnabledCore;

		void ICommandElement.CanExecuteChanged(object sender, EventArgs e)
		{
			if (IsRefreshing)
				return;

			this.RefreshPropertyValue(IsRefreshEnabledProperty, _isRefreshEnabledExplicit);
		}

		protected override void OnPropertyChanged([CallerMemberName] string propertyName = null)
		{
			base.OnPropertyChanged(propertyName);

			// When IsEnabled becomes false, stop any active refresh
			if (IsEnabledProperty.PropertyName == propertyName && !IsEnabled)
			{
				if (IsRefreshing)
					IsRefreshing = false;
			}
		}

		Paint IRefreshView.RefreshColor => RefreshColor?.AsPaint();

		IView IRefreshView.Content => base.Content;

		bool IRefreshView.IsRefreshing
		{
			get => IsRefreshing;
			set { SetValue(IsRefreshingProperty, BooleanBoxes.Box(value), SetterSpecificity.FromHandler); }
		}

		private protected override string GetDebuggerDisplay()
		{
			var debugText = DebuggerDisplayHelpers.GetDebugText(nameof(Command), Command, nameof(IsRefreshing), IsRefreshing, false);
			return $"{base.GetDebuggerDisplay()}, {debugText}";
		}

		WeakCommandSubscription ICommandElement.CleanupTracker
		{
			get;
			set;
		}
	}
}
