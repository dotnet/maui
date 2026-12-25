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

		readonly List<string> _implicitStyleKeys = new List<string>();

		IList<Style> _cascadedImplicitStyles;

		IList<Style> _classStyles;

		IStyle _implicitStyle;

		IStyle _style;

		IList<string> _styleClass;

		public MergedStyle(Type targetType, BindableObject target)
		{
			Target = target;
			TargetType = targetType;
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
				if (value != null && !value.TargetType.IsAssignableFrom(TargetType))
					MauiLogger<Style>.Log(LogLevel.Warning, $"Style TargetType {value.TargetType.FullName} is not compatible with element target type {TargetType}");
				SetStyle(ImplicitStyle, _cascadedImplicitStyles, ClassStyles, value);
			}
		}

		public IList<string> StyleClass
		{
			get { return _styleClass; }
			set
			{
				if (_styleClass == value)
					return;

				if (_styleClass != null && _classStyleProperties != null)
					foreach (var classStyleProperty in _classStyleProperties)
						Target.RemoveDynamicResource(classStyleProperty);

				_styleClass = value;

				if (_styleClass != null)
				{
					_classStyleProperties = new List<BindableProperty>();
					foreach (var styleClass in _styleClass)
					{
						var classStyleProperty = BindableProperty.Create("ClassStyle", typeof(IList<Style>), typeof(Element), default(IList<Style>),
							propertyChanged: (bindable, oldvalue, newvalue) => OnClassStyleChanged());
						_classStyleProperties.Add(classStyleProperty);
						Target.OnSetDynamicResource(classStyleProperty, Maui.Controls.Style.StyleClassPrefix + styleClass, SetterSpecificity.DefaultValue);
					}

					//reapply the css stylesheets
					if (Target is Element targetelement)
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

		public Type TargetType { get; }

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
		}

		internal bool ContainsStyle(Style style)
			=> (_implicitStyle as Style)?.ContainsStyle(style, Target) == true
				|| (_cascadedImplicitStyles?.Any(s => s.ContainsStyle(style, Target)) ?? false)
				|| (ClassStyles?.Any(s => s?.ContainsStyle(style, Target) == true) ?? false)
				|| (_style as Style)?.ContainsStyle(style, Target) == true;

		void OnClassStyleChanged()
		{
			ClassStyles = _classStyleProperties.Select(p => (Target.GetValue(p) as IList<Style>)?.FirstOrDefault(s => s.CanBeAppliedTo(TargetType))).ToList();
		}

		/// <summary>
		/// Recomputes the cascaded implicit styles when a resource they depend on may have changed further up the tree.
		/// </summary>
		internal void OnResourceKeysChanged(IEnumerable<string> keys)
		{
			if (_implicitStyle is not Style { CanCascade: true })
				return;
			foreach (var key in keys)
			{
				if (_implicitStyleKeys.Contains(key))
				{
					OnImplicitStyleChanged();
					return;
				}
			}
		}

		void OnImplicitStyleChanged()
		{
			for (var i = 0; i < _implicitStyles.Count; i++)
			{
				var implicitStyle = (Style)Target.GetValue(_implicitStyles[i]);
				if (implicitStyle != null && (i == 0 || implicitStyle.ApplyToDerivedTypes))
				{
					SetImplicitStyle(implicitStyle, GetCascadedImplicitStyles(implicitStyle, _implicitStyleKeys[i], i == 0));
					return;
				}
			}

			SetImplicitStyle(null, null);
		}

		/// <summary>
		/// When an implicit style has <see cref="Controls.Style.CanCascade"/> set, the implicit style for the same key
		/// defined further up the resource chain (parents, then Application) is applied underneath it, and so on
		/// as long as each of these styles also allows cascading (#20679).
		/// </summary>
		IList<Style> GetCascadedImplicitStyles(Style implicitStyle, string key, bool isExactTypeKey)
		{
			if (!implicitStyle.CanCascade || Target is not IElementDefinition element)
				return null;

			List<Style> cascadedStyles = null;
			var found = false;
			foreach (var value in element.GetResourcesAlongParentChain(key))
			{
				if (!found)
				{
					found = ReferenceEquals(value, implicitStyle);
					continue;
				}

				if (value is not Style outer
					|| (!isExactTypeKey && !outer.ApplyToDerivedTypes)
					|| !outer.TargetType.IsAssignableFrom(TargetType))
					continue;

				// Skip styles already applied, e.g. through BasedOn
				if (implicitStyle.ContainsStyle(outer, Target) || (cascadedStyles?.Any(s => s.ContainsStyle(outer, Target)) ?? false))
					continue;

				(cascadedStyles ??= new List<Style>()).Add(outer);
				if (!outer.CanCascade)
					break;
			}

			return cascadedStyles;
		}

		void SetImplicitStyle(IStyle implicitStyle, IList<Style> cascadedStyles)
			=> SetStyle(implicitStyle, cascadedStyles, ClassStyles, Style);

		static bool CascadedStylesEqual(IList<Style> a, IList<Style> b)
		{
			if ((a?.Count ?? 0) != (b?.Count ?? 0))
				return false;
			for (var i = 0; i < (a?.Count ?? 0); i++)
				if (!ReferenceEquals(a[i], b[i]))
					return false;
			return true;
		}

		void ApplyImplicitStyles(BindableObject bindable)
		{
			// Outer (cascaded) implicit styles get a lower specificity, so the nearest implicit style wins
			if (_cascadedImplicitStyles != null)
				for (var i = _cascadedImplicitStyles.Count - 1; i >= 0; i--)
					((IStyle)_cascadedImplicitStyles[i]).Apply(bindable, new SetterSpecificity((ushort)(SetterSpecificity.StyleImplicit - 1 - i), 0, 0, 0));
			//NOTE specificity could be more fine grained (using distance)
			ImplicitStyle?.Apply(bindable, new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));
		}

		void UnApplyImplicitStyles(BindableObject bindable)
		{
			ImplicitStyle?.UnApply(bindable);
			if (_cascadedImplicitStyles != null)
				foreach (var cascadedStyle in _cascadedImplicitStyles)
					((IStyle)cascadedStyle).UnApply(bindable);
		}

		void RegisterImplicitStyles()
		{
			Type type = TargetType;
			while (true)
			{
				BindableProperty implicitStyleProperty = BindableProperty.Create(nameof(ImplicitStyle), typeof(Style), typeof(NavigableElement), default(Style),
						propertyChanged: (bindable, oldvalue, newvalue) => OnImplicitStyleChanged());
				_implicitStyles.Add(implicitStyleProperty);
				_implicitStyleKeys.Add(type.FullName);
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
			_implicitStyleKeys.Clear();

			//Register the fallback
			BindableProperty implicitStyleProperty = BindableProperty.Create(nameof(ImplicitStyle), typeof(Style), typeof(NavigableElement), default(Style),
						propertyChanged: (bindable, oldvalue, newvalue) => OnImplicitStyleChanged());
			_implicitStyles.Add(implicitStyleProperty);
			_implicitStyleKeys.Add(fallbackTypeName);
			Target.SetDynamicResource(implicitStyleProperty, fallbackTypeName);

			//and proceed as usual - RegisterImplicitStyles handles apply via OnImplicitStyleChanged
			RegisterImplicitStyles();
		}

		void SetStyle(IStyle implicitStyle, IList<Style> cascadedImplicitStyles, IList<Style> classStyles, IStyle style)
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
		}
	}
}