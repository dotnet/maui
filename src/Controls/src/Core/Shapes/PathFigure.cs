#nullable disable
using System;
using System.Collections.Specialized;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// Represents a subsection of a geometry, containing a collection of path segments.
	/// </summary>
	[ContentProperty("Segments")]
	public sealed class PathFigure : BindableObject, IAnimatable
	{
		readonly WeakNotifyCollectionChangedProxy _segmentsCollectionProxy = new();
		readonly List<PathSegment> _subscribedSegments = new();
		NotifyCollectionChangedEventHandler _segmentsCollectionChanged;

		/// <summary>
		/// Initializes a new instance of the <see cref="PathFigure"/> class.
		/// </summary>
		public PathFigure()
		{
			Segments = new PathSegmentCollection();
		}

		~PathFigure() => _segmentsCollectionProxy.Unsubscribe();

		/// <summary>Bindable property for <see cref="Segments"/>.</summary>
		[BindableProperty<PathSegmentCollection>]
		public static readonly BindableProperty SegmentsProperty =
			BindableProperty<PathSegmentCollection>.CreateCompatible(nameof(Segments), typeof(PathFigure), null,
				propertyChanged: OnPathSegmentCollectionChanged);

		static void OnPathSegmentCollectionChanged(BindableObject bindable, object oldValue, object newValue)
		{
			(bindable as PathFigure)?.UpdatePathSegmentCollection(oldValue as PathSegmentCollection, newValue as PathSegmentCollection);
		}

		/// <summary>Bindable property for <see cref="StartPoint"/>.</summary>
		[BindableProperty<Point>]
		public static readonly BindableProperty StartPointProperty =
			BindableProperty<Point>.CreateCompatible(nameof(StartPoint), typeof(PathFigure), new Point(0, 0));

		/// <summary>Bindable property for <see cref="IsClosed"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsClosedProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsClosed), typeof(PathFigure), false);

		/// <summary>Bindable property for <see cref="IsFilled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsFilledProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsFilled), typeof(PathFigure), true);

		/// <summary>
		/// Gets or sets the collection of path segments that define this figure. This is a bindable property.
		/// </summary>
		public PathSegmentCollection Segments
		{
			set { SetValue((BindableProperty<PathSegmentCollection>)SegmentsProperty, value); }
			get { return GetValue((BindableProperty<PathSegmentCollection>)SegmentsProperty); }
		}

		/// <summary>
		/// Gets or sets the point where this figure starts. This is a bindable property.
		/// </summary>
		public Point StartPoint
		{
			set { SetValue((BindableProperty<Point>)StartPointProperty, value); }
			get { return GetValue((BindableProperty<Point>)StartPointProperty); }
		}

		/// <summary>
		/// Gets or sets a value indicating whether to connect the last segment to the start point. This is a bindable property.
		/// </summary>
		public bool IsClosed
		{
			set { SetValue((BindableProperty<bool>)IsClosedProperty, value); }
			get { return GetValue((BindableProperty<bool>)IsClosedProperty); }
		}

		/// <summary>
		/// Gets or sets a value indicating whether to fill the interior of this figure. This is a bindable property.
		/// </summary>
		public bool IsFilled
		{
			set { SetValue((BindableProperty<bool>)IsFilledProperty, value); }
			get { return GetValue((BindableProperty<bool>)IsFilledProperty); }
		}

		internal event EventHandler InvalidatePathSegmentRequested;

		/// <inheritdoc/>
		public void BatchBegin()
		{

		}

		/// <inheritdoc/>
		public void BatchCommit()
		{

		}

		void UpdatePathSegmentCollection(PathSegmentCollection oldCollection, PathSegmentCollection newCollection)
		{
			if (oldCollection is not null)
			{
				_segmentsCollectionProxy.Unsubscribe();
			}

			UnsubscribeFromAllPathSegmentPropertyChanged();

			if (newCollection == null)
				return;

			_segmentsCollectionChanged ??= OnPathSegmentCollectionChanged;
			_segmentsCollectionProxy.Subscribe(newCollection, _segmentsCollectionChanged);

			foreach (var newPathSegment in newCollection)
			{
				SubscribeToPathSegmentPropertyChanged(newPathSegment);
			}
		}

		void OnPathSegmentCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			if (e.Action == NotifyCollectionChangedAction.Reset)
			{
				UnsubscribeFromAllPathSegmentPropertyChanged();

				if (sender is PathSegmentCollection pathSegmentCollection)
				{
					foreach (var pathSegment in pathSegmentCollection)
					{
						SubscribeToPathSegmentPropertyChanged(pathSegment);
					}
				}

				Invalidate();
				return;
			}

			if (e.OldItems != null)
			{
				foreach (var oldItem in e.OldItems)
				{
					if (oldItem is not PathSegment oldPathSegment || Segments.Contains(oldPathSegment))
						continue;

					UnsubscribeFromPathSegmentPropertyChanged(oldPathSegment);
				}
			}

			if (e.NewItems != null)
			{
				foreach (var newItem in e.NewItems)
				{
					if (!(newItem is PathSegment newPathSegment))
						continue;

					SubscribeToPathSegmentPropertyChanged(newPathSegment);
				}
			}

			Invalidate();
		}

		void SubscribeToPathSegmentPropertyChanged(PathSegment pathSegment)
		{
			if (_subscribedSegments.Contains(pathSegment))
			{
				return;
			}

			pathSegment.PropertyChanged += OnPathSegmentPropertyChanged;
			_subscribedSegments.Add(pathSegment);
		}

		void UnsubscribeFromPathSegmentPropertyChanged(PathSegment pathSegment)
		{
			if (!_subscribedSegments.Contains(pathSegment))
			{
				return;
			}

			pathSegment.PropertyChanged -= OnPathSegmentPropertyChanged;
			_subscribedSegments.Remove(pathSegment);
		}

		void UnsubscribeFromAllPathSegmentPropertyChanged()
		{
			for (int i = _subscribedSegments.Count - 1; i >= 0; i--)
			{
				UnsubscribeFromPathSegmentPropertyChanged(_subscribedSegments[i]);
			}
		}

		void OnPathSegmentPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			Invalidate();
		}

		void Invalidate()
		{
			InvalidatePathSegmentRequested?.Invoke(this, EventArgs.Empty);
		}
	}
}