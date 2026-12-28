#nullable disable
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using AndroidX.AppCompat.Widget;
using AndroidX.CardView.Widget;
using AndroidX.Core.Content;
using Java.Lang;
using Microsoft.Maui.Handlers;
using AColor = Android.Graphics.Color;
using AImageButton = Android.Widget.ImageButton;
using ASupportDrawable = AndroidX.AppCompat.Graphics.Drawable;
using AView = Android.Views.View;
using LP = Android.Views.ViewGroup.LayoutParams;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	public class ShellSearchView : FrameLayout, IShellSearchView, TextView.IOnEditorActionListener, ITextWatcher
	{
		#region IShellSearchView

		public event EventHandler SearchConfirmed;

		public SearchHandler SearchHandler { get; set; }

		AView IShellSearchView.View
		{
			get
			{
				if (_searchButton == null)
					throw new InvalidOperationException("LoadView must be called before accessing View");
				return this;
			}
		}

		void IShellSearchView.LoadView()
		{
			LoadView(SearchHandler);
			if (_searchHandlerAppearanceTracker == null)
				_searchHandlerAppearanceTracker = CreateSearchHandlerAppearanceTracker();
		}

		protected virtual SearchHandlerAppearanceTracker CreateSearchHandlerAppearanceTracker()
		{
			return new SearchHandlerAppearanceTracker(this, _shellContext);
		}

		#endregion IShellSearchView

		#region ITextWatcher

		void ITextWatcher.AfterTextChanged(IEditable s)
		{
			var searchHandler = SearchHandler;
			if (searchHandler == null)
			{
				return;
			}

			var text = _textBlock.Text;

			if (text == ShellSearchViewAdapter.DoNotUpdateMarker)
			{
				return;
			}

			UpdateClearButtonState();

			// Let the mapping know that the update is coming from changes to the platform control.
			var previousDirection = searchHandler.DataFlowDirection;
			searchHandler.DataFlowDirection = DataFlowDirection.FromPlatform;
			try
			{
				var query = searchHandler.Query ?? string.Empty;
				var nativeText = text ?? string.Empty;
				var transformedQuery = Microsoft.Maui.Controls.Platform.EditTextExtensions.GetTransformedText(_textBlock, query, searchHandler);

				if (transformedQuery != nativeText)
				{
					if (query == nativeText)
					{
						Microsoft.Maui.Controls.Platform.EditTextExtensions.UpdateTextFromPlatform(_textBlock, searchHandler);
					}
					else
					{
						searchHandler.SetValue((BindableProperty<string>)SearchHandler.QueryProperty, text);
					}
				}
			}
			finally
			{
				// Restore the previous direction.
				searchHandler.DataFlowDirection = previousDirection;
			}

			UpdateShowsResults();
		}

		void ITextWatcher.BeforeTextChanged(ICharSequence s, int start, int count, int after)
		{
		}

		void ITextWatcher.OnTextChanged(ICharSequence s, int start, int before, int count)
		{
		}

		#endregion ITextWatcher

		IMauiContext MauiContext => _shellContext.Shell.Handler.MauiContext;
		IShellContext _shellContext;
		CardView _cardView;
		AImageButton _clearButton;
		AImageButton _clearPlaceholderButton;
		AImageButton _searchButton;
		ImageSource _queryIcon;
		ImageSource _clearIcon;
		ImageSource _clearPlaceholderIcon;
		AppCompatAutoCompleteTextView _textBlock;
		bool _disposed;
		SearchHandlerAppearanceTracker _searchHandlerAppearanceTracker;

		public ShellSearchView(Context context, IShellContext shellContext) : base(context)
		{
			_shellContext = shellContext;
		}

		ISearchHandlerController Controller => SearchHandler;

		bool TextView.IOnEditorActionListener.OnEditorAction(TextView v, ImeAction actionId, KeyEvent e)
		{
			// Fire Completed and dismiss keyboard for hardware / physical keyboards
			if (actionId == ImeAction.Done || (actionId == ImeAction.ImeNull && e.KeyCode == Keycode.Enter && e.Action == KeyEventActions.Up))
			{
				SearchConfirmed?.Invoke(this, EventArgs.Empty);
				Controller.QueryConfirmed();
			}

			return true;
		}

		protected override void Dispose(bool disposing)
		{
			if (_disposed)
				return;

			if (disposing)
			{
				_disposed = true;

				SearchHandler.PropertyChanged -= OnSearchHandlerPropertyChanged;
				TrackIcon(ref _queryIcon, null, OnQueryIconPropertyChanged);
				TrackIcon(ref _clearIcon, null, OnClearIconPropertyChanged);
				TrackIcon(ref _clearPlaceholderIcon, null, OnClearPlaceholderIconPropertyChanged);

				_textBlock.ItemClick -= OnTextBlockItemClicked;
				_textBlock.RemoveTextChangedListener(this);
				_textBlock.SetOnEditorActionListener(null);
				_textBlock.DropDownBackground.Dispose();
				_textBlock.SetDropDownBackgroundDrawable(null);

				_clearButton.Click -= OnClearButtonClicked;
				_clearPlaceholderButton.Click -= OnClearPlaceholderButtonClicked;
				_searchButton.Click -= OnSearchButtonClicked;

				_textBlock.Adapter.Dispose();
				_textBlock.Adapter = null;
				_searchHandlerAppearanceTracker?.Dispose();
				_textBlock.Dispose();
				_clearButton.Dispose();
				_searchButton.Dispose();
				_cardView.Dispose();
				_clearPlaceholderButton.Dispose();
			}

			_textBlock = null;
			_clearButton = null;
			_searchButton = null;
			_cardView = null;
			_clearPlaceholderButton = null;
			_shellContext = null;
			_searchHandlerAppearanceTracker = null;

			SearchHandler = null;

			base.Dispose(disposing);
		}

		protected virtual void LoadView(SearchHandler searchHandler)
		{
			var query = searchHandler.Query;
			var placeholder = searchHandler.Placeholder;

			LP lp;
			var context = Context;
			_cardView = new CardView(context);
			using (lp = new LayoutParams(LP.MatchParent, LP.MatchParent))
				_cardView.LayoutParameters = lp;

			var linearLayout = new LinearLayout(context);
			using (lp = new LP(LP.MatchParent, LP.MatchParent))
				linearLayout.LayoutParameters = lp;
			linearLayout.Orientation = Orientation.Horizontal;

			_cardView.AddView(linearLayout);

			int padding = (int)context.ToPixels(8);

			_searchButton = CreateImageButton(context, searchHandler, SearchHandler.QueryIconProperty, Resource.Drawable.abc_ic_search_api_material, padding, 0, "SearchIcon", searchHandler.TextColor?.ToPlatform());
			TrackIcon(ref _queryIcon, searchHandler.QueryIcon, OnQueryIconPropertyChanged);

			lp = new LinearLayout.LayoutParams(0, LP.MatchParent)
			{
				Gravity = GravityFlags.Fill,
				Weight = 1
			};
			_textBlock = new AppCompatAutoCompleteTextView(context)
			{
				LayoutParameters = lp,
				Text = query,
				Hint = placeholder,
				ImeOptions = ImeAction.Done
			};
			lp.Dispose();
			_textBlock.Enabled = searchHandler.IsSearchEnabled;
			_textBlock.SetBackground(null);
			_textBlock.SetPadding(padding, 0, padding, 0);
			_textBlock.SetSingleLine(true);
			_textBlock.Threshold = 1;
			_textBlock.Adapter = new ShellSearchViewAdapter(SearchHandler, _shellContext);
			UpdateShowsResults();
			_textBlock.ItemClick += OnTextBlockItemClicked;
			_textBlock.SetDropDownBackgroundDrawable(new ClipDrawableWrapper(_textBlock.DropDownBackground));

			// A note on accessibility. The _textBlocks hint is what android defaults to reading in the screen
			// reader. Therefore, we do not need to set something else.

			_clearButton = CreateImageButton(context, searchHandler, SearchHandler.ClearIconProperty, Resource.Drawable.abc_ic_clear_material, 0, padding, nameof(SearchHandler.ClearIcon), searchHandler.CancelButtonColor?.ToPlatform());
			_clearPlaceholderButton = CreateImageButton(context, searchHandler, SearchHandler.ClearPlaceholderIconProperty, -1, 0, padding, nameof(SearchHandler.ClearPlaceholderIcon), searchHandler.TextColor?.ToPlatform());
			TrackIcon(ref _clearIcon, searchHandler.ClearIcon, OnClearIconPropertyChanged);
			TrackIcon(ref _clearPlaceholderIcon, searchHandler.ClearPlaceholderIcon, OnClearPlaceholderIconPropertyChanged);

			linearLayout.AddView(_searchButton);
			linearLayout.AddView(_textBlock);
			linearLayout.AddView(_clearButton);
			linearLayout.AddView(_clearPlaceholderButton);

			UpdateClearButtonState();

			// hook all events down here to avoid getting events while doing setup
			searchHandler.PropertyChanged += OnSearchHandlerPropertyChanged;
			_textBlock.AddTextChangedListener(this);
			_textBlock.SetOnEditorActionListener(this);
			_clearButton.Click += OnClearButtonClicked;
			_clearPlaceholderButton.Click += OnClearPlaceholderButtonClicked;
			_searchButton.Click += OnSearchButtonClicked;

			AddView(_cardView);

			linearLayout.Dispose();
		}

		protected virtual void OnSearchHandlerPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (SearchHandler is null || _textBlock is null)
			{
				return;
			}

			if (e.PropertyName == SearchHandler.IsSearchEnabledProperty.PropertyName)
			{
				_textBlock.Enabled = SearchHandler.IsSearchEnabled;
			}
			else if (e.PropertyName == SearchHandler.ShowsResultsProperty.PropertyName)
			{
				UpdateShowsResults();
			}
			else if (e.PropertyName == SearchHandler.QueryIconProperty.PropertyName)
			{
				TrackIcon(ref _queryIcon, SearchHandler.QueryIcon, OnQueryIconPropertyChanged);
				ApplyImageSource(
					_searchButton,
					SearchHandler.QueryIcon,
					Resource.Drawable.abc_ic_search_api_material,
					SearchHandler.TextColor?.ToPlatform());
			}
			else if (e.PropertyName == SearchHandler.ClearIconProperty.PropertyName)
			{
				TrackIcon(ref _clearIcon, SearchHandler.ClearIcon, OnClearIconPropertyChanged);
				ApplyImageSource(
					_clearButton,
					SearchHandler.ClearIcon,
					Resource.Drawable.abc_ic_clear_material,
					SearchHandler.CancelButtonColor?.ToPlatform());
			}
			else if (e.PropertyName == SearchHandler.ClearPlaceholderIconProperty.PropertyName)
			{
				TrackIcon(ref _clearPlaceholderIcon, SearchHandler.ClearPlaceholderIcon, OnClearPlaceholderIconPropertyChanged);
				ApplyImageSource(
					_clearPlaceholderButton,
					SearchHandler.ClearPlaceholderIcon,
					-1,
					SearchHandler.TextColor?.ToPlatform());

				UpdateClearButtonState();
			}
			else if (e.PropertyName == SearchHandler.ClearPlaceholderEnabledProperty.PropertyName)
			{
				UpdateClearButtonState();
			}
		}

		void UpdateShowsResults()
		{
			// Prevent AutoCompleteTextView from triggering filtering/suggestions
			// when results are disabled.
			_textBlock.Threshold = SearchHandler.ShowsResults ? 1 : int.MaxValue;

			if (!SearchHandler.ShowsResults || string.IsNullOrEmpty(_textBlock.Text))
			{
				_textBlock.DismissDropDown();
				return;
			}

			if (_textBlock.IsAttachedToWindow)
			{
				_textBlock.ShowDropDown();
			}
		}

		static void TrackIcon(ref ImageSource current, ImageSource image, PropertyChangedEventHandler handler)
		{
			if (ReferenceEquals(current, image))
				return;

			if (current != null)
				current.PropertyChanged -= handler;
			current = image;
			if (current != null)
				current.PropertyChanged += handler;
		}

		void OnQueryIconPropertyChanged(object sender, PropertyChangedEventArgs e) =>
			DispatchIconDescriptionUpdate(sender, e, SearchHandler.QueryIconProperty);

		void OnClearIconPropertyChanged(object sender, PropertyChangedEventArgs e) =>
			DispatchIconDescriptionUpdate(sender, e, SearchHandler.ClearIconProperty);

		void OnClearPlaceholderIconPropertyChanged(object sender, PropertyChangedEventArgs e) =>
			DispatchIconDescriptionUpdate(sender, e, SearchHandler.ClearPlaceholderIconProperty);

		void DispatchIconDescriptionUpdate(object sender, PropertyChangedEventArgs e, BindableProperty iconProperty)
		{
			if (sender is not ImageSource image || !AutomationPropertiesProvider.IsAccessibilityTextProperty(e))
				return;

			var handler = SearchHandler;
			if (handler is null)
				return;

			handler.Dispatcher.DispatchIfRequired(() =>
			{
				if (_disposed || !ReferenceEquals(handler, SearchHandler) ||
					!ReferenceEquals(image, handler.GetValue(iconProperty)) ||
					!AutomationPropertiesProvider.IsUnmaskedAccessibilityTextChange(image, e))
					return;

				var button = iconProperty == SearchHandler.QueryIconProperty ? _searchButton
					: iconProperty == SearchHandler.ClearIconProperty ? _clearButton : _clearPlaceholderButton;
				UpdateIconDescription(button, image);
			});
		}

		readonly ConditionalWeakTable<AImageButton, IconDescription> _iconDescriptions = new();

		sealed record IconDescription(string Original, string Applied);

		void UpdateIconDescription(AImageButton button, ImageSource image)
		{
			var value = image is null ? null : AutomationPropertiesProvider.ConcatenateNameAndHelpText(image);
			if (string.IsNullOrWhiteSpace(value))
				value = image?.AutomationId;
			var current = button.ContentDescription;
			_iconDescriptions.TryGetValue(button, out var previous);
			_iconDescriptions.Remove(button);

			if (string.IsNullOrWhiteSpace(value))
			{
				if (previous is not null && current == previous.Applied)
					button.ContentDescription = previous.Original;
				return;
			}

			var original = previous is not null && current == previous.Applied ? previous.Original : current;
			_iconDescriptions.Add(button, new(original, value));
			button.ContentDescription = value;
		}

		void ApplyImageSource(AImageButton button, ImageSource image, int defaultImage, AColor? tint = null)
		{
			if (button is null)
			{
				return;
			}

			void ApplyTint()
			{
				if (tint.HasValue)
				{
					button.Drawable?.Mutate();
					button.Drawable?.SetColorFilter(tint.Value, FilterMode.SrcIn);
				}
			}

			UpdateIconDescription(button, image);

			if (image is not null)
			{
				image.LoadImage(MauiContext, r =>
				{
					if (_disposed)
					{
						return;
					}

					button.SetImageDrawable(r?.Value);
					ApplyTint();
				});
			}
			else if (defaultImage > 0 &&
				ContextCompat.GetDrawable(Context, defaultImage) is Drawable defaultDrawable)
			{
				button.SetImageDrawable(defaultDrawable);
				ApplyTint();
			}
			else
			{
				button.SetImageDrawable(null);
			}
		}

		protected override async void OnAttachedToWindow()
		{
			base.OnAttachedToWindow();

			Alpha = 0;
			Animate().Alpha(1).SetDuration(200).SetListener(null);

			// need to wait so keyboard will show
			await Task.Delay(200);

			if (_disposed)
				return;

			UpdateShowsResults();
		}

		protected virtual void OnClearButtonClicked(object sender, EventArgs e)
		{
			_textBlock.Text = "";
		}

		protected virtual void OnClearPlaceholderButtonClicked(object sender, EventArgs e)
		{
			Controller.ClearPlaceholderClicked();
		}

		protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
		{
			var width = right - left;
			width -= (int)Context.ToPixels(25);
			var height = bottom - top;
			for (int i = 0; i < ChildCount; i++)
			{
				var child = GetChildAt(i);
				child.Measure(MakeMeasureSpec(width, MeasureSpecMode.Exactly),
							  MakeMeasureSpec(height, MeasureSpecMode.Exactly));
				child.Layout(0, 0, width, height);
			}

			_textBlock.DropDownHorizontalOffset = -_textBlock.Left;
			_textBlock.DropDownVerticalOffset = -(int)System.Math.Ceiling(_cardView.Radius);
			_textBlock.DropDownWidth = width;
		}

		protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
		{
			base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
			var measureWidth = GetSize(widthMeasureSpec);
			var measureHeight = GetSize(heightMeasureSpec);

			SetMeasuredDimension(measureWidth, (int)Context.ToPixels(35));
		}

		int GetSize(int measureSpec)
		{
			const int modeMask = 0x3 << 30;
			return measureSpec & ~modeMask;
		}

		int MakeMeasureSpec(int size, MeasureSpecMode mode)
		{
			return size + (int)mode;
		}

		protected virtual void OnSearchButtonClicked(object sender, EventArgs e)
		{
		}

		AImageButton CreateImageButton(Context context, BindableObject bindable, BindableProperty property, int defaultImage, int leftMargin, int rightMargin, string tag, AColor? tint = null)
		{
			var result = new AImageButton(context);
			result.Tag = tag;
			result.SetPadding(0, 0, 0, 0);
			result.Focusable = false;
			result.SetScaleType(ImageView.ScaleType.FitCenter);

			ApplyImageSource(result, bindable.GetValue(property) as ImageSource, defaultImage, tint);

			var lp = new LinearLayout.LayoutParams((int)Context.ToPixels(22), LP.MatchParent)
			{
				LeftMargin = leftMargin,
				RightMargin = rightMargin
			};

			result.LayoutParameters = lp;
			lp.Dispose();
			result.SetBackground(null);

			return result;
		}

		void OnTextBlockItemClicked(object sender, AdapterView.ItemClickEventArgs e)
		{
			var index = e.Position;
			var item = Controller.ListProxy[index];

			_textBlock.Text = "";
			SearchConfirmed?.Invoke(this, EventArgs.Empty);
			Controller.ItemSelected(item);
		}

		void UpdateClearButtonState()
		{
			if (string.IsNullOrEmpty(_textBlock.Text))
			{
				_clearButton.Visibility = ViewStates.Gone;
				if (SearchHandler.ClearPlaceholderIcon != null && SearchHandler.ClearPlaceholderEnabled)
					_clearPlaceholderButton.Visibility = ViewStates.Visible;
				else
					_clearPlaceholderButton.Visibility = ViewStates.Gone;
			}
			else
			{
				_clearPlaceholderButton.Visibility = ViewStates.Gone;
				_clearButton.Visibility = ViewStates.Visible;
			}
		}

		class ClipDrawableWrapper : ASupportDrawable.DrawableWrapperCompat
		{
			public ClipDrawableWrapper(Drawable dr) : base(dr)
			{
			}

			public override void Draw(Canvas canvas)
			{
				base.Draw(canvas);

				// Step 1: Clip out the top shadow that was drawn as it wont look right when lined up
#pragma warning disable CA1416 // https://github.com/xamarin/xamarin-android/issues/6962
				var paint = new Paint
				{
					Color = AColor.Black
				};
				paint.SetXfermode(new PorterDuffXfermode(PorterDuff.Mode.Clear));

				canvas.DrawRect(0, -100, canvas.Width, 0, paint);

				// Step 2: Draw separator line

				paint = new Paint
				{
					Color = AColor.LightGray
				};
#pragma warning restore CA1416
				canvas.DrawLine(0, 0, canvas.Width, 0, paint);
			}
		}
	}
}