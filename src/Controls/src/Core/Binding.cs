#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Xaml.Diagnostics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A binding that connects a property on a source object to a property on a target object.
	/// </summary>
	[RequiresUnreferencedCode(TrimmerConstants.StringPathBindingWarning, Url = TrimmerConstants.ExpressionBasedBindingsDocsUrl)]
	public sealed class Binding : BindingBase
	{
		public const string SelfPath = ".";
		IValueConverter _converter;
		object _converterParameter;
		CultureInfo _converterCulture;

		BindingExpression _expression;
		string _path;
		object _source;
		string _updateSourceEventName;

		/// <summary>
		/// Initializes a new instance of the <see cref="Binding"/> class.
		/// </summary>
		public Binding()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Binding"/> class with the specified path, mode, converter, and source.
		/// </summary>
		/// <param name="path">The property path to bind to.</param>
		/// <param name="mode">The binding mode.</param>
		/// <param name="converter">The value converter to use.</param>
		/// <param name="converterParameter">The parameter to pass to the converter.</param>
		/// <param name="stringFormat">The string format to apply to the bound value.</param>
		/// <param name="source">The source object for the binding.</param>
		public Binding(string path, BindingMode mode = BindingMode.Default, IValueConverter converter = null, object converterParameter = null, string stringFormat = null, object source = null)
		{
			if (path == null)
				throw new ArgumentNullException(nameof(path));
			if (string.IsNullOrWhiteSpace(path))
				throw new ArgumentException("path cannot be an empty string", nameof(path));

			Path = path;
			Converter = converter;
			ConverterParameter = converterParameter;
			Mode = mode;
			StringFormat = stringFormat;
			Source = source;
		}

		/// <summary>
		/// Gets or sets the converter used to convert values between the source and target.
		/// </summary>
		public IValueConverter Converter
		{
			get { return _converter; }
			set
			{
				ThrowIfApplied();

				_converter = value;
			}
		}

		/// <summary>
		/// Gets or sets the parameter passed to the converter.
		/// </summary>
		public object ConverterParameter
		{
			get { return _converterParameter; }
			set
			{
				ThrowIfApplied();

				_converterParameter = value;
			}
		}

		/// <summary>
		/// Gets or sets the culture information used by the converter.
		/// </summary>
		[TypeConverter(typeof(CultureInfoConverter))]
		public CultureInfo ConverterCulture
		{
			get { return _converterCulture ?? CultureInfo.CurrentUICulture; }
			set
			{
				ThrowIfApplied();

				_converterCulture = value;
			}
		}

		/// <summary>
		/// Gets or sets the property path to bind to on the source object.
		/// </summary>
		/// <remarks>
		/// An attached property is written as <c>(Grid.Row)</c> or as a segment such as <c>Item.(Grid.Row)</c>.
		/// String paths in code support unprefixed owner types in the <c>Microsoft.Maui.Controls</c> namespace.
		/// Use a XAML namespace prefix in XAML to reference an owner from another namespace.
		/// </remarks>
		public string Path
		{
			get { return _path; }
			set
			{
				ThrowIfApplied();

				_path = value;
				_expression = new BindingExpression(this, !string.IsNullOrWhiteSpace(value) ? value : SelfPath);
			}
		}

		/// <summary>
		/// Gets or sets the source object for this binding.
		/// </summary>
		public object Source
		{
			get { return _source; }
			set
			{
				ThrowIfApplied();
				_source = value;
				if ((value as RelativeBindingSource)?.Mode == RelativeBindingSourceMode.TemplatedParent)
					AllowChaining = true;
			}
		}

		/// <summary>
		/// A value returned from a converter to indicate that the binding should not update the target property.
		/// </summary>
		public static readonly object DoNothing = MultiBinding.DoNothing; // the instance was moved to MultiBinding because the Binding class is annotated with [RequiresUnreferencedCode]

		/// <summary>
		/// Gets or sets the name of the event that triggers the source update in <see cref="BindingMode.OneWayToSource"/> bindings.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public string UpdateSourceEventName
		{
			get { return _updateSourceEventName; }
			set
			{
				ThrowIfApplied();
				_updateSourceEventName = value;
			}
		}

		internal Type DataType { get; set; }

		/// <summary>Owner types of attached properties in <see cref="Path"/>, keyed by their XAML name (e.g. <c>local:MyLayout</c>).</summary>
		internal IReadOnlyDictionary<string, Type> AttachedPropertyOwnerTypes { get; set; }

		internal override void Apply(bool fromTarget)
		{
			base.Apply(fromTarget);

			if (_expression == null)
				_expression = new BindingExpression(this, SelfPath);

			_expression.Apply(fromTarget);
		}

		internal override void Apply(object context, BindableObject bindObj, BindableProperty targetProperty, bool fromBindingContextChanged, SetterSpecificity specificity)
		{
			object src = _source;
			var isApplied = IsApplied;

			var bindingContext = src ?? Context ?? context;
			base.Apply(bindingContext, bindObj, targetProperty, fromBindingContextChanged, specificity);

			if (src != null && isApplied && fromBindingContextChanged)
				return;

			if (Source is RelativeBindingSource relativeBindingSource)
			{
				var relativeSourceTarget = RelativeSourceTargetOverride ?? bindObj as Element;
				if (relativeSourceTarget is null && bindObj is Behavior behavior)
				{
					// A behavior is not in the element tree: Self is the behavior, and the other modes resolve from
					// the element it is attached to, or to null until it is attached to exactly one element.
					relativeSourceTarget = behavior.AssociatedElement;
					if (relativeBindingSource.Mode == RelativeBindingSourceMode.Self || relativeSourceTarget is null)
					{
						if (_expression == null)
							_expression = new BindingExpression(this, SelfPath);
						_expression.Apply(relativeBindingSource.Mode == RelativeBindingSourceMode.Self ? behavior : null, bindObj, targetProperty, specificity);
						return;
					}
				}

				if (relativeSourceTarget is not Element)
				{
					var message = bindObj is not null
						? $"Cannot apply relative binding to {bindObj.GetType().FullName} because it is neither an Element nor a Behavior. Use Source={{x:Reference}} or set its BindingContext explicitly."
						: "Cannot apply relative binding when the target object is null.";

					throw new InvalidOperationException(message);
				}

				ApplyRelativeSourceBinding(relativeBindingSource, relativeSourceTarget, bindObj, targetProperty, specificity);
			}
			else
			{
				if (_expression == null)
					_expression = new BindingExpression(this, SelfPath);
				_expression.Apply(bindingContext, bindObj, targetProperty, specificity);
			}
		}

		internal void ApplyRelativeSourceBinding(RelativeBindingSource relativeSource, Element relativeSourceTarget, BindableObject targetObject, BindableProperty targetProperty, SetterSpecificity specificity, bool ancestryAlreadyUpdated = false)
		{
			Task pending;
			try
			{
				if (ancestryAlreadyUpdated)
				{
					_expression.Apply(null, targetObject, targetProperty, specificity);
					return;
				}

				pending = relativeSource.Apply(_expression, relativeSourceTarget, targetObject, targetProperty, specificity);
			}
			catch (Exception ex)
			{
				if (RuntimeFeature.EnableMauiDiagnostics)
					BindingDiagnostics.SendBindingFailure(this, relativeSource, targetObject, targetProperty, "Binding", BindingExpression.ApplyingRelativeSourceBindingErrorMessage, relativeSource.Mode, ex.Message);
				return;
			}

			if (pending is not null)
				AwaitRelativeSourceBinding(pending, relativeSource, targetObject, targetProperty);
		}

#pragma warning disable RECS0165 // Asynchronous methods should return a Task instead of void
		async void AwaitRelativeSourceBinding(Task pending, RelativeBindingSource relativeSource, BindableObject targetObject, BindableProperty targetProperty)
#pragma warning restore RECS0165 // Asynchronous methods should return a Task instead of void
		{
			try
			{
				await pending;
			}
			catch (Exception ex)
			{
				if (RuntimeFeature.EnableMauiDiagnostics)
					BindingDiagnostics.SendBindingFailure(this, relativeSource, targetObject, targetProperty, "Binding", BindingExpression.ApplyingRelativeSourceBindingErrorMessage, relativeSource.Mode, ex.Message);
			}
		}

		internal override BindingBase Clone()
		{
			var clone = new Binding(Path, Mode)
			{
				Converter = Converter,
				ConverterParameter = ConverterParameter,
				ConverterCulture = _converterCulture,
				StringFormat = StringFormat,
				Source = Source,
				UpdateSourceEventName = UpdateSourceEventName,
				TargetNullValue = TargetNullValue,
				FallbackValue = FallbackValue,
				AttachedPropertyOwnerTypes = AttachedPropertyOwnerTypes,
			};

			if (VisualDiagnostics.IsEnabled && VisualDiagnostics.GetSourceInfo(this) is SourceInfo info)
				VisualDiagnostics.RegisterSourceInfo(clone, info.SourceUri, info.LineNumber, info.LinePosition);

			return clone;
		}

		internal override object GetSourceValue(object value, Type targetPropertyType)
		{
			if (Converter != null)
				value = Converter.Convert(value, targetPropertyType, ConverterParameter, ConverterCulture);

			return base.GetSourceValue(value, targetPropertyType);
		}

		internal override object GetTargetValue(object value, Type sourcePropertyType)
		{
			if (Converter != null)
				value = Converter.ConvertBack(value, sourcePropertyType, ConverterParameter, ConverterCulture);

			return base.GetTargetValue(value, sourcePropertyType);
		}

		internal override void Unapply(bool fromBindingContextChanged = false)
		{
			if (Source != null && !(Source is RelativeBindingSource) && fromBindingContextChanged && IsApplied)
				return;

			base.Unapply(fromBindingContextChanged: fromBindingContextChanged);

			_expression?.Unapply();
		}
	}
}