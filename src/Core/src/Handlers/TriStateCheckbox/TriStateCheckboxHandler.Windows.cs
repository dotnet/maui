using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;

namespace Microsoft.Maui.Handlers
{
	public partial class TriStateCheckboxHandler : ViewHandler<ITriStateCheckbox, CheckBox>
	{
		object? _originalThreeState;
		bool _setThreeState;
		object? _originalBackground;
		Brush? _appliedBackground;
		CancellationTokenSource? _backgroundLoad;
		uint _backgroundRequest;

		protected override CheckBox CreatePlatformView()
		{
			var checkBox = new MauiTriStateCheckBox();
			CheckBoxHandler.AdjustCheckBoxForNoText(checkBox);
			return checkBox;
		}

		protected override void ConnectHandler(CheckBox platformView)
		{
			base.ConnectHandler(platformView);
			platformView.Checked += OnCheckedStateChanged;
			platformView.Unchecked += OnCheckedStateChanged;
			platformView.Indeterminate += OnCheckedStateChanged;
			if (platformView is MauiTriStateCheckBox triState)
			{
				triState.ToggleRequested += OnToggleRequested;
			}
		}

		protected override void DisconnectHandler(CheckBox platformView)
		{
			platformView.Checked -= OnCheckedStateChanged;
			platformView.Unchecked -= OnCheckedStateChanged;
			platformView.Indeterminate -= OnCheckedStateChanged;
			if (platformView is MauiTriStateCheckBox triState)
			{
				triState.ToggleRequested -= OnToggleRequested;
			}
			var property = CheckBox.IsThreeStateProperty;
			if (_setThreeState && platformView.GetBindingExpression(property) is null &&
				platformView.ReadLocalValue(property) is true)
			{
				if (_originalThreeState is Binding binding)
					platformView.SetBinding(property, binding);
				else if (_originalThreeState is null || _originalThreeState == DependencyProperty.UnsetValue)
					platformView.ClearValue(property);
				else
					platformView.SetValue(property, _originalThreeState);
			}
			_setThreeState = false;
			_originalThreeState = null;
			platformView.UpdateTriStateCheckBoxForeground(null);
			++_backgroundRequest;
			CancelBackgroundLoad();
			RestoreBackground(platformView);
			base.DisconnectHandler(platformView);
		}

		public static partial void MapIsChecked(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			var elementHandler = (IElementHandler)handler;
			if (!ReferenceEquals(elementHandler.VirtualView, checkbox) ||
				elementHandler.PlatformView is not CheckBox platformView)
			{
				return;
			}
			if (!platformView.IsThreeState)
			{
				if (handler is TriStateCheckboxHandler triStateHandler)
				{
					var property = CheckBox.IsThreeStateProperty;
					triStateHandler._originalThreeState = platformView.GetBindingExpression(property)?.ParentBinding
						?? platformView.ReadLocalValue(property);
					triStateHandler._setThreeState = true;
				}
				platformView.IsThreeState = true;
				if (!ReferenceEquals(elementHandler.VirtualView, checkbox) ||
					!ReferenceEquals(elementHandler.PlatformView, platformView))
				{
					return;
				}
			}
			platformView.IsChecked = checkbox.IsChecked;
		}

		public static partial void MapForeground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			var elementHandler = (IElementHandler)handler;
			if (!ReferenceEquals(elementHandler.VirtualView, checkbox) ||
				elementHandler.PlatformView is not CheckBox platformView)
			{
				return;
			}
			platformView.UpdateTriStateCheckBoxForeground(checkbox.Foreground);
		}

		static void MapOwnedBackground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			var elementHandler = (IElementHandler)handler;
			if (elementHandler.PlatformView is not CheckBox platformView)
				return;
			if (handler is not TriStateCheckboxHandler triState)
			{
				ViewHandler.MapBackground(handler, checkbox);
				return;
			}
			if (!ReferenceEquals(elementHandler.VirtualView, checkbox))
				return;

			var request = ++triState._backgroundRequest;
			triState.CancelBackgroundLoad();
			if (request != triState._backgroundRequest ||
				!ReferenceEquals(elementHandler.VirtualView, checkbox) ||
				!ReferenceEquals(elementHandler.PlatformView, platformView))
			{
				return;
			}

			var paint = checkbox.Background;
			if (paint is ImageSourcePaint { ImageSource: { } source })
			{
				triState.MapImageBackgroundAsync(platformView, source).FireAndForget(triState);
				return;
			}

			if (paint is not null && !paint.IsNullOrEmpty() && paint is not ImageSourcePaint &&
				paint.ToPlatform() is { } brush)
			{
				ControlExtensions.BackgroundImageRequests.Begin(platformView);
				triState.ApplyBackground(platformView, brush);
			}
			else
			{
				triState.RestoreBackground(platformView);
			}
		}

		async Task MapImageBackgroundAsync(CheckBox platformView, IImageSource source)
		{
			using var load = new CancellationTokenSource();
			_backgroundLoad = load;
			try
			{
				var provider = this.GetRequiredService<IImageSourceServiceProvider>();
				await platformView.UpdateBackgroundImageAsync(source, provider,
					brush => ApplyBackground(platformView, brush), load.Token);
			}
			finally
			{
				if (ReferenceEquals(_backgroundLoad, load))
				{
					_backgroundLoad = null;
				}
			}
		}

		void CancelBackgroundLoad()
		{
			var load = _backgroundLoad;
			_backgroundLoad = null;
			load?.Cancel();
		}

		void ApplyBackground(CheckBox platformView, Brush brush)
		{
			var property = Control.BackgroundProperty;
			var current = platformView.ReadLocalValue(property);
			var binding = platformView.GetBindingExpression(property)?.ParentBinding;
			if (_appliedBackground is null || binding is not null || !ReferenceEquals(current, _appliedBackground))
				_originalBackground = binding ?? current;
			_appliedBackground = brush;
			platformView.Background = brush;
		}

		void RestoreBackground(CheckBox platformView)
		{
			ControlExtensions.BackgroundImageRequests.Begin(platformView);
			var original = _originalBackground;
			var applied = _appliedBackground;
			_originalBackground = null;
			_appliedBackground = null;
			var property = Control.BackgroundProperty;
			if (applied is null || platformView.GetBindingExpression(property) is not null ||
				!ReferenceEquals(platformView.ReadLocalValue(property), applied))
				return;

			if (original is Binding binding)
				platformView.SetBinding(property, binding);
			else if (original == DependencyProperty.UnsetValue)
				platformView.ClearValue(property);
			else
				platformView.SetValue(property, original);
		}

		void OnCheckedStateChanged(object sender, RoutedEventArgs e)
		{
			var handler = (IElementHandler)this;
			if (sender is not CheckBox platformView ||
				!ReferenceEquals(platformView, handler.PlatformView) || handler.VirtualView is not ITriStateCheckbox virtualView)
			{
				return;
			}

			if (virtualView.IsChecked != platformView.IsChecked)
			{
				virtualView.IsChecked = platformView.IsChecked;
			}

			// Coercion can reject mixed state without changing the managed value.
			if (ReferenceEquals(handler.VirtualView, virtualView) && ReferenceEquals(handler.PlatformView, platformView) &&
				platformView.IsChecked != virtualView.IsChecked)
			{
				UpdateValue(nameof(ITriStateCheckbox.IsChecked));
			}
		}

		void OnToggleRequested(object? sender, EventArgs e)
		{
			var handler = (IElementHandler)this;
			if (ReferenceEquals(sender, handler.PlatformView) &&
				handler.VirtualView is ITriStateCheckbox { IsEnabled: true } virtualView)
			{
				virtualView.Toggle();
			}
		}

		internal override bool PreventGestureBubbling => true;
	}
}
