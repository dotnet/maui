#nullable enable
using System;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Marks the controls that share the <see cref="InputBorderElement"/> bindable properties.
	/// </summary>
	interface IInputBorderElement
	{
		/// <summary>Watches the control's <see cref="InputBorderElement.StrokeProperty"/> brush; created on first use.</summary>
		InputBorderStrokeObserver? StrokeObserver { get; set; }
	}

	/// <summary>
	/// The bindable properties behind <see cref="IInputBorder"/>, shared by <see cref="Entry"/>, <see cref="Editor"/>,
	/// <see cref="Picker"/>, <see cref="DatePicker"/> and <see cref="TimePicker"/>.
	/// </summary>
	/// <remarks>
	/// The defaults are sentinels that mean "not set", so that a control keeps its native border until one of the
	/// properties is given a value: <see langword="null"/> for the stroke, -1 for the thickness and a radius of -1 for
	/// the corners. Setting a property back to its default restores the native look.
	/// </remarks>
	static class InputBorderElement
	{
		/// <summary>The default (unset) value of <see cref="StrokeThicknessProperty"/>.</summary>
		public const double DefaultStrokeThickness = -1d;

		/// <summary>The default (unset) value of <see cref="CornerRadiusProperty"/>.</summary>
		public static readonly CornerRadius DefaultCornerRadius = new(-1d);

		/// <summary>Bindable property for the input border stroke.</summary>
		[BindableProperty<Brush>]
		public static readonly BindableProperty StrokeProperty =
			BindableProperty<Brush?>.CreateCompatible(nameof(IInputBorder.Stroke), typeof(IInputBorderElement), null,
				propertyChanging: (bindable, oldvalue, newvalue) =>
				{
					if (oldvalue is not null && !ReferenceEquals(oldvalue, newvalue) && bindable is IInputBorderElement element)
						element.StrokeObserver?.Detach();
				},
				propertyChanged: (bindable, oldvalue, newvalue) =>
				{
					if (newvalue is Brush stroke && !ReferenceEquals(oldvalue, newvalue) && bindable is VisualElement owner and IInputBorderElement element)
						(element.StrokeObserver ??= new InputBorderStrokeObserver(owner)).Attach(stroke);
				});

		/// <summary>Bindable property for the input border stroke thickness.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty StrokeThicknessProperty =
			BindableProperty<double>.CreateCompatible(nameof(IInputBorder.StrokeThickness), typeof(IInputBorderElement), DefaultStrokeThickness);

		/// <summary>Bindable property for the input border corner radius.</summary>
		[BindableProperty<CornerRadius>]
		public static readonly BindableProperty CornerRadiusProperty =
			BindableProperty<CornerRadius>.CreateCompatible(nameof(IInputBorder.CornerRadius), typeof(IInputBorderElement), DefaultCornerRadius);

		/// <summary>Converts the stroke brush for <see cref="IInputBorder.Stroke"/>; an empty brush means "not set".</summary>
		public static Paint? GetStrokePaint(Brush? stroke)
		{
			if (stroke is null || stroke.IsEmpty)
				return null;

			return stroke;
		}

		/// <summary>Converts the thickness for <see cref="IInputBorder.StrokeThickness"/>; a negative value means "not set".</summary>
		public static double? GetStrokeThickness(double strokeThickness) =>
			strokeThickness >= 0 ? strokeThickness : null;

		/// <summary>Converts the radius for <see cref="IInputBorder.CornerRadius"/>; a negative corner means "not set".</summary>
		public static CornerRadius? GetCornerRadius(CornerRadius cornerRadius)
		{
			if (cornerRadius.TopLeft < 0 || cornerRadius.TopRight < 0 || cornerRadius.BottomLeft < 0 || cornerRadius.BottomRight < 0)
				return null;

			return cornerRadius;
		}
	}

	/// <summary>
	/// Gives an inline stroke brush the control's binding context and resource scope, and remaps the stroke when
	/// the brush changes, the way <see cref="Border"/> treats its stroke.
	/// </summary>
	sealed class InputBorderStrokeObserver
	{
		readonly VisualElement _owner;
		readonly EventHandler _strokeChanged;
		readonly EventHandler _bindingContextChanged;
		WeakBrushChangedProxy? _proxy;
		Brush? _stroke;

		public InputBorderStrokeObserver(VisualElement owner)
		{
			_owner = owner;
			_strokeChanged = OnStrokeChanged;
			_bindingContextChanged = OnBindingContextChanged;
		}

		public void Attach(Brush stroke)
		{
			Detach();

			if (stroke is ImmutableBrush)
				return;

			_stroke = stroke;
			BindableObject.SetInheritedBindingContext(stroke, _owner.BindingContext);
			_owner.BindingContextChanged += _bindingContextChanged;

			_proxy ??= new(observeGradientInvalidation: false);
			_owner.TrackWeakEventProxy(_proxy);
			_proxy.Subscribe(stroke, _strokeChanged);

			_owner.AddResourceScopeChangedListener(stroke.ParentResourcesChangedHandler);
			_owner.RefreshResourcesOnBrushAttachment();
		}

		public void Detach()
		{
			var stroke = _stroke;
			if (stroke is null)
				return;

			_stroke = null;
			((IElementDefinition)_owner).RemoveResourcesChangedListener(stroke.ParentResourcesChangedHandler);
			_owner.BindingContextChanged -= _bindingContextChanged;
			BindableObject.SetInheritedBindingContext(stroke, null);
			_proxy?.Detach();
		}

		void OnBindingContextChanged(object? sender, EventArgs e)
		{
			if (_stroke is not null)
				BindableObject.SetInheritedBindingContext(_stroke, _owner.BindingContext);
		}

		void OnStrokeChanged(object? sender, EventArgs e) =>
			_owner.Handler?.UpdateValue(nameof(IInputBorder.Stroke));
	}
}
