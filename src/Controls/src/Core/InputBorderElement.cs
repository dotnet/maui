#nullable enable
using System;
using System.Runtime.CompilerServices;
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
		static readonly ConditionalWeakTable<Brush, StrokeContextOwners> ContextOwners = new();

		readonly VisualElement _owner;
		readonly EventHandler _strokeChanged;
		readonly EventHandler _bindingContextChanged;
		readonly EventHandler _parentChanged;
		WeakBrushChangedProxy? _proxy;
		Brush? _stroke;
		StrokeContextOwners? _contextOwners;
		bool _wasParented;

		public InputBorderStrokeObserver(VisualElement owner)
		{
			_owner = owner;
			_strokeChanged = OnStrokeChanged;
			_bindingContextChanged = OnBindingContextChanged;
			_parentChanged = OnParentChanged;
			_wasParented = owner.Parent is not null;
		}

		public void Attach(Brush stroke)
		{
			Detach();

			if (stroke is ImmutableBrush)
				return;

			_stroke = stroke;
			_owner.BindingContextChanged += _bindingContextChanged;
			_owner.ParentChanged += _parentChanged;

			_proxy ??= new();
			_owner.TrackWeakEventProxy(_proxy);
			_proxy.Subscribe(stroke, _strokeChanged);

			_owner.AddResourceScopeChangedListener(stroke.ParentResourcesChangedHandler);
			UpdateContextOwnership();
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
			_owner.ParentChanged -= _parentChanged;
			_proxy?.Detach();
			ReleaseContext(stroke);
		}

		void OnBindingContextChanged(object? sender, EventArgs e) => UpdateContextOwnership();

		void OnParentChanged(object? sender, EventArgs e)
		{
			if (_owner.Parent is null || _contextOwners is null)
				UpdateContextOwnership();
			else
				_wasParented = true;
		}

		void UpdateContextOwnership()
		{
			if (_stroke is not { } stroke)
				return;

			if (_owner.Parent is not null)
				_wasParented = true;
			else if (_wasParented)
			{
				ReleaseContext(stroke);
				return;
			}

			if (_contextOwners is null)
			{
				_contextOwners = ContextOwners.GetValue(stroke, static _ => new());
				_contextOwners.Attach(this);
			}

			_contextOwners.Apply(stroke, this);
		}

		void ReleaseContext(Brush stroke)
		{
			var owners = _contextOwners;
			_contextOwners = null;
			owners?.Detach(stroke, this);
		}

		void OnStrokeChanged(object? sender, EventArgs e) =>
			_owner.Handler?.UpdateValue(nameof(IInputBorder.Stroke));

		sealed class StrokeContextOwners
		{
			readonly WeakList<InputBorderStrokeObserver> _owners = new();
			WeakReference<InputBorderStrokeObserver>? _current;

			public void Attach(InputBorderStrokeObserver observer) => _owners.Add(observer);

			public void Apply(Brush stroke, InputBorderStrokeObserver observer)
			{
				if (_current is null)
					_current = new(observer);
				else
					_current.SetTarget(observer);
				BindableObject.SetInheritedBindingContext(stroke, observer._owner.BindingContext);
			}

			public void Detach(Brush stroke, InputBorderStrokeObserver observer)
			{
				_owners.Remove(observer);
				if (_current?.TryGetTarget(out var current) == true && !ReferenceEquals(current, observer))
					return;

				foreach (var remaining in _owners)
				{
					Apply(stroke, remaining);
					return;
				}

				ContextOwners.Remove(stroke);
				BindableObject.SetInheritedBindingContext(stroke, null);
			}
		}
	}
}
