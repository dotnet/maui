using System;
using System.Collections.Generic;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A <see cref="View"/> control that provides title bar functionality for a window.
	/// <br/><br/>
	/// The standard title bar height is 32px, but can be set to a larger value.
	/// <br/><br/>
	/// The title bar can also be hidden by setting the <see cref="VisualElement.IsVisible"/> property, which
	/// will cause the window content to be displayed in the title bar region.
	/// </summary>
	public partial class TitleBar : TemplatedView, ITitleBar, ISafeAreaView
	{
		public const string TemplateRootName = "PART_Root";

		public const string TitleBarIcon = "PART_Icon";
		public const string IconVisibleState = "IconVisible";
		public const string IconHiddenState = "IconCollapsed";

		public const string TitleBarTitle = "PART_Title";
		public const string TitleVisibleState = "TitleVisible";
		public const string TitleHiddenState = "TitleCollapsed";

		public const string TitleBarSubtitle = "PART_Subtitle";
		public const string SubtitleVisibleState = "SubtitleVisible";
		public const string SubtitleHiddenState = "SubtitleCollapsed";

		public const string TitleBarLeading = "PART_LeadingContent";
		public const string LeadingVisibleState = "LeadingContentVisible";
		public const string LeadingHiddenState = "LeadingContentCollapsed";

		public const string TitleBarContent = "PART_Content";
		public const string ContentVisibleState = "ContentVisible";
		public const string ContentHiddenState = "ContentCollapsed";

		public const string TitleBarTrailing = "PART_TrailingContent";
		public const string TrailingVisibleState = "TrailingContentVisible";
		public const string TrailingHiddenState = "TrailingContentCollapsed";

		public const string TitleBarActiveState = "TitleBarTitleActive";
		public const string TitleBarInactiveState = "TitleBarTitleInactive";

		internal const string TitleBarLTRState = "TitleBarLeftToRight";
		internal const string TitleBarRTLState = "TitleBarRightToLeft";

		// Margin space required for Mac Catalyst window traffic light controls when not in fullscreen
		const int MacCatalystMargin = 80;
		const int MacCatalystMarginLiquidGlass = 90; // Mac Catalyst 26+ (Liquid Glass UI)

#if MACCATALYST
		static int GetMacCatalystLeadingMargin() =>
			OperatingSystem.IsMacCatalystVersionAtLeast(26) ? MacCatalystMarginLiquidGlass : MacCatalystMargin;

		bool IsMacCatalystFullScreen()
		{
			if (OperatingSystem.IsMacCatalystVersionAtLeast(16)
				&& Window?.Handler?.PlatformView is UIKit.UIWindow uiwindow)
			{
				return uiwindow.WindowScene?.FullScreen ?? false;
			}

			return false;
		}

		void ApplyMacCatalystMargin()
		{
			if (!_isDefaultControlTemplate)
			{
				return;
			}

			if (_templateRoot is not Grid contentGrid)
			{
				return;
			}

			if (IsMacCatalystFullScreen())
			{
				contentGrid.Margin = new Thickness(0);
				return;
			}

			contentGrid.Margin = FlowDirection == FlowDirection.RightToLeft
				? new Thickness(0, 0, GetMacCatalystLeadingMargin(), 0)
				: new Thickness(GetMacCatalystLeadingMargin(), 0, 0, 0);
		}
#endif

		// Margin space (150px) required for Windows title bar system buttons
		const int WindowsMargin = 150;

		/// <summary>Bindable property for <see cref="Icon"/>.</summary>
		[BindableProperty<ImageSource>]
		public static readonly BindableProperty IconProperty = BindableProperty<ImageSource?>.CreateCompatible(nameof(Icon), typeof(TitleBar), null, propertyChanged: OnIconChanged);

		/// <summary>Bindable property for <see cref="LeadingContent"/>.</summary>
		[BindableProperty<IView>]
		public static readonly BindableProperty LeadingContentProperty = BindableProperty<IView?>.CreateCompatible(nameof(LeadingContent), typeof(TitleBar), null, propertyChanged: OnLeadingChanged);

		/// <summary>Bindable property for <see cref="Content"/>.</summary>
		[BindableProperty<IView>]
		public static readonly BindableProperty ContentProperty = BindableProperty<IView?>.CreateCompatible(nameof(Content), typeof(TitleBar), null, propertyChanged: OnContentChanged);

		/// <summary>Bindable property for <see cref="TrailingContent"/>.</summary>
		[BindableProperty<IView>]
		public static readonly BindableProperty TrailingContentProperty = BindableProperty<IView?>.CreateCompatible(nameof(TrailingContent), typeof(TitleBar), null, propertyChanged: OnTrailingContentChanged);

		/// <summary>Bindable property for <see cref="Title"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty TitleProperty = BindableProperty<string?>.CreateCompatible(nameof(Title), typeof(TitleBar), null, propertyChanged: OnTitleChanged);

		/// <summary>Bindable property for <see cref="Subtitle"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty SubtitleProperty = BindableProperty<string?>.CreateCompatible(nameof(Subtitle), typeof(TitleBar), null, propertyChanged: OnSubtitleChanged);

		/// <summary>Bindable property for <see cref="ForegroundColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty ForegroundColorProperty = BindableProperty<Color?>.CreateCompatible(nameof(ForegroundColor),
			typeof(TitleBar));

		/// <summary>Bindable property for <see cref="TitleFontAttributes"/>.</summary>
		[BindableProperty<FontAttributes>]
		public static readonly BindableProperty TitleFontAttributesProperty =
			BindableProperty<FontAttributes>.CreateCompatible(nameof(TitleFontAttributes), typeof(TitleBar), FontAttributes.None);

		static void OnLeadingChanged(BindableObject bindable, object? oldValue, object? newValue)
		{
			var titleBar = (TitleBar)bindable;

			if (oldValue is BindableObject oldLeadingContent)
			{
				SetInheritedBindingContext(oldLeadingContent, null);
			}

			if (newValue is BindableObject newLeadingContent)
			{
				SetInheritedBindingContext(newLeadingContent, bindable.BindingContext);
			}

			if (newValue is null)
			{
				titleBar.ApplyVisibleState(LeadingHiddenState);
			}
			else
			{
				titleBar.ApplyVisibleState(LeadingVisibleState);
				(newValue as Layout)?.IgnoreLayoutSafeArea();
			}
		}

		static void OnIconChanged(BindableObject bindable, object? oldValue, object? newValue)
		{
			var titleBar = (TitleBar)bindable;
			var imageSource = newValue as ImageSource;
			if (imageSource is null || imageSource.IsEmpty)
			{
				titleBar.ApplyVisibleState(IconHiddenState);
			}
			else
			{
				titleBar.ApplyVisibleState(IconVisibleState);
			}
		}

		static void OnTitleChanged(BindableObject bindable, object? oldValue, object? newValue)
		{
			var titleBar = (TitleBar)bindable;
			if (newValue is null)
			{
				titleBar.ApplyVisibleState(TitleHiddenState);
			}
			else
			{
				titleBar.ApplyVisibleState(TitleVisibleState);
			}
		}

		static void OnSubtitleChanged(BindableObject bindable, object? oldValue, object? newValue)
		{
			var titleBar = (TitleBar)bindable;
			if (newValue is null)
			{
				titleBar.ApplyVisibleState(SubtitleHiddenState);
			}
			else
			{
				titleBar.ApplyVisibleState(SubtitleVisibleState);
			}
		}

		static void OnContentChanged(BindableObject bindable, object? oldValue, object? newValue)
		{
			var titleBar = (TitleBar)bindable;

			if (oldValue is BindableObject oldContent)
			{
				SetInheritedBindingContext(oldContent, null);
			}

			if (newValue is BindableObject newContent)
			{
				SetInheritedBindingContext(newContent, bindable.BindingContext);
			}

			if (newValue is null)
			{
				titleBar.ApplyVisibleState(ContentHiddenState);
			}
			else
			{
				titleBar.ApplyVisibleState(ContentVisibleState);
				(newValue as Layout)?.IgnoreLayoutSafeArea();
			}
		}

		static void OnTrailingContentChanged(BindableObject bindable, object? oldValue, object? newValue)
		{
			var titleBar = (TitleBar)bindable;

			if (oldValue is BindableObject oldTrailingContent)
			{
				SetInheritedBindingContext(oldTrailingContent, null);
			}

			if (newValue is BindableObject newTrailingContent)
			{
				SetInheritedBindingContext(newTrailingContent, bindable.BindingContext);
			}

			if (newValue is null)
			{
				titleBar.ApplyVisibleState(TrailingHiddenState);
			}
			else
			{
				titleBar.ApplyVisibleState(TrailingVisibleState);
				(newValue as Layout)?.IgnoreLayoutSafeArea();
			}
		}

		protected override void OnBindingContextChanged()
		{
			if (Content is BindableObject content)
			{
				SetInheritedBindingContext(content, BindingContext);
			}
			if (TrailingContent is BindableObject trailingContent)
			{
				SetInheritedBindingContext(trailingContent, BindingContext);
			}
			if (LeadingContent is BindableObject leadingContent)
			{
				SetInheritedBindingContext(leadingContent, BindingContext);
			}
			base.OnBindingContextChanged();
		}

		/// <summary>
		/// Gets or sets an optional icon image of the title bar. Icon images should be
		/// 16x16 pixels in size.
		/// <br/><br/>
		/// Setting this property to an empty value will hide the icon.
		/// </summary>
		public ImageSource Icon
		{
			get { return GetValue((BindableProperty<ImageSource>)IconProperty); }
			set { SetValue((BindableProperty<ImageSource?>)IconProperty, value); }
		}

		/// <summary>
		/// Gets or sets a <see cref="View"/> control that represents the leading content.<br/><br/>
		/// The leading content follows the optional <see cref="Icon"/> and is aligned to
		/// the left or right of the title bar, depending on the <see cref="FlowDirection"/>. Views
		/// set here will be allocated as much space as they require.
		/// <br/><br/>
		/// Views set here will block all input to the title bar region and handle input directly.
		/// </summary>
		public IView? LeadingContent
		{
			get { return (View?)GetValue((BindableProperty<IView?>)LeadingContentProperty); }
			set { SetValue((BindableProperty<IView?>)LeadingContentProperty, value); }
		}

		/// <summary>
		/// Gets or sets the title text of the title bar. The title usually specifies
		/// the name of the application or indicates the purpose of the window
		/// </summary>
		public string Title
		{
			get { return GetValue((BindableProperty<string>)TitleProperty); }
			set { SetValue((BindableProperty<string?>)TitleProperty, value); }
		}

		/// <summary>
		/// Gets or sets the subtitle text of the title bar. The subtitle usually specifies
		/// the secondary information about the application or window
		/// </summary>
		public string Subtitle
		{
			get { return GetValue((BindableProperty<string>)SubtitleProperty); }
			set { SetValue((BindableProperty<string?>)SubtitleProperty, value); }
		}

		/// <summary>
		/// Gets or sets a <see cref="View"/> control that represents the content.<br/><br/>
		/// This content is centered in the title bar, and is allocated the remaining space
		/// between the leading and trailing content.<br/>
		/// <br/><br/>
		/// Views set here will block all input to the title bar region and handle input directly.
		/// </summary>
		public IView? Content
		{
			get { return (View?)GetValue((BindableProperty<IView?>)TitleBar.ContentProperty); }
			set { SetValue((BindableProperty<IView?>)TitleBar.ContentProperty, value); }
		}

		/// <summary>
		/// Gets or sets a <see cref="View"/> control that represents the trailing content.<br/><br/>
		/// The trailing content is aligned to the right or left of the title bar, depending 
		/// on the <see cref="FlowDirection"/>. Views set here will be allocated as much space 
		/// as they require.
		/// <br/><br/>
		/// Views set here will block all input to the title bar region and handle input directly.
		/// </summary>
		public IView? TrailingContent
		{
			get { return (View?)GetValue((BindableProperty<IView?>)TrailingContentProperty); }
			set { SetValue((BindableProperty<IView?>)TrailingContentProperty, value); }
		}

		/// <summary>
		/// Gets or sets the foreground color of the title bar. This color is used for the 
		/// title and subtitle text.
		/// </summary>
		public Color ForegroundColor
		{
			get { return GetValue((BindableProperty<Color>)ForegroundColorProperty); }
			set { SetValue((BindableProperty<Color?>)ForegroundColorProperty, value); }
		}

		/// <summary>
		/// Gets or sets the <see cref="FontAttributes"/> applied to the title text.
		/// Defaults to <see cref="FontAttributes.None"/>.
		/// </summary>
		public FontAttributes TitleFontAttributes
		{
			get => GetValue((BindableProperty<FontAttributes>)TitleFontAttributesProperty);
			set => SetValue((BindableProperty<FontAttributes>)TitleFontAttributesProperty, value);
		}

		/// <inheritdoc/>
		public IList<IView> PassthroughElements { get; private set; }

		bool ISafeAreaView.IgnoreSafeArea => true;

#nullable disable
		IView IContentView.PresentedContent => (this as IControlTemplated).TemplateRoot as IView;
#nullable enable

		static ControlTemplate? _defaultTemplate;
		View? _templateRoot;
#if MACCATALYST
		bool _isDefaultControlTemplate;
#endif

		public TitleBar()
		{
			PassthroughElements = new List<IView>();
			PropertyChanged += TitleBar_PropertyChanged;

#if MACCATALYST
			SizeChanged += OnSizeChanged;
#endif

			if (ControlTemplate is null)
			{
				ControlTemplate = DefaultTemplate;
			}
		}

#if MACCATALYST
		void OnSizeChanged(object? sender, EventArgs e)
		{
			ApplyMacCatalystMargin();
		}
#endif

		internal void Cleanup()
		{
			// The same title bar can be reattached. Only detach listeners on the old window.
			if (Window is not null)
			{
				Window.Activated -= Window_Activated;
				Window.Deactivated -= Window_Deactivated;
			}
		}

		private void TitleBar_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.PropertyName == nameof(Window) && Window is not null)
			{
				Window.Activated -= Window_Activated;
				Window.Deactivated -= Window_Deactivated;

				Window.Activated += Window_Activated;
				Window.Deactivated += Window_Deactivated;
			}
			else if (e.PropertyName == nameof(FlowDirection))
			{
				UpdateFlowDirectionState();
			}
		}

		void UpdateFlowDirectionState()
		{
			string flowDirectionState = FlowDirection == FlowDirection.RightToLeft
				? TitleBarRTLState
				: TitleBarLTRState;

			ApplyVisibleState(flowDirectionState);

#if MACCATALYST
			ApplyMacCatalystMargin();
#endif

		}

		internal void ApplyVisibleState(string stateGroup)
		{
			VisualStateManager.GoToState(this, stateGroup);

			if (_templateRoot is not null)
			{
				VisualStateManager.GoToState(_templateRoot, stateGroup);
			}
		}

		/// <summary>
		/// Gets the default template for the title bar
		/// </summary>
		public static ControlTemplate DefaultTemplate
		{
			get
			{
				_defaultTemplate ??= new ControlTemplate(() => BuildDefaultTemplate());

				return _defaultTemplate;
			}
		}

		protected override void OnApplyTemplate()
		{
			base.OnApplyTemplate();

			var controlTemplate = (this as IControlTemplated);

			_templateRoot = controlTemplate?.TemplateRoot as View;

#if MACCATALYST
			_isDefaultControlTemplate = ReferenceEquals(ControlTemplate, DefaultTemplate);
#endif

			if (controlTemplate?.GetTemplateChild(TitleBarLeading) is IView leadingContent)
			{
				PassthroughElements.Add(leadingContent);
			}

			if (controlTemplate?.GetTemplateChild(TitleBarContent) is IView content)
			{
				PassthroughElements.Add(content);
			}

			if (controlTemplate?.GetTemplateChild(TitleBarTrailing) is IView trailingContent)
			{
				PassthroughElements.Add(trailingContent);
			}

			ApplyVisibleState(TitleBarActiveState);
			UpdateFlowDirectionState();
		}

		private void Window_Activated(object? sender, System.EventArgs e)
		{
			ApplyVisibleState(TitleBarActiveState);
		}

		private void Window_Deactivated(object? sender, System.EventArgs e)
		{
			ApplyVisibleState(TitleBarInactiveState);
		}

		static View BuildDefaultTemplate()
		{
			VisualStateGroupList visualStateGroups = new VisualStateGroupList();

			#region Root Grid
			var contentGrid = new Grid()
			{
#if MACCATALYST
				Margin = new Thickness(0),
#endif
				HorizontalOptions = LayoutOptions.Fill,
				ColumnDefinitions =
				{
					new ColumnDefinition(GridLength.Auto), // Leading content
					new ColumnDefinition(GridLength.Auto), // Icon content
					new ColumnDefinition(GridLength.Auto), // Title content
					new ColumnDefinition(GridLength.Auto), // Subtitle content
					new ColumnDefinition(GridLength.Star), // Content
					new ColumnDefinition(GridLength.Auto), // Trailing content
				},
#pragma warning disable CS0618 // Type or member is obsolete
				IgnoreSafeArea = true,
#pragma warning restore CS0618 // Type or member is obsolete
			};

#if WINDOWS
			// Keep implicit Grid styles from adding a second layer over the Windows TitleBar background.
			contentGrid.BackgroundColor = null;
			contentGrid.Background = null;
#else
			contentGrid.SetBinding(
				BackgroundColorProperty,
				static (TitleBar tb) => tb.BackgroundColor,
				source: RelativeBindingSource.TemplatedParent);

			contentGrid.SetBinding(
				BackgroundProperty,
				static (TitleBar tb) => tb.Background,
				source: RelativeBindingSource.TemplatedParent);
#endif

			contentGrid.SetBinding(
				OpacityProperty,
				static (TitleBar tb) => tb.Opacity,
				source: RelativeBindingSource.TemplatedParent);
			#endregion

			#region Leading content
			var leadingContent = new ContentView()
			{
				IsVisible = false
			};

			contentGrid.Add(leadingContent);
			contentGrid.SetColumn(leadingContent, 0);

			leadingContent.SetBinding(
				ContentView.ContentProperty,
				static (TitleBar tb) => tb.LeadingContent,
				source: RelativeBindingSource.TemplatedParent);

			var leadingVisibleGroup = GetVisibleStateGroup(TitleBarLeading, LeadingVisibleState, LeadingHiddenState);
			leadingVisibleGroup.Name = "LeadingContentGroup";
			visualStateGroups.Add(leadingVisibleGroup);
			#endregion

			#region Icon
			var icon = new Image()
			{
				WidthRequest = 16,
				HeightRequest = 16,
				VerticalOptions = LayoutOptions.Center,
				Margin = new Thickness(16, 0, 0, 0),
				IsVisible = false,
			};

			contentGrid.Add(icon);
			contentGrid.SetColumn(icon, 1);

			icon.SetBinding(
				Image.SourceProperty,
				static (TitleBar tb) => tb.Icon,
				source: RelativeBindingSource.TemplatedParent);

			var iconVisibleGroup = GetVisibleStateGroup(TitleBarIcon, IconVisibleState, IconHiddenState);
			iconVisibleGroup.Name = "IconGroup";
			visualStateGroups.Add(iconVisibleGroup);
			#endregion

			#region Title
			var titleLabel = new Label()
			{
				Margin = new Thickness(16, 0),
				LineBreakMode = LineBreakMode.NoWrap,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Center,
				MinimumWidthRequest = 48,
				FontSize = 12,
				IsVisible = false
			};

			contentGrid.Add(titleLabel);
			contentGrid.SetColumn(titleLabel, 2);

			titleLabel.SetBinding(
				Label.TextProperty,
				static (TitleBar tb) => tb.Title,
				source: RelativeBindingSource.TemplatedParent);

			titleLabel.SetBinding(
				Label.TextColorProperty,
				static (TitleBar tb) => tb.ForegroundColor,
				source: RelativeBindingSource.TemplatedParent);

			titleLabel.SetBinding(
				Label.FontAttributesProperty,
				static (TitleBar tb) => tb.TitleFontAttributes,
				source: RelativeBindingSource.TemplatedParent);

			var activeVisualState = new VisualState() { Name = TitleBarActiveState };
			activeVisualState.Setters.Add(
				new Setter()
				{
					Property = Label.OpacityProperty,
					TargetName = TitleBarTitle,
					Value = 1.0
				});

			var inactiveVisualState = new VisualState() { Name = TitleBarInactiveState };
			inactiveVisualState.Setters.Add(
				new Setter()
				{
					Property = Label.OpacityProperty,
					TargetName = TitleBarTitle,
					Value = 0.7
				});

			var labelActiveStateGroup = new VisualStateGroup() { Name = "TitleActiveStates" };
			labelActiveStateGroup.States.Add(activeVisualState);
			labelActiveStateGroup.States.Add(inactiveVisualState);
			visualStateGroups.Add(labelActiveStateGroup);

			var titleVisibleGroup = GetVisibleStateGroup(TitleBarTitle, TitleVisibleState, TitleHiddenState);
			titleVisibleGroup.Name = "TitleTextGroup";
			visualStateGroups.Add(titleVisibleGroup);
			#endregion

			#region Subtitle
			var subtitleLabel = new Label()
			{
				Margin = new Thickness(0, 0, 16, 0),
				LineBreakMode = LineBreakMode.NoWrap,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Center,
				MinimumWidthRequest = 48,
				FontSize = 12,
				Opacity = 0.7,
				IsVisible = false
			};

			contentGrid.Add(subtitleLabel);
			contentGrid.SetColumn(subtitleLabel, 3);

			subtitleLabel.SetBinding(
				Label.TextProperty,
				static (TitleBar tb) => tb.Subtitle,
				source: RelativeBindingSource.TemplatedParent);

			subtitleLabel.SetBinding(
				Label.TextColorProperty,
				static (TitleBar tb) => tb.ForegroundColor,
				source: RelativeBindingSource.TemplatedParent);

			var subtitleVisibleGroup = GetVisibleStateGroup(TitleBarSubtitle, SubtitleVisibleState, SubtitleHiddenState);
			subtitleVisibleGroup.Name = "SubtitleTextGroup";
			visualStateGroups.Add(subtitleVisibleGroup);
			#endregion

			#region Content
			var content = new ContentView()
			{
				IsVisible = false
			};

			contentGrid.Add(content);
			contentGrid.SetColumn(content, 4);

			content.SetBinding(
				ContentView.ContentProperty,
				static (TitleBar tb) => tb.Content,
				source: RelativeBindingSource.TemplatedParent);

			var contentVisibleGroup = GetVisibleStateGroup(TitleBarContent, ContentVisibleState, ContentHiddenState);
			contentVisibleGroup.Name = "ContentGroup";
			visualStateGroups.Add(contentVisibleGroup);
			#endregion

			#region Trailing content
			var trailingContent = new ContentView()
			{
				IsVisible = false
			};

			contentGrid.Add(trailingContent);
			contentGrid.SetColumn(trailingContent, 5);

			trailingContent.SetBinding(
				ContentView.ContentProperty,
				static (TitleBar tb) => tb.TrailingContent,
				source: RelativeBindingSource.TemplatedParent);

			var trailingContentVisibleGroup = GetVisibleStateGroup(TitleBarTrailing, TrailingVisibleState, TrailingHiddenState);
			trailingContentVisibleGroup.Name = "TrailingContentGroup";
			visualStateGroups.Add(trailingContentVisibleGroup);
			#endregion

			#region FlowDirection states
			var flowDirectionGroup = new VisualStateGroup() { Name = "FlowDirectionGroup" };

			// Left-to-Right state (default)
			var ltrState = new VisualState() { Name = TitleBarLTRState };

#if !MACCATALYST
			ltrState.Setters.Add(new Setter()
			{
				Property = MarginProperty,
				TargetName = TemplateRootName,
				Value = new Thickness(0, 0, WindowsMargin, 0)  // System buttons on right in Windows
			});
#endif

			flowDirectionGroup.States.Add(ltrState);

			// Right-to-Left state
			var rtlState = new VisualState() { Name = TitleBarRTLState };

#if !MACCATALYST
			rtlState.Setters.Add(new Setter()
			{
				Property = MarginProperty,
				TargetName = TemplateRootName,
				Value = new Thickness(WindowsMargin, 0, 0, 0)  // System buttons on left in Windows RTL
			});
#endif

			flowDirectionGroup.States.Add(rtlState);

			visualStateGroups.Add(flowDirectionGroup);
			#endregion

			INameScope nameScope = new NameScope();
			NameScope.SetNameScope(contentGrid, nameScope);
			nameScope.RegisterName(TemplateRootName, contentGrid);
			nameScope.RegisterName(TitleBarLeading, leadingContent);
			nameScope.RegisterName(TitleBarIcon, icon);
			nameScope.RegisterName(TitleBarTitle, titleLabel);
			nameScope.RegisterName(TitleBarSubtitle, subtitleLabel);
			nameScope.RegisterName(TitleBarContent, content);
			nameScope.RegisterName(TitleBarTrailing, trailingContent);

			VisualStateManager.SetVisualStateGroups(contentGrid, visualStateGroups);

			return contentGrid;
		}

		static VisualStateGroup GetVisibleStateGroup(string targetName, string visibleState, string hiddenState)
		{
			var visualGroup = new VisualStateGroup();
			var visualVisibleState = new VisualState() { Name = visibleState };
			visualVisibleState.Setters.Add(
				new Setter()
				{
					Property = IsVisibleProperty,
					TargetName = targetName,
					Value = true
				});
			visualGroup.States.Add(visualVisibleState);

			var collapsedState = new VisualState() { Name = hiddenState };
			collapsedState.Setters.Add(
				new Setter()
				{
					Property = IsVisibleProperty,
					TargetName = targetName,
					Value = false
				});
			visualGroup.States.Add(collapsedState);
			return visualGroup;
		}
	}
}
