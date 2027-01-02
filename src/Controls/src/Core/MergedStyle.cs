#nullable disable
using System;
using System.Collections.Concurrent;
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
		static readonly ConditionalWeakTable<Type, DynamicResourceRegistrations.Registration[]> s_implicitStyleLevels = new();

		// Class style properties only depend on the class name, so every element shares them. The cache is
		// bounded by the class names the app uses.
		static readonly ConcurrentDictionary<string, ClassStyleResource> s_classStyleResources = new(StringComparer.Ordinal);

		ClassStyleResource[] _classStyleResources;

		bool _isUpdatingStyleClass;

		readonly List<string> _implicitStyleKeys = new List<string>();

		IList<Style> _cascadedImplicitStyles;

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
		internal static void RegisterImplicitStyles(Element target)
			=> target.RegisterImplicitStyleResources(GetImplicitStyleLevels(target.GetType()));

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

				var oldResources = _classStyleResources;
				var count = value?.Count ?? 0;
				var newResources = count == 0 ? null : new ClassStyleResource[count];
				for (var i = 0; i < count; i++)
					newResources[i] = GetClassStyleResource(value[i]);

				// Recompute the class styles once, after all classes are registered.
				_isUpdatingStyleClass = true;
				try
				{
					if (oldResources != null)
					{
						foreach (var oldResource in oldResources)
						{
							if (newResources != null && Array.IndexOf(newResources, oldResource) >= 0)
								continue;

							// The property is shared by every element using the class name, so a stale value
							// must not apply if the class is used again and its resource no longer resolves.
							Target.RemoveDynamicResource(oldResource.Property, SetterSpecificity.DefaultValue);
							Target.ClearValue(oldResource.Property, SetterSpecificity.DefaultValue);
						}
					}

					_styleClass = value;
					_classStyleResources = newResources;
					if (newResources != null)
					{
						foreach (var resource in newResources)
						{
							// Like a new registration, a retained class must not keep a style from a scope it left.
							if (oldResources != null && Array.IndexOf(oldResources, resource) >= 0
								&& Target is Element element && !element.TryGetResource(resource.Key, out _))
							{
								Target.ClearValue(resource.Property, SetterSpecificity.DefaultValue);
							}

							Target.OnSetDynamicResource(resource.Property, resource.Key, SetterSpecificity.DefaultValue);
						}
					}
				}
				finally
				{
					_isUpdatingStyleClass = false;
				}

				OnClassStyleChanged();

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
			set { SetStyle(ImplicitStyle, _cascadedImplicitStyles, value, Style); }
		}

		IStyle ImplicitStyle
		{
			get { return _implicitStyle; }
		}

		public void Apply(BindableObject bindable, SetterSpecificity specificity)
		{
			Apply(bindable);
		}

		void Apply(BindableObject bindable)
		{
			ApplyImplicitStyles(bindable);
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
			UnApplyImplicitStyles(bindable);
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
				|| (_cascadedImplicitStyles?.Any(s => s.ContainsStyle(style, Target)) ?? false)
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
			var resources = _classStyleResources;
			var current = _classStyles;
			var currentCount = current?.Count ?? 0;
			var matched = 0;
			var changed = false;
			if (resources != null)
			{
				foreach (var resource in resources)
				{
					var style = FindClassStyle(resource.Property);
					if (style is null)
						continue;
					if (matched == currentCount || current[matched] != style)
					{
						changed = true;
						break;
					}
					matched++;
				}
			}

			if (!changed && matched == currentCount)
				return;

			var classStyles = new List<Style>(resources?.Length ?? 0);
			if (resources != null)
			{
				foreach (var resource in resources)
				{
					if (FindClassStyle(resource.Property) is Style style)
						classStyles.Add(style);
				}
			}
			ClassStyles = classStyles;
		}

		Style FindClassStyle(BindableProperty property)
		{
			if (Target.GetValue(property) is not IList<Style> styles)
				return null;

			for (var i = 0; i < styles.Count; i++)
			{
				var style = styles[i];
				if (style.CanBeAppliedTo(_targetType))
					return style;
			}

			return null;
		}

		static void OnClassStylePropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			if (Get(bindable) is { _isUpdatingStyleClass: false } mergedStyle)
				mergedStyle.OnClassStyleChanged();
		}

		// A null class name keeps the key the old concatenation produced ("prefix" + null).
		static ClassStyleResource GetClassStyleResource(string styleClass)
			=> s_classStyleResources.GetOrAdd(styleClass ?? string.Empty, static name => new ClassStyleResource(name));

		sealed class ClassStyleResource
		{
			public ClassStyleResource(string styleClass)
			{
				Key = Maui.Controls.Style.StyleClassPrefix + styleClass;
				Property = BindableProperty.Create("ClassStyle", typeof(IList<Style>), typeof(Element), default(IList<Style>),
					propertyChanged: OnClassStylePropertyChanged);
			}

			public string Key { get; }

			public BindableProperty Property { get; }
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
			}

			return null;
		}

		static DynamicResourceRegistrations.Registration[] GetImplicitStyleLevels(Type targetType)
			=> s_implicitStyleLevels.GetValue(targetType, static type => CreateImplicitStyleLevels(type));

		static DynamicResourceRegistrations.Registration[] CreateImplicitStyleLevels(Type targetType)
		{
			var levels = new List<DynamicResourceRegistrations.Registration>();
			Type type = targetType;
			while (true)
			{
				var property = BindableProperty.Create(nameof(ImplicitStyle), typeof(Style), typeof(NavigableElement), default(Style),
					propertyChanged: OnImplicitStylePropertyChanged);
				property.ImplicitStyleRemovalOrder = levels.Count + 1;
				levels.Add(new DynamicResourceRegistrations.Registration(property, SetterSpecificity.DynamicResourceSetter, type.FullName));
				type = type.BaseType;
				if (s_stopAtTypes.Contains(type))
					return levels.ToArray();
			}
		}

		void SetStyle(IStyle implicitStyle, IList<Style> classStyles, IStyle style)
		{
#if WINDOWS
			if (Target is Label { Handler: ILabelHandler handler } label)
			{
				var initialContainer = handler.ContainerView;
				label.BeginStyleUpdate();
				try
				{
					SetStyleCore(implicitStyle, cascadedImplicitStyles, classStyles, style);
				}
				finally
				{
					label.EndStyleUpdate(handler, initialContainer);
				}

				return;
			}
#endif
			SetStyleCore(implicitStyle, cascadedImplicitStyles, classStyles, style);
		}

		void SetStyleCore(IStyle implicitStyle, IList<Style> cascadedImplicitStyles, IList<Style> classStyles, IStyle style)
		{
			bool shouldReApplyImplicitStyle = implicitStyle != ImplicitStyle || !CascadedStylesEqual(cascadedImplicitStyles, _cascadedImplicitStyles);
			bool shouldReApplyClassStyle = shouldReApplyImplicitStyle || classStyles != ClassStyles;
			bool shouldReApplyStyle = shouldReApplyClassStyle || Style != style;

			if (shouldReApplyStyle)
				Style?.UnApply(Target);
			if (shouldReApplyClassStyle && ClassStyles != null)
				foreach (var classStyle in ClassStyles)
					((IStyle)classStyle)?.UnApply(Target);
			if (shouldReApplyImplicitStyle)
				UnApplyImplicitStyles(Target);

			_implicitStyle = implicitStyle;
			_cascadedImplicitStyles = cascadedImplicitStyles;
			_classStyles = classStyles;
			_style = style;

			if (shouldReApplyImplicitStyle)
				ApplyImplicitStyles(Target);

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