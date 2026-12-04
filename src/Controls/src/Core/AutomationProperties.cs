#nullable disable
using System;

namespace Microsoft.Maui.Controls
{
	/// <summary>Contains both abbreviated and detailed UI information that is supplied to accessibility services.</summary>
	public class AutomationProperties
	{
		internal static readonly BindableProperty LegacyHelpTextProperty = BindableProperty.Create("HelpText", typeof(string), typeof(AutomationProperties), default(string));

		internal static readonly BindableProperty LegacyLabeledByProperty = BindableProperty.Create("LabeledBy", typeof(VisualElement), typeof(AutomationProperties), default(VisualElement));

		internal static readonly BindableProperty LegacyNameProperty = BindableProperty.Create("Name", typeof(string), typeof(AutomationProperties), default(string));

		/// <summary>Bindable property for <c>HelpText</c>.</summary>
		[Obsolete("Use SemanticProperties.Hint instead. See the conceptual docs about accessibility for more information. See https://github.com/dotnet/maui/issues/41007", error: true)]
		public static readonly BindableProperty HelpTextProperty = BindableProperty<string>.CreateCompatible("HelpText", typeof(AutomationProperties), default(string));

		/// <summary>Bindable property for <c>IsInAccessibleTree</c>.</summary>
		public static readonly BindableProperty IsInAccessibleTreeProperty = BindableProperty<bool?>.CreateCompatible("IsInAccessibleTree", typeof(AutomationProperties), default);

		/// <summary>Bindable property for <c>ExcludedWithChildren</c>.</summary>
		public static readonly BindableProperty ExcludedWithChildrenProperty = BindableProperty<bool?>.CreateCompatible("ExcludedWithChildren", typeof(AutomationProperties), default);

		/// <summary>Bindable property for <c>LabeledBy</c>.</summary>
		[Obsolete("Use a SemanticProperties.Description binding instead. See the conceptual docs about accessibility for more information. See https://github.com/dotnet/maui/issues/41007", error: true)]
		public static readonly BindableProperty LabeledByProperty = BindableProperty<VisualElement>.CreateCompatible("LabeledBy", typeof(AutomationProperties), default(VisualElement));

		/// <summary>Bindable property for <c>Name</c>.</summary>
		[Obsolete("Use SemanticProperties.Description instead. See the conceptual docs about accessibility for more information. See https://github.com/dotnet/maui/issues/41007", error: true)]
		public static readonly BindableProperty NameProperty = BindableProperty<string>.CreateCompatible("Name", typeof(AutomationProperties), default(string));

		/// <summary>Returns the help text, if any, for the bindable object.</summary>
		/// <param name="bindable">The bindable object whose help text to get.</param>
		[Obsolete("Use SemanticProperties.Hint instead. See the conceptual docs about accessibility for more information. See https://github.com/dotnet/maui/issues/41007", error: true)]
		public static string GetHelpText(BindableObject bindable)
		{
			return (string)bindable.GetValue(LegacyHelpTextProperty);
		}

		/// <summary>Gets a nullable Boolean value that tells whether the bindable object is available to the accessibility system.</summary>
		/// <param name="bindable">The bindable object whose status to check.</param>
		/// <returns><see langword="true"/> if <paramref name="bindable"/> is available to the accessibility system. <see langword="false"/> or <see langword="null"/> if it is not.</returns>
		public static bool? GetIsInAccessibleTree(BindableObject bindable)
		{
			return bindable.GetValue((BindableProperty<bool?>)IsInAccessibleTreeProperty);
		}

		public static bool? GetExcludedWithChildren(BindableObject bindable)
		{
			return bindable.GetValue((BindableProperty<bool?>)ExcludedWithChildrenProperty);
		}

		/// <summary>Returns the element that labels <paramref name="bindable"/>, if <paramref name="bindable"/> does not label itself and if another element describes it in the UI.</summary>
		/// <param name="bindable">The object whose label to find.</param>
		/// <returns>The element that labels <paramref name="bindable"/>, if present.</returns>
		[Obsolete("Use a SemanticProperties.Description binding instead. See the conceptual docs about accessibility for more information. See https://github.com/dotnet/maui/issues/41007", error: true)]
		[System.ComponentModel.TypeConverter(typeof(ReferenceTypeConverter))]
		public static VisualElement GetLabeledBy(BindableObject bindable)
		{
			return (VisualElement)bindable.GetValue(LegacyLabeledByProperty);
		}

		/// <summary>Returns the short, developer-specified, introductory name of the element, such as "Progress Indicator" or "Button".</summary>
		/// <param name="bindable">The object whose name to get.</param>
		/// <returns>The short, introdctory name of the element.</returns>
		[Obsolete("Use SemanticProperties.Description instead. See the conceptual docs about accessibility for more information. See https://github.com/dotnet/maui/issues/41007", error: true)]
		public static string GetName(BindableObject bindable)
		{
			return (string)bindable.GetValue(LegacyNameProperty);
		}

		/// <summary>Sets the help text for <paramref name="bindable"/>.</summary>
		/// <param name="bindable">The object whose help text to set.</param>
		/// <param name="value">The new help text value.</param>
		[Obsolete("Use SemanticProperties.Hint instead. See the conceptual docs about accessibility for more information. See https://github.com/dotnet/maui/issues/41007", error: true)]
		public static void SetHelpText(BindableObject bindable, string value)
		{
			bindable.SetValue(LegacyHelpTextProperty, value);
		}

		/// <summary>Sets a Boolean value that tells whether the bindable object is available to the accessibility system.</summary>
		/// <param name="bindable">The object ot add or remove from the accessibility system.</param>
		/// <param name="value"><see langword="true"/> to make <paramref name="bindable"/> visible to the accessibility system. <see langword="false"/> to remove it from the system.</param>
		public static void SetIsInAccessibleTree(BindableObject bindable, bool? value)
		{
			bindable.SetValue((BindableProperty<bool?>)IsInAccessibleTreeProperty, value);
		}

		public static void SetExcludedWithChildren(BindableObject bindable, bool? value)
		{
			bindable.SetValue((BindableProperty<bool?>)ExcludedWithChildrenProperty, value);
		}

		/// <summary>Sets another element, such as a <see cref="Microsoft.Maui.Controls.Label"/> as the label for <paramref name="bindable"/>.</summary>
		/// <param name="bindable">The object whose label to set.</param>
		/// <param name="value">The visual element that will name <paramref name="bindable"/>, or <see langword="null"/> to make <paramref name="bindable"/> its own label.</param>
		[Obsolete("Use a SemanticProperties.Description binding instead. See the conceptual docs about accessibility for more information. See https://github.com/dotnet/maui/issues/41007", error: true)]
		public static void SetLabeledBy(BindableObject bindable, VisualElement value)
		{
			bindable.SetValue(LegacyLabeledByProperty, value);
		}

		/// <summary>Sets the short, developer-specified, introductory name of the element, such as "Progress Indicator" or "Button".</summary>
		/// <param name="bindable">The object whose name to set.</param>
		/// <param name="value">The new name.</param>
		[Obsolete("Use SemanticProperties.Description instead. See the conceptual docs about accessibility for more information. See https://github.com/dotnet/maui/issues/41007", error: true)]
		public static void SetName(BindableObject bindable, string value)
		{
			bindable.SetValue(LegacyNameProperty, value);
		}
	}
}
