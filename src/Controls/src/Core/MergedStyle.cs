#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	sealed class MergedStyle : IStyle
	{
		////If the base type is one of these, stop registering dynamic resources further
		////The last one (typeof(Element)) is a safety guard as we might be creating VisualElement directly in internal code
		static readonly IList<Type> s_stopAtTypes = new List<Type> { typeof(View), 
#pragma warning disable CS0618 // Type or member is obsolete
		typeof(Compatibility.Layout<>), 
#pragma warning restore CS0618 // Type or member is obsolete
		typeof(VisualElement), typeof(NavigableElement), typeof(Element) };

		IList<BindableProperty> _classStyleProperties;

		readonly List<BindableProperty> _implicitStyles = new List<BindableProperty>();

		IList<Style> _classStyles;

		IStyle _implicitStyle;

		IStyle _style;

		IList<string> _styleClass;

		readonly Type _targetType;

		public MergedStyle(Type targetType, BindableObject target)
		{
			Target = target;
			_targetType = targetType;
			// RegisterImplicitStyles handles the initial apply via OnImplicitStyleChanged -> SetStyle.
			// An explicit Apply(Target) call here would double-attach event handlers when
			// Application.Current.Resources already contains the implicit style (#24152).
			RegisterImplicitStyles();
		}

		public IStyle Style
		{
			get { return _style; }
			set
			{
				if (_style == value)
					return;
				// Styles that check their target type log the mismatch themselves when they are applied.
				if (value is not Style { ChecksTargetType: true } && value?.TargetType is Type styleTargetType && !styleTargetType.IsAssignableFrom(_targetType))
				{
					MauiLogger<Style>.Log(LogLevel.Warning, $"Style TargetType {styleTargetType.FullName} is not compatible with element target type {_targetType}");
				}
				SetStyle(ImplicitStyle, ClassStyles, value);
			}
		}

		public IList<string> StyleClass
		{
			get { return _styleClass; }
			set
			{
				if (_styleClass == value)
				{
					return;
				}

				if (_styleClass != null && _classStyleProperties != null)
				{
					foreach (var classStyleProperty in _classStyleProperties)
					{
						Target.RemoveDynamicResource(classStyleProperty);
					}
				}

				_styleClass = value;
				_classStyleProperties = new List<BindableProperty>();
				var previousClassStyles = ClassStyles;

				if (_styleClass != null)
				{
					foreach (var styleClass in _styleClass)
					{
						var classStyleProperty = BindableProperty.Create("ClassStyle", typeof(IList<Style>), typeof(Element), default(IList<Style>),
							propertyChanged: (bindable, oldvalue, newvalue) => OnClassStyleChanged());
						_classStyleProperties.Add(classStyleProperty);
						Target.OnSetDynamicResource(classStyleProperty, Maui.Controls.Style.StyleClassPrefix + styleClass, SetterSpecificity.DefaultValue);
					}
				}

				// Only recalculate if resource registration did not already notify.
				if (ClassStyles == previousClassStyles)
				{
					OnClassStyleChanged();
				}

				//reapply the css stylesheets
				if (_styleClass != null && Target is Element targetelement)
				{
					targetelement.ApplyStyleSheets();
				}
			}
		}

		public BindableObject Target { get; }

		IList<Style> ClassStyles
		{
			get { return _classStyles; }
			set { SetStyle(ImplicitStyle, value, Style); }
		}

		IStyle ImplicitStyle
		{
			get { return _implicitStyle; }
			set { SetStyle(value, ClassStyles, Style); }
		}

		public void Apply(BindableObject bindable, SetterSpecificity specificity)
		{
			Apply(bindable);
		}

		void Apply(BindableObject bindable)
		{
			//NOTE specificity could be more fine grained (using distance)
			ImplicitStyle?.Apply(bindable, new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
			if (ClassStyles != null)
				foreach (var classStyle in ClassStyles)
					//NOTE specificity could be more fine grained (using distance)
					((IStyle)classStyle)?.Apply(bindable, new SetterSpecificity(SetterSpecificity.StyleLocal, 0, 1, 0));
			//NOTE specificity could be more fine grained (using distance)
			Style?.Apply(bindable, new SetterSpecificity(SetterSpecificity.StyleLocal, 0, 0, 0));
		}

		public Type TargetType => _targetType;

		public void UnApply(BindableObject bindable)
		{
			Style?.UnApply(bindable);
			if (ClassStyles != null)
				foreach (var classStyle in ClassStyles)
					((IStyle)classStyle)?.UnApply(bindable);
			ImplicitStyle?.UnApply(bindable);
		}

		/// <summary>Unconditionally unapplies and reapplies all style layers on the target.</summary>
		internal void Reapply()
		{
			UnApply(Target);
			Apply(Target);
		}

		internal bool ContainsStyle(Style style)
			=> (_implicitStyle as Style)?.ContainsStyle(style, Target) == true
				|| (ClassStyles?.Any(s => s?.ContainsStyle(style, Target) == true) ?? false)
				|| (_style as Style)?.ContainsStyle(style, Target) == true;

		internal bool TryRefreshImplicitSettersAbove(Style owner, Action refreshOwner)
			=> _implicitStyle is Style implicitStyle &&
				implicitStyle.ContainsStyle(owner, Target) &&
				implicitStyle.RefreshSettersAbove(Target, owner, refreshOwner);

		internal bool TryRefreshComposedClassStyles(Style owner, Style oldBase, Style newBase)
		{
			var classStyles = ClassStyles;
			if (classStyles is null || !classStyles.Any(style => style.ContainsStyle(owner, Target)))
				return false;

			bool UsesClassStyle(Style baseStyle) => classStyles.Any(style => style.ContainsStyle(baseStyle, Target));

			if (newBase?.MayAttachTriggers() != true)
			{
				bool IsRetained(Style baseStyle) => UsesClassStyle(baseStyle) || IsSharedWithOtherLayers(baseStyle);

				// Rebuild the shared setter slots without giving unchanged triggers new attachment ranks.
				foreach (var classStyle in classStyles)
					classStyle.UnApplyClassSetters(Target, owner, oldBase, IsRetained);
				RestoreImplicitSetters();
				foreach (var classStyle in classStyles)
					classStyle.ApplyClassSetters(Target, owner, newBase);
				return true;
			}

			// Class chains are fully reapplied below; only ancestors used solely by the explicit or
			// implicit layer must stay applied.
			bool IsRetainedOutsideClasses(Style baseStyle) => IsSharedWithOtherLayers(baseStyle)
				&& !UsesClassStyle(baseStyle);

			foreach (var classStyle in classStyles)
				classStyle.UnApply(Target, owner, oldBase, IsRetainedOutsideClasses);
			RestoreImplicitSetters();
			foreach (var classStyle in classStyles)
				((IStyle)classStyle).Apply(Target, new SetterSpecificity(SetterSpecificity.StyleLocal, 0, 1, 0));
			return true;

			void RestoreImplicitSetters()
			{
				if (_implicitStyle is not Style implicitStyle)
					return;

				bool UsesHigherLayer(Style style) => UsesClassStyle(style)
					|| (_style as Style)?.ContainsStyle(style, Target) == true;

				for (var ancestor = oldBase; ancestor is not null; ancestor = ancestor.GetEffectiveBase(Target))
				{
					if (!UsesHigherLayer(ancestor) && implicitStyle.ContainsStyle(ancestor, Target))
					{
						implicitStyle.RestoreImplicitSetterChain(Target, UsesHigherLayer);
						break;
					}
				}
			}
		}

		// The explicit and implicit layers can share a replaced class ancestor and are not reapplied
		// by a class-only refresh.
		bool IsSharedWithOtherLayers(Style baseStyle)
			=> (_style as Style)?.ContainsStyle(baseStyle, Target) == true
				|| (_implicitStyle as Style)?.ContainsStyle(baseStyle, Target) == true;

		void OnClassStyleChanged()
		{
			var classStyles = _classStyleProperties
				.Select(p => (Target.GetValue(p) as IList<Style>)?.FirstOrDefault(s => s.CanBeAppliedTo(_targetType)))
				.Where(style => style != null)
				.ToList();
			if (!classStyles.SequenceEqual(ClassStyles ?? Array.Empty<Style>()))
			{
				ClassStyles = classStyles;
			}
		}

		void OnImplicitStyleChanged()
		{
			var first = true;

			foreach (BindableProperty implicitStyleProperty in _implicitStyles)
			{
				var implicitStyle = (Style)Target.GetValue(implicitStyleProperty);
				if (implicitStyle != null)
				{
					if (first || implicitStyle.ApplyToDerivedTypes)
					{
						ImplicitStyle = implicitStyle;
						return;
					}
				}
				first = false;
			}

			ImplicitStyle = null;
		}

		void RegisterImplicitStyles()
		{
			Type type = _targetType;
			while (true)
			{
				BindableProperty implicitStyleProperty = CreateImplicitStyleProperty();
				_implicitStyles.Add(implicitStyleProperty);
				Target.SetDynamicResource(implicitStyleProperty, type.FullName);
				type = type.BaseType;
				if (s_stopAtTypes.Contains(type))
					return;
			}
		}

		internal void ReRegisterImplicitStyles(string fallbackTypeName)
		{
			//Clear old implicit Styles
			for (var i = 0; i < _implicitStyles.Count; i++)
				Target.RemoveDynamicResource(_implicitStyles[i]);
			_implicitStyles.Clear();

			//Register the fallback
			BindableProperty implicitStyleProperty = CreateImplicitStyleProperty();
			_implicitStyles.Add(implicitStyleProperty);
			Target.SetDynamicResource(implicitStyleProperty, fallbackTypeName);

			//and proceed as usual - RegisterImplicitStyles handles apply via OnImplicitStyleChanged
			RegisterImplicitStyles();
		}

		BindableProperty CreateImplicitStyleProperty()
		{
			var property = BindableProperty.Create(nameof(ImplicitStyle), typeof(Style), typeof(NavigableElement), default(Style),
				propertyChanged: (bindable, oldvalue, newvalue) => OnImplicitStyleChanged());
			property.ImplicitStyleRemovalOrder = _implicitStyles.Count + 1;
			return property;
		}

		void SetStyle(IStyle implicitStyle, IList<Style> classStyles, IStyle style)
		{
			bool shouldReApplyStyle = implicitStyle != ImplicitStyle || classStyles != ClassStyles || Style != style;
			bool shouldReApplyClassStyle = implicitStyle != ImplicitStyle || classStyles != ClassStyles;
			bool shouldReApplyImplicitStyle = implicitStyle != ImplicitStyle;

			if (shouldReApplyStyle)
				Style?.UnApply(Target);
			if (shouldReApplyClassStyle && ClassStyles != null)
				foreach (var classStyle in ClassStyles)
					((IStyle)classStyle)?.UnApply(Target);
			if (shouldReApplyImplicitStyle)
				ImplicitStyle?.UnApply(Target);

			_implicitStyle = implicitStyle;
			_classStyles = classStyles;
			_style = style;

			//FIXME compute specificity
			if (shouldReApplyImplicitStyle)
				ImplicitStyle?.Apply(Target, new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));

			if (shouldReApplyClassStyle && ClassStyles != null)
				foreach (var classStyle in ClassStyles)
					//FIXME compute specificity
					((IStyle)classStyle)?.Apply(Target, new SetterSpecificity(SetterSpecificity.StyleLocal, 0, 1, 0));
			if (shouldReApplyStyle)
				//FIXME compute specificity
				Style?.Apply(Target, new SetterSpecificity(SetterSpecificity.StyleLocal, 0, 0, 0));
		}
	}
}