#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Layouts;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A view that displays a visual indicator representing the position within a collection of items.
	/// </summary>
	/// <remarks>
	/// <see cref="IndicatorView"/> is commonly used with <see cref="CarouselView"/> to display dots or other shapes
	/// indicating the current position and total number of items. The indicators automatically update when
	/// the position changes.
	/// </remarks>
	[ContentProperty(nameof(IndicatorLayout))]
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	[ElementHandler(typeof(IndicatorViewHandler))]
	public partial class IndicatorView : TemplatedView, ITemplatedIndicatorView, IIndicatorViewShapeHint
	{
		const int DefaultPadding = 4;

		/// <summary>Bindable property for <see cref="IndicatorsShape"/>.</summary>
		[BindableProperty<IndicatorShape>]
		public static readonly BindableProperty IndicatorsShapeProperty = BindableProperty<IndicatorShape>.CreateCompatible(nameof(IndicatorsShape), typeof(IndicatorView), Controls.IndicatorShape.Circle);

		/// <summary>Bindable property for <see cref="Position"/>.</summary>
		[BindableProperty<int>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty PositionProperty = BindableProperty<int>.CreateCompatible(nameof(Position), typeof(IndicatorView), default(int), BindingMode.TwoWay);

		/// <summary>Bindable property for <see cref="Count"/>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty CountProperty = BindableProperty<int>.CreateCompatible(nameof(Count), typeof(IndicatorView), default(int), propertyChanged: (bindable, oldValue, newValue)
			=> (((IndicatorView)bindable).IndicatorLayout as IndicatorStackLayout)?.ResetIndicatorCount(oldValue));

		/// <summary>Bindable property for <see cref="MaximumVisible"/>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty MaximumVisibleProperty = BindableProperty<int>.CreateCompatible(nameof(MaximumVisible), typeof(IndicatorView), int.MaxValue, propertyChanged: (bindable, oldValue, newValue)
		=> (((IndicatorView)bindable).IndicatorLayout as IndicatorStackLayout)?.ResetIndicators());

		/// <summary>Bindable property for <see cref="IndicatorTemplate"/>.</summary>
		[BindableProperty<DataTemplate>]
		public static readonly BindableProperty IndicatorTemplateProperty = BindableProperty<DataTemplate>.CreateCompatible(nameof(IndicatorTemplate), typeof(IndicatorView), default(DataTemplate), propertyChanging: (bindable, oldValue, newValue)
			=> UpdateIndicatorLayout((IndicatorView)bindable, newValue), propertyChanged: (bindable, oldValue, newValue) =>
			{
				var indicatorView = (IndicatorView)bindable;
				indicatorView.Handler?.UpdateValue(nameof(ITemplatedIndicatorView.IndicatorsLayoutOverride));
				indicatorView.InvalidateMeasureInternal(InvalidationTrigger.MeasureChanged);
			});

		/// <summary>Bindable property for <see cref="HideSingle"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty HideSingleProperty = BindableProperty<bool>.CreateCompatible(nameof(HideSingle), typeof(IndicatorView), true);

		/// <summary>Bindable property for <see cref="IndicatorColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty IndicatorColorProperty = BindableProperty<Color>.CreateCompatible(nameof(IndicatorColor), typeof(IndicatorView), Colors.LightGrey);

		/// <summary>Bindable property for <see cref="SelectedIndicatorColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty SelectedIndicatorColorProperty = BindableProperty<Color>.CreateCompatible(nameof(SelectedIndicatorColor), typeof(IndicatorView), Colors.Black);

		/// <summary>Bindable property for <see cref="IndicatorSize"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty IndicatorSizeProperty = BindableProperty<double>.CreateCompatible(nameof(IndicatorSize), typeof(IndicatorView), 6.0);

		/// <summary>Bindable property for <see cref="ItemsSource"/>.</summary>
		[BindableProperty<IEnumerable>]
		public static readonly BindableProperty ItemsSourceProperty = BindableProperty<IEnumerable>.CreateCompatible(nameof(ItemsSource), typeof(IndicatorView), null, propertyChanged: (bindable, oldValue, newValue)
			=> ((IndicatorView)bindable).ResetItemsSource());

		[BindableProperty<IBindableLayout>]
		static readonly BindableProperty IndicatorLayoutProperty = BindableProperty<IBindableLayout>.CreateCompatible(nameof(IndicatorLayout), typeof(IndicatorView), null, propertyChanged: TemplateUtilities.OnContentChanged);

		WeakNotifyCollectionChangedProxy _collectionChangedProxy;
		readonly NotifyCollectionChangedEventHandler _collectionChangedEventHandler;

		/// <summary>
		/// Initializes a new instance of the <see cref="IndicatorView"/> class.
		/// </summary>
		public IndicatorView()
		{
			_collectionChangedEventHandler = OnCollectionChanged;
		}

		/// <summary>
		/// Gets or sets the shape of the indicators.
		/// </summary>
		/// <value>An <see cref="IndicatorShape"/> value. The default is <see cref="IndicatorShape.Circle"/>.</value>
		public IndicatorShape IndicatorsShape
		{
			get { return GetValue((BindableProperty<IndicatorShape>)IndicatorsShapeProperty); }
			set { SetValue((BindableProperty<IndicatorShape>)IndicatorsShapeProperty, value); }
		}

		/// <summary>
		/// Gets or sets the layout that arranges the indicator views.
		/// </summary>
		/// <value>An <see cref="IBindableLayout"/> that contains the indicator views.</value>
		/// <remarks>
		/// This property is set automatically when <see cref="IndicatorTemplate"/> is specified.
		/// Use this as the content property when defining custom indicator layouts in XAML.
		/// </remarks>
		public IBindableLayout IndicatorLayout
		{
			get => GetValue((BindableProperty<IBindableLayout>)IndicatorLayoutProperty);
			set => SetValue((BindableProperty<IBindableLayout>)IndicatorLayoutProperty, value);
		}

		/// <summary>
		/// Gets or sets the index of the currently selected indicator.
		/// </summary>
		/// <value>The zero-based index of the current position. The default is 0.</value>
		/// <remarks>
		/// This property is typically bound to a <see cref="CarouselView.Position"/> property to
		/// keep the indicator view synchronized with the carousel position.
		/// </remarks>
		public int Position
		{
			get => GetValue((BindableProperty<int>)PositionProperty);
			set => SetValue((BindableProperty<int>)PositionProperty, value);
		}

		/// <summary>
		/// Gets or sets the total number of indicators to display.
		/// </summary>
		/// <value>The total number of indicators. The default is 0.</value>
		/// <remarks>
		/// This is automatically set when <see cref="ItemsSource"/> is provided.
		/// You can also set this manually when not using an items source.
		/// </remarks>
		public int Count
		{
			get => GetValue((BindableProperty<int>)CountProperty);
			set => SetValue((BindableProperty<int>)CountProperty, value);
		}

		/// <summary>
		/// Gets or sets the maximum number of indicators to display at once.
		/// </summary>
		/// <value>The maximum number of visible indicators. The default is <see cref="int.MaxValue"/>.</value>
		/// <remarks>
		/// When the total count exceeds this value, only the most relevant indicators around
		/// the current position are shown. Useful for large collections to avoid cluttering the UI.
		/// </remarks>
		public int MaximumVisible
		{
			get => GetValue((BindableProperty<int>)MaximumVisibleProperty);
			set => SetValue((BindableProperty<int>)MaximumVisibleProperty, value);
		}

		/// <summary>
		/// Gets or sets the data template used to display each indicator.
		/// </summary>
		/// <value>A <see cref="DataTemplate"/> that defines the appearance of each indicator, or <see langword="null"/> to use the default indicator style.</value>
		/// <remarks>
		/// When set, this allows full customization of indicator appearance. When <see langword="null"/>,
		/// indicators are rendered using <see cref="IndicatorsShape"/>, <see cref="IndicatorSize"/>, and color properties.
		/// Changing this property updates the displayed indicators, including when a template is assigned after the view is displayed.
		/// </remarks>
		public DataTemplate IndicatorTemplate
		{
			get => GetValue((BindableProperty<DataTemplate>)IndicatorTemplateProperty);
			set => SetValue((BindableProperty<DataTemplate>)IndicatorTemplateProperty, value);
		}

		/// <summary>
		/// Gets or sets a value indicating whether the indicator view is hidden when only one item exists.
		/// </summary>
		/// <value><see langword="true"/> to hide the indicator view when there is only one item; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
		/// <remarks>
		/// When enabled and <see cref="Count"/> is 1 or less, the indicator view will not be displayed.
		/// </remarks>
		public bool HideSingle
		{
			get => GetValue((BindableProperty<bool>)HideSingleProperty);
			set => SetValue((BindableProperty<bool>)HideSingleProperty, value);
		}

		/// <summary>
		/// Gets or sets the color of unselected indicators.
		/// </summary>
		/// <value>A <see cref="Color"/> for unselected indicators. The default is <see cref="Colors.LightGrey"/>.</value>
		public Color IndicatorColor
		{
			get => GetValue((BindableProperty<Color>)IndicatorColorProperty);
			set => SetValue((BindableProperty<Color>)IndicatorColorProperty, value);
		}

		/// <summary>
		/// Gets or sets the color of the selected indicator.
		/// </summary>
		/// <value>A <see cref="Color"/> for the selected indicator. The default is <see cref="Colors.Black"/>.</value>
		public Color SelectedIndicatorColor
		{
			get => GetValue((BindableProperty<Color>)SelectedIndicatorColorProperty);
			set => SetValue((BindableProperty<Color>)SelectedIndicatorColorProperty, value);
		}

		/// <summary>
		/// Gets or sets the size of each indicator.
		/// </summary>
		/// <value>The size of each indicator in device-independent units. The default is 6.0.</value>
		/// <remarks>
		/// This value determines both the width and height of each indicator when using the default rendering.
		/// </remarks>
		public double IndicatorSize
		{
			get => GetValue((BindableProperty<double>)IndicatorSizeProperty);
			set => SetValue((BindableProperty<double>)IndicatorSizeProperty, value);
		}

		/// <summary>
		/// Gets or sets the collection of items for which indicators will be displayed.
		/// </summary>
		/// <value>An <see cref="IEnumerable"/> collection of items, or <see langword="null"/>.</value>
		/// <remarks>
		/// When set, the <see cref="Count"/> property is automatically updated based on the number of items.
		/// Typically bound to the same collection as a <see cref="CarouselView"/>'s ItemsSource property.
		/// </remarks>
		public IEnumerable ItemsSource
		{
			get => GetValue((BindableProperty<IEnumerable>)ItemsSourceProperty);
			set => SetValue((BindableProperty<IEnumerable>)ItemsSourceProperty, value);
		}

		/// <summary>
		/// Measures the indicator view to determine its desired size.
		/// </summary>
		/// <param name="widthConstraint">The available width.</param>
		/// <param name="heightConstraint">The available height.</param>
		/// <returns>A <see cref="SizeRequest"/> indicating the desired size of the indicator view.</returns>
		[Obsolete("Use MeasureOverride instead")]
		protected override SizeRequest OnMeasure(double widthConstraint, double heightConstraint)
		{
			if (IndicatorTemplate == null)
			{
				return Handler?.GetDesiredSize(widthConstraint, heightConstraint) ?? new();
			}

			return base.OnMeasure(widthConstraint, heightConstraint);
		}

		static void UpdateIndicatorLayout(IndicatorView indicatorView, object newValue)
		{
			(indicatorView.IndicatorLayout as IndicatorStackLayout)?.Remove();

			if (newValue != null)
			{
				indicatorView.IndicatorLayout = new IndicatorStackLayout(indicatorView) { Spacing = DefaultPadding };
			}
			else if (indicatorView.IndicatorLayout is not null)
			{
				indicatorView.IndicatorLayout = null;
			}
		}

		void ResetItemsSource()
		{
			if (_collectionChangedProxy is not null)
			{
				_collectionChangedProxy.Unsubscribe();
				UntrackWeakEventProxy(_collectionChangedProxy);
				_collectionChangedProxy = null;
			}

			if (ItemsSource is INotifyCollectionChanged collection)
			{
				_collectionChangedProxy = new();
				TrackWeakEventProxy(_collectionChangedProxy);
				_collectionChangedProxy.Subscribe(collection, _collectionChangedEventHandler);
			}

			UpdateCount(ItemsSource);

			InvalidateMeasureInternal(Internals.InvalidationTrigger.MeasureChanged);
		}

		void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			// Some wrappers forward the publisher's CollectionChanged event without replacing
			// its sender. The per-source proxy prevents a detached invocation from reaching
			// this handler after the source has been replaced.
			var source = (sender as IEnumerable) ?? ItemsSource;

			// Recounting an enumerable-only source is O(n). Move and same-size Replace preserve
			// the last count only if it came from the same enumerable.
			// Add/Remove deltas can't be trusted: after a nested Reset, a stale outer Add would be
			// counted twice.
			if (_enumeratedCount >= 0 && IsCountNeutral(e) && _enumeratedCount == Count &&
				_enumeratedSource is not null && _enumeratedSource.TryGetTarget(out var enumeratedSource) &&
				ReferenceEquals(source, enumeratedSource))
				return;

			UpdateCount(source);
		}

		static bool IsCountNeutral(NotifyCollectionChangedEventArgs e) =>
			e.Action == NotifyCollectionChangedAction.Move ||
			(e.Action == NotifyCollectionChangedAction.Replace && e.OldItems is not null && e.NewItems is not null && e.OldItems.Count == e.NewItems.Count);

		// A forwarded sender may be transient, so don't keep it alive for the cache.
		WeakReference<IEnumerable> _enumeratedSource;
		int _enumeratedCount = -1;

		void UpdateCount(IEnumerable source)
		{
			_enumeratedCount = -1;
			if (source is ICollection collection)
			{
				Count = collection.Count;
				return;
			}
			if (source is IReadOnlyCollection<object> readOnlyCollection)
			{
				Count = readOnlyCollection.Count;
				return;
			}
			// Earlier subscribers can change the source again before this notification reaches us.
			var count = 0;
			var enumerator = source?.GetEnumerator();
			while (enumerator?.MoveNext() ?? false)
			{
				count++;
			}
			if (_collectionChangedProxy is not null && source is not null)
			{
				WeakReferenceExtensions.SetWeakTarget(ref _enumeratedSource, source);
				_enumeratedCount = count;
			}
			Count = count;
		}

		Paint IIndicatorView.IndicatorColor => IndicatorColor?.AsPaint();
		Paint IIndicatorView.SelectedIndicatorColor => SelectedIndicatorColor?.AsPaint();
		IShape IIndicatorView.IndicatorsShape => IndicatorsShape == IndicatorShape.Square ? new Shapes.Rectangle() : new Shapes.Ellipse();
		// Subclasses may reimplement IIndicatorView.IndicatorsShape.
		bool? IIndicatorViewShapeHint.IsCircle => GetType() == typeof(IndicatorView) ? IndicatorsShape != IndicatorShape.Square : null;
		Maui.ILayout ITemplatedIndicatorView.IndicatorsLayoutOverride => (IndicatorTemplate != null) ? IndicatorLayout as Maui.ILayout : null;

		int IIndicatorView.Position
		{
			get => Position;
			set => SetValue(PositionProperty, value, SetterSpecificity.FromHandler);
		}

		private protected override string GetDebuggerDisplay()
		{
			var debugText = DebuggerDisplayHelpers.GetDebugText(nameof(Position), Position, nameof(Count), Count);
			return $"{base.GetDebuggerDisplay()}, {debugText}";
		}
	}
}