#nullable disable
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Android.Views;
using Android.Widget;
using AMenuItemCompat = AndroidX.Core.View.MenuItemCompat;
using AToolbar = AndroidX.AppCompat.Widget.Toolbar;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Platform
{
	internal static class AutomationPropertiesProvider
	{
		static readonly ConditionalWeakTable<IMenuItem, MenuDescription> s_menuDescriptions = new();

		sealed class MenuDescription(string original, string applied)
		{
			public string Original = original;
			public string Applied = applied;
		}

		static readonly string s_defaultDrawerId = "drawer";
		static readonly string s_defaultDrawerIdOpenSuffix = "_open";
		static readonly string s_defaultDrawerIdCloseSuffix = "_close";

		internal static void GetDrawerAccessibilityResources(global::Android.Content.Context context, FlyoutPage page, out int resourceIdOpen, out int resourceIdClose)
		{
			resourceIdOpen = 0;
			resourceIdClose = 0;
			if (page == null)
				return;

			var automationIdParent = s_defaultDrawerId;
			var icon = page.Flyout?.IconImageSource;
			if (icon != null && !icon.IsEmpty)
				automationIdParent = page.Flyout.IconImageSource.AutomationId;
			else if (!string.IsNullOrEmpty(page.AutomationId))
				automationIdParent = page.AutomationId;

			resourceIdOpen = context.Resources.GetIdentifier($"{automationIdParent}{s_defaultDrawerIdOpenSuffix}", "string", context.ApplicationInfo.PackageName);
			resourceIdClose = context.Resources.GetIdentifier($"{automationIdParent}{s_defaultDrawerIdCloseSuffix}", "string", context.ApplicationInfo.PackageName);
		}


		public static void SetTitleOrContentDescription(this IMenuItem Control, ToolbarItem Element)
		{
			SetTitleOrContentDescription(Control, (MenuItem)Element);
		}

		public static void SetTitleOrContentDescription(this IMenuItem Control, MenuItem Element)
		{
			if (Element == null)
				return;

			var elemValue = ConcatenateNameAndHint(Element);

			if (string.IsNullOrWhiteSpace(elemValue))
				elemValue = Element.AutomationId;
			else if (!String.IsNullOrEmpty(Element.Text))
				elemValue = String.Join(". ", Element.Text, elemValue);

			if (string.IsNullOrWhiteSpace(elemValue))
			{
				if (s_menuDescriptions.TryGetValue(Control, out var previous))
				{
					if (AMenuItemCompat.GetContentDescription(Control)?.ToString() == previous.Applied)
						AMenuItemCompat.SetContentDescription(Control, previous.Original);
					s_menuDescriptions.Remove(Control);
				}
				return;
			}

			var current = AMenuItemCompat.GetContentDescription(Control)?.ToString();
			if (!s_menuDescriptions.TryGetValue(Control, out var description))
				s_menuDescriptions.Add(Control, new MenuDescription(current, elemValue));
			else
			{
				if (current != description.Applied)
					description.Original = current;
				description.Applied = elemValue;
			}
			AMenuItemCompat.SetContentDescription(Control, elemValue);
		}


		public static string SetNavigationContentDescription(this AToolbar Control, Element Element, string _defaultNavigationContentDescription = null)
		{
			if (Element == null)
				return _defaultNavigationContentDescription;

			if (_defaultNavigationContentDescription == null)
				_defaultNavigationContentDescription = Control.NavigationContentDescription;

			var elemValue = ConcatenateNameAndHint(Element);

			if (!string.IsNullOrWhiteSpace(elemValue))
				Control.NavigationContentDescription = elemValue;
			else
				Control.NavigationContentDescription = _defaultNavigationContentDescription;

			return _defaultNavigationContentDescription;
		}

		static string ConcatenateNameAndHint(Element Element)
		{
			string separator;

			var (name, hint) = GetNameAndHint(Element);

			if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(hint))
				separator = "";
			else
				separator = ". ";

			return string.Join(separator, name, hint);
		}

		internal static void SetAutomationId(AView control, Element element, string value = null)
		{
			if (!control.IsAlive() || element == null)
			{
				return;
			}

			SetAutomationId(control, element.AutomationId, value);
		}

		internal static void SetAutomationId(AView control, string automationId, string value = null)
		{
			if (!control.IsAlive())
			{
				return;
			}

			automationId = value ?? automationId;
			if (!string.IsNullOrEmpty(automationId))
			{
				control.ContentDescription = automationId;
			}
		}

		internal static void SetBasicContentDescription(
			AView control,
			BindableObject bindableObject,
			string defaultContentDescription)
		{
			if (bindableObject == null || control == null)
				return;

			string value = ConcatenateNameAndHelpText(bindableObject);

			var contentDescription = !string.IsNullOrWhiteSpace(value) ? value : defaultContentDescription;

			if (String.IsNullOrWhiteSpace(contentDescription) && bindableObject is Element element)
				contentDescription = element.AutomationId;

			control.ContentDescription = contentDescription;
		}

		internal static void SetContentDescription(
			AView control,
			BindableObject element,
			string defaultContentDescription,
			string defaultHint)
		{
			if (element == null || control == null || SetHint(control, element, defaultHint))
				return;

			SetBasicContentDescription(control, element, defaultContentDescription);
		}

		internal static void SetImportantForAccessibility(AView control, Element element)
		{
			if (element == null || control == null)
			{
				return;
			}

			bool? isInAccessibleTree = element.GetValue((BindableProperty<bool?>)AutomationProperties.IsInAccessibleTreeProperty);
			bool? excludedWithChildren = element.GetValue((BindableProperty<bool?>)AutomationProperties.ExcludedWithChildrenProperty);
			if (excludedWithChildren == true)
				control.ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
			else if (isInAccessibleTree.HasValue)
				control.ImportantForAccessibility = isInAccessibleTree.Value ? ImportantForAccessibility.Yes : ImportantForAccessibility.No;
		}

		// TODO MAUI
		// THIS probably isn't how we're going to set LabeledBy insied Maui
		internal static void SetLabeledBy(AView control, Element element)
		{
			if (element == null || control == null)
				return;

#pragma warning disable CS0618 // Type or member is obsolete
			var elemValue = (VisualElement)element.GetValue(AutomationProperties.LegacyLabeledByProperty);
#pragma warning restore CS0618 // Type or member is obsolete

			if (elemValue != null)
			{
				var id = control.Id;
				if (id == AView.NoId)
					id = control.Id = AView.GenerateViewId();

				// TODO MAUI
				// THIS probably isn't how we're going to set LabeledBy insied Maui
				//var renderer = elemValue?.GetRenderer();
				//renderer?.SetLabelFor(id);
			}
		}

		static bool SetHint(AView Control, BindableObject Element, string defaultHint)
		{
			if (Element == null || Control == null)
			{
				return false;
			}

			if (Element is Picker || Element is Button)
			{
				return false;
			}

			var textView = Control as TextView;
			if (textView == null)
			{
				return false;
			}

			// TODO: add EntryAccessibilityDelegate to Entry
			// Let the specified Placeholder take precedence, but don't set the ContentDescription (won't work anyway)
			if ((Element as Entry)?.Placeholder != null)
			{
				return true;
			}

			string value = ConcatenateNameAndHelpText(Element);

			textView.Hint = !string.IsNullOrWhiteSpace(value) ? value : defaultHint;

			return true;
		}

		internal static void AccessibilitySettingsChanged(AView control, Element element, string _defaultHint, string _defaultContentDescription)
		{
			SetHint(control, element, _defaultHint);
			SetAutomationId(control, element);
			SetContentDescription(control, element, _defaultContentDescription, _defaultHint);
			SetImportantForAccessibility(control, element);
			SetLabeledBy(control, element);
		}

		internal static void AccessibilitySettingsChanged(AView control, Element element)
		{
			string _defaultHint = String.Empty;
			string _defaultContentDescription = String.Empty;
			AccessibilitySettingsChanged(control, element, _defaultHint, _defaultContentDescription);
		}


		internal static string ConcatenateNameAndHelpText(BindableObject Element)
		{
			var (name, helpText) = GetNameAndHint(Element);

			if (string.IsNullOrWhiteSpace(name))
				return helpText;
			if (string.IsNullOrWhiteSpace(helpText))
				return name;

			return $"{name}. {helpText}";
		}

		static (string Name, string Hint) GetNameAndHint(BindableObject element)
		{
			var name = element.GetValue(AutomationProperties.LegacyNameProperty);
			var hint = element.GetValue(AutomationProperties.LegacyHelpTextProperty);
			return element is ImageSource or MenuItem or ShellContent
				? (name ?? SemanticProperties.GetDescription(element), hint ?? SemanticProperties.GetHint(element))
				: (name, hint);
		}

		internal static bool IsAccessibilityTextProperty(PropertyChangedEventArgs e) =>
			e.IsOneOf(SemanticProperties.DescriptionProperty, SemanticProperties.HintProperty,
				AutomationProperties.LegacyNameProperty, AutomationProperties.LegacyHelpTextProperty);

		internal static bool IsUnmaskedAccessibilityTextChange(BindableObject element, PropertyChangedEventArgs e) =>
			e.IsOneOf(AutomationProperties.LegacyNameProperty, AutomationProperties.LegacyHelpTextProperty) ||
			(e.Is(SemanticProperties.DescriptionProperty) && element.GetValue(AutomationProperties.LegacyNameProperty) is null) ||
			(e.Is(SemanticProperties.HintProperty) && element.GetValue(AutomationProperties.LegacyHelpTextProperty) is null);

		internal static void SetupDefaults(AView control, ref string defaultContentDescription)
		{
			string hint = null;
			SetupDefaults(control, ref defaultContentDescription, ref hint);
		}

		internal static void SetupDefaults(AView control, ref string defaultContentDescription, ref string defaultHint)
		{
			if (defaultContentDescription == null)
				defaultContentDescription = control.ContentDescription;

			if (control is TextView textView && defaultHint == null)
			{
				defaultHint = textView.Hint;
			}
		}
	}
}