#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Controls.Xaml.Diagnostics;

namespace Microsoft.Maui.Controls
{
	public
	class AppThemeBinding : BindingBase
	{
		public const string AppThemeResource = "__MAUI_ApplicationTheme__";
		// Element targets are held strongly while applied: the target's resources-changed listener
		// already references this binding, so a weak reference would not let the target be collected
		// any earlier. Other bindable objects are tracked weakly.
		Element _targetElement;
		WeakReference<BindableObject> _weakTarget;
		BindableProperty _targetProperty;
		SetterSpecificity specificity;

		// The target's resource-change notifications carry the app theme under AppThemeResource
		// (see ResourcesExtensions). Listening on the target directly, instead of through a proxy
		// Element with a DynamicResource, avoids allocating an Element per themed property.
		Action<object, ResourcesChangedEventArgs> _resourcesChangedHandler;
		AppTheme _appliedTheme;

		internal override BindingBase Clone()
		{
			var clone = new AppThemeBinding
			{
				Light = Light,
				_isLightSet = _isLightSet,
				Dark = Dark,
				_isDarkSet = _isDarkSet,
				Default = Default
			};

			if (VisualDiagnostics.IsEnabled && VisualDiagnostics.GetSourceInfo(this) is SourceInfo info)
				VisualDiagnostics.RegisterSourceInfo(clone, info.SourceUri, info.LineNumber, info.LinePosition);

			return clone;
		}

		internal override void Apply(bool fromTarget)
		{
			base.Apply(fromTarget);
			// fromTarget means the target value changed (including our own SetValue); there is no source to update.
			if (!fromTarget)
				ApplyCore();
		}

		internal override void Apply(object context, BindableObject bindObj, BindableProperty targetProperty, bool fromBindingContextChanged, SetterSpecificity specificity)
			=> ApplyToTarget(context, bindObj, targetProperty, fromBindingContextChanged, specificity, setValue: true);

		internal void AttachToExistingValue(Element target, BindableProperty property, SetterSpecificity specificity)
			=> ApplyToTarget(target.BindingContext, target, property, false, specificity, setValue: false);

		void ApplyToTarget(object context, BindableObject bindObj, BindableProperty targetProperty, bool fromBindingContextChanged, SetterSpecificity specificity, bool setValue)
		{
			// BindableObject always calls Unapply before re-applying, but don't rely on it: a second Apply
			// without Unapply must not leave a listener on the previous target or register a duplicate one.
			Unsubscribe();
			if (bindObj is Element element)
			{
				_targetElement = element;
				WeakReferenceExtensions.SetWeakTarget(ref _weakTarget, null);
			}
			else
				WeakReferenceExtensions.SetWeakTarget(ref _weakTarget, bindObj);
			_targetProperty = targetProperty;
			base.Apply(context, bindObj, targetProperty, fromBindingContextChanged, specificity);
			this.specificity = specificity;
			if (setValue)
				ApplyCore(false);
			Subscribe();
		}

		internal override void Unapply(bool fromBindingContextChanged = false)
		{
			Unsubscribe();
			_targetElement = null;

			base.Unapply(fromBindingContextChanged);
			WeakReferenceExtensions.SetWeakTarget(ref _weakTarget, null);
			_targetProperty = null;
		}

		void Subscribe()
		{
			// Unspecified forces a reapply on the first notification, as the target may not have been
			// attached to an Application when the value was first computed.
			_appliedTheme = AppTheme.Unspecified;
			if (_targetElement is not null)
				_targetElement.AddResourceScopeChangedListener(_resourcesChangedHandler ??= OnTargetResourcesChanged);
		}

		void Unsubscribe()
		{
			if (_targetElement is not null && _resourcesChangedHandler is not null)
				((IElementDefinition)_targetElement).RemoveResourcesChangedListener(_resourcesChangedHandler);
		}

		bool TryGetTarget(out BindableObject target)
		{
			target = _targetElement;
			return target is not null || (_weakTarget is not null && _weakTarget.TryGetTarget(out target));
		}

		void OnTargetResourcesChanged(object sender, ResourcesChangedEventArgs e)
		{
			if (!TryGetChangedTheme(e, ref _appliedTheme))
				return;

			Apply(false);
		}

		/// <summary>
		/// Returns true when <paramref name="e"/> reports an app theme different from <paramref name="appliedTheme"/>,
		/// and updates <paramref name="appliedTheme"/>.
		/// </summary>
		internal static bool TryGetChangedTheme(ResourcesChangedEventArgs e, ref AppTheme appliedTheme)
		{
			if (e == ResourcesChangedEventArgs.StyleSheets || e.IsRemoval)
				return false;

			// A parent change doesn't list its keys unless asked; building them would allocate the full key set.
			if (e is ResourceScopeChangedEventArgs scopeChanged ? !scopeChanged.Reaches(AppThemeResource) : !ContainsAppThemeResource(e.Keys))
				return false;

			return TryUpdateTheme(e.Resolver(AppThemeResource), ref appliedTheme);
		}

		internal static bool TryUpdateTheme(object resolvedTheme, ref AppTheme appliedTheme)
		{
			if (resolvedTheme is not AppTheme theme || theme == appliedTheme)
				return false;

			appliedTheme = theme;
			return true;
		}

		/// <summary>
		/// True when no theme value needs per-target tracking: none is a <see cref="DynamicResource"/> or a binding.
		/// </summary>
		internal bool HasOnlyConstantValues =>
			IsConstant(Light) && IsConstant(Dark) && IsConstant(Default);

		static bool IsConstant(object value) => value is not DynamicResource and not BindingBase;

		internal static bool ContainsAppThemeResource(IEnumerable<string> keys)
		{
			if (keys is null)
				return false;

			if (keys is ICollection<string> collection)
				return collection.Contains(AppThemeResource);

			foreach (var key in keys)
			{
				if (string.Equals(key, AppThemeResource, StringComparison.Ordinal))
					return true;
			}

			return false;
		}

		void OnRequestedThemeChanged(object sender, AppThemeChangedEventArgs e)
			=> ApplyCore(true);

		void ApplyCore(bool dispatch = false)
		{
			if (!TryGetTarget(out var target))
				return;

			if (dispatch)
				ApplyWithDispatch(target);
			else
				SetValue(target);
		}

		void ApplyWithDispatch(BindableObject target)
		{
			// Keep the captured target in a separate method so synchronous applies don't allocate a closure.
			target.Dispatcher.DispatchIfRequired(() => SetValue(target));
		}

		void SetValue(BindableObject target)
			=> ApplyValue(target, _targetProperty, specificity);

		/// <summary>Sets the value for the target's current theme on <paramref name="property"/> at <paramref name="specificity"/>.</summary>
		internal void ApplyValue(BindableObject target, BindableProperty property, SetterSpecificity specificity, bool fromDynamicResource = false)
		{
			var value = GetValue(target);
			if (value is DynamicResource dynamicResource)
				target.SetDynamicResource(property, dynamicResource.Key, specificity);
			else
			{
				// Keyed bindings keep XAML strings, as their target type is only known when applied.
				if (fromDynamicResource && value is string text && property.ReturnType != typeof(string))
				{
					var converted = text.ConvertTo(property.ReturnType, (Func<MemberInfo>)null, null, out var exception);
					if (exception is null)
						value = converted;
				}

				if (!BindingExpressionHelper.TryConvert(ref value, property, property.ReturnType, true))
				{
					if (RuntimeFeature.EnableMauiDiagnostics)
						BindingDiagnostics.SendBindingFailure(this, null, target, property, "AppThemeBinding", BindingExpression.CannotConvertTypeErrorMessage, value, property.ReturnType);
					return;
				}
				// A value that comes from a dynamic resource must keep that resource registered, like any other resource value.
				var flags = fromDynamicResource
					? Internals.SetValueFlags.ClearOneWayBindings | Internals.SetValueFlags.ClearTwoWayBindings
					: Internals.SetValueFlags.ClearDynamicResource;
				target.SetValueCore(property, value, flags, BindableObject.SetValuePrivateFlags.Default | BindableObject.SetValuePrivateFlags.Converted, specificity);
			}
		}

		object _light;
		object _dark;
		bool _isLightSet;
		bool _isDarkSet;

		public object Light
		{
			get => _light;
			set
			{
				_light = value;
				_isLightSet = true;
				Version++;
			}
		}

		public object Dark
		{
			get => _dark;
			set
			{
				_dark = value;
				_isDarkSet = true;
				Version++;
			}
		}

		public object Default
		{
			get => _default;
			set
			{
				_default = value;
				Version++;
			}
		}

		object _default;

		/// <summary>Incremented whenever a theme value changes, so shared snapshots can detect edits.</summary>
		internal int Version { get; private set; }

		// Ideally this will get reworked to not use `Application.Current` at all
		// https://github.com/dotnet/maui/issues/8713
		// But I'm going with a simple nudge for now so that we can get our 
		// device tests back to a working state and address issues
		// of the more crashing variety
		object GetValue(BindableObject target)
		{
			Application app;

			if (target is VisualElement ve &&
				ve?.Window?.Parent is Application a)
			{
				app = a;
			}
			else
			{
				app = Application.Current;
			}

			AppTheme appTheme;
			if (app == null)
				appTheme = AppInfo.RequestedTheme;
			else
				appTheme = app.RequestedTheme;

			return appTheme switch
			{
				AppTheme.Dark => _isDarkSet ? Dark : Default,
				_ => _isLightSet ? Light : Default,
			};
		}
	}
}
