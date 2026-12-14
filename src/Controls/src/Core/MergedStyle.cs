#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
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

		// The implicit style properties only depend on the target type, so every instance of a type shares them.
		static readonly ConditionalWeakTable<Type, ImplicitStyleLevel[]> s_implicitStyleLevels = new();

		readonly record struct ImplicitStyleLevel(BindableProperty Property, string Key);

		IList<BindableProperty> _classStyleProperties;

		IList<Style> _classStyles;

		IStyle _implicitStyle;

		IStyle _style;

		IList<string> _styleClass;

		readonly Type _targetType;

		internal MergedStyle(BindableObject target)
		{
			Target = target;
			_targetType = target.GetType();
		}

		/// <summary>
		/// Subscribes <paramref name="target"/> to the implicit styles of its type hierarchy. Call this once from the
		/// constructor of every type that owns a merged style; the merged style itself is only created once a style applies.
		/// </summary>
		/// <remarks>
		/// The implicit style is applied when it resolves (OnImplicitStylePropertyChanged -> SetStyle). An explicit apply
		/// after registering would double-attach event handlers when Application.Current.Resources already contains the
		/// implicit style (#24152).
		/// </remarks>
		internal static void RegisterImplicitStyles(BindableObject target)
		{
			var levels = GetImplicitStyleLevels(target.GetType());
			if (target is Element element)
				element.EnsureDynamicResourceCapacity(levels.Length);
			foreach (var level in levels)
				target.SetDynamicResource(level.Property, level.Key);
		}

		/// <summary>Gets the merged style of <paramref name="target"/> if one was created.</summary>
		internal static MergedStyle Get(BindableObject target) => target switch
		{
			StyleableElement element => element._mergedStyle,
			Span span => span._mergedStyle,
			ImageSource imageSource => imageSource._mergedStyle,
			Shadow shadow => shadow._mergedStyle,
			_ => null
		};

		static MergedStyle GetOrCreate(BindableObject target) => target switch
		{
			StyleableElement element => element.MergedStyle,
			Span span => span.MergedStyle,
			ImageSource imageSource => imageSource.MergedStyle,
			Shadow shadow => shadow.MergedStyle,
			_ => throw new InvalidOperationException($"{target.GetType()} does not support styles"),
		};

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

				if (Target is Element targetelement)
				{
					if (RuntimeFeature.IsCssEnabled && RuntimeFeature.IsEnhancedCssEnabled)
						StyleSheets.CssCascade.OnStyleClassChanged(targetelement);
					else if (_styleClass != null)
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
			RefreshCssThickness();
		}

		void RefreshCssThickness()
		{
			if (RuntimeFeature.IsCssEnabled && RuntimeFeature.IsEnhancedCssEnabled && Target is Element element)
				StyleSheets.CssCascade.OnImplicitStyleChanged(element);
		}

		internal bool ContainsStyle(Style style)
			=> (_implicitStyle as Style)?.ContainsStyle(style, Target) == true
				|| (ClassStyles?.Any(s => s?.ContainsStyle(style, Target) == true) ?? false)
				|| (_style as Style)?.ContainsStyle(style, Target) == true;

		internal bool TryRefreshImplicitSettersAbove(Style owner, Action refreshOwner)
		{
			if (_implicitStyle is not Style implicitStyle || !implicitStyle.ContainsStyle(owner, Target)
				|| !implicitStyle.RefreshSettersAbove(Target, owner, refreshOwner))
				return false;

			RefreshCssThickness();
			return true;
		}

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

		static void OnImplicitStylePropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var implicitStyle = FindImplicitStyle(bindable);

			// Without a merged style no implicit style was applied, so there is nothing to remove either.
			var mergedStyle = Get(bindable);
			if (mergedStyle is null && implicitStyle is null)
				return;

			(mergedStyle ?? GetOrCreate(bindable)).ImplicitStyle = implicitStyle;
		}

		static Style FindImplicitStyle(BindableObject target)
		{
			var first = true;

			foreach (var level in GetImplicitStyleLevels(target.GetType()))
			{
				var implicitStyle = (Style)target.GetValue(level.Property);
				if (implicitStyle != null)
				{
					if (first || implicitStyle.ApplyToDerivedTypes)
						return implicitStyle;
				}
				first = false;
			}

			return null;
		}

		static ImplicitStyleLevel[] GetImplicitStyleLevels(Type targetType)
			=> s_implicitStyleLevels.GetValue(targetType, static type => CreateImplicitStyleLevels(type));

		static ImplicitStyleLevel[] CreateImplicitStyleLevels(Type targetType)
		{
			var levels = new List<ImplicitStyleLevel>();
			Type type = targetType;
			while (true)
			{
				var property = BindableProperty.Create(nameof(ImplicitStyle), typeof(Style), typeof(NavigableElement), default(Style),
					propertyChanged: OnImplicitStylePropertyChanged);
				property.ImplicitStyleRemovalOrder = levels.Count + 1;
				levels.Add(new ImplicitStyleLevel(property, type.FullName));
				type = type.BaseType;
				if (s_stopAtTypes.Contains(type))
					return levels.ToArray();
			}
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
			if (shouldReApplyImplicitStyle)
				RefreshCssThickness();
		}
	}
}