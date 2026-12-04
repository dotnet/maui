#nullable disable
using System;
using System.Collections.Generic;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Internals;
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
		{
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
				((IElementDefinition)_targetElement).AddResourcesChangedListener(_resourcesChangedHandler ??= OnTargetResourcesChanged);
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
			if (e == ResourcesChangedEventArgs.StyleSheets || e.IsRemoval)
				return;

			// A parent change doesn't list its keys unless asked; building them would allocate the full key set.
			if (e is ResourceScopeChangedEventArgs scopeChanged ? !scopeChanged.Reaches(AppThemeResource) : !ContainsAppThemeResource(e.Keys))
				return;

			if (e.Resolver(AppThemeResource) is not AppTheme theme || theme == _appliedTheme)
				return;

			_appliedTheme = theme;
			Apply(false);
		}

		static bool ContainsAppThemeResource(IEnumerable<string> keys)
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
		{
			var value = GetValue();
			if (value is DynamicResource dynamicResource)
			{
				if (dynamicResource.TargetConversion is { } convert)
					_targetProperty.ResourceConversion ??= convert;
				target.SetDynamicResource(_targetProperty, dynamicResource.Key, specificity);
			}
			else
			{
				if (!BindingExpressionHelper.TryConvert(ref value, _targetProperty, _targetProperty.ReturnType, true))
				{
					if (RuntimeFeature.EnableMauiDiagnostics)
						BindingDiagnostics.SendBindingFailure(this, null, target, _targetProperty, "AppThemeBinding", BindingExpression.CannotConvertTypeErrorMessage, value, _targetProperty.ReturnType);
					return;
				}
				target.SetValueCore(_targetProperty, value, Internals.SetValueFlags.ClearDynamicResource, BindableObject.SetValuePrivateFlags.Default | BindableObject.SetValuePrivateFlags.Converted, specificity);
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
			}
		}

		public object Dark
		{
			get => _dark;
			set
			{
				_dark = value;
				_isDarkSet = true;
			}
		}

		public object Default { get; set; }

		// Ideally this will get reworked to not use `Application.Current` at all
		// https://github.com/dotnet/maui/issues/8713
		// But I'm going with a simple nudge for now so that we can get our 
		// device tests back to a working state and address issues
		// of the more crashing variety
		object GetValue()
		{
			Application app;

			if (TryGetTarget(out var target) &&
				target is VisualElement ve &&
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
