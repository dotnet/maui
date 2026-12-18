using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Microsoft.Maui.Controls.SourceGen;

/// <summary>
/// Resolves the default binding mode of a BindableProperty at compile time, when it can be determined reliably.
/// </summary>
static class BindablePropertyDefaultBindingMode
{
	const string ControlsAssemblyName = "Microsoft.Maui.Controls";

	// BindableProperties of Microsoft.Maui.Controls whose default binding mode lets the target update the source.
	// Initializers of referenced assemblies aren't available to the generator, so they're listed here.
	// Keys are "<namespace>.<metadata type name>.<field name>", with '+' separating nested types.
	// BindablePropertyDefaultBindingModeTests verifies this table against the runtime values.
	internal static readonly IReadOnlyDictionary<string, string> KnownControlsDefaultModes = new Dictionary<string, string>
	{
		{ "Microsoft.Maui.Controls.BaseShellItem.IsCheckedProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.BaseShellItem.WindowProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.BottomSheet.SelectedDetentProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.Button.IsPressedProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.CarouselView.CurrentItemProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.CarouselView.IsDraggingProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.CarouselView.PositionProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.CarouselView.VisibleViewsProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.CheckBox.IsCheckedProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.CompressedLayout.HeadlessOffsetProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.ContentButton.IsPressedProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.DatePicker.DateProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.DatePicker.IsOpenProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.Editor.TextProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.Entry.TextProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.EntryCell.TextProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.Image.IsLoadingProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.Image.LoadingStateProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.ImageButton.IsLoadingProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.ImageButton.IsPressedProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.IndicatorView.PositionProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.InputView.TextProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.ListView.IsRefreshingProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.ListView.SelectedItemProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.LongPressGestureRecognizer.StateProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.MultiPage`1.SelectedItemProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.NavigableElement.NavigationProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.NavigationPage.CurrentPageProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.NavigationPage.RootPageProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.Picker.IsOpenProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.Picker.SelectedIndexProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.Picker.SelectedItemProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.Page.SafeAreaInsetsProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.RadioButton.IsCheckedProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.RadioButtonGroup.SelectedValueProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.RefreshView.IsRefreshingProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.ScrollView.ContentSizeProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.ScrollView.ScrollXProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.ScrollView.ScrollYProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.SearchBar.TextProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.SearchHandler.IsFocusedProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.SearchHandler.QueryProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.SearchHandler.SelectedItemProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.SelectableItemsView.SelectedItemProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.Shell.CurrentItemProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.Shell.CurrentStateProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.Shell.FlyoutIsPresentedProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.Shell.ItemsProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.ShellContent.MenuItemsProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.ShellItem.CurrentItemProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.ShellItem.ItemsProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.ShellSection.CurrentItemProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.ShellSection.ItemsProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.Slider.ValueProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.Stepper.ValueProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.StructuredItemsView.IsAnchoredProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.Switch.IsToggledProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.SwitchCell.OnProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.TimePicker.IsOpenProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.TimePicker.TimeProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.TriStateCheckbox.IsCheckedProperty", "TwoWay" },
		{ "Microsoft.Maui.Controls.VisualElement.BehaviorsProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.VisualElement.HeightProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.VisualElement.IsFocusedProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.VisualElement.NavigationProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.VisualElement.TriggersProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.VisualElement.WidthProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.VisualElement.WindowProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.VisualElement.XProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.VisualElement.YProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.WebView.CanGoBackProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.WebView.CanGoForwardProperty", "OneWayToSource" },
		{ "Microsoft.Maui.Controls.Window.IsActivatedProperty", "OneWayToSource" },
	};

	/// <summary>
	/// Returns "TwoWay" or "OneWayToSource" when the default binding mode of <paramref name="bindableProperty"/> is known
	/// to update the source, "OneWay" or "OneTime" when it's known not to, and null when it can't be determined.
	/// </summary>
	public static string? Get(IFieldSymbol bindableProperty, SourceGenContext context)
	{
		if (bindableProperty.ContainingAssembly?.Name == ControlsAssemblyName)
			return KnownControlsDefaultModes.TryGetValue(GetKey(bindableProperty), out var mode) ? mode : "OneWay";

		return GetFromSource(bindableProperty, context.Compilation, depth: 0);
	}

	internal static string GetKey(IFieldSymbol field)
	{
		var type = field.ContainingType.OriginalDefinition;
		var typeName = type.MetadataName;
		for (var containing = type.ContainingType; containing is not null; containing = containing.ContainingType)
			typeName = $"{containing.MetadataName}+{typeName}";
		for (var ns = type.ContainingNamespace; ns is { IsGlobalNamespace: false }; ns = ns.ContainingNamespace)
			typeName = $"{ns.Name}.{typeName}";
		return $"{typeName}.{field.Name}";
	}

	static string? GetFromSource(IFieldSymbol field, Compilation compilation, int depth)
	{
		if (depth > 1 || field.DeclaringSyntaxReferences.Length != 1)
			return null;

		if (field.DeclaringSyntaxReferences[0].GetSyntax(CancellationToken.None) is not VariableDeclaratorSyntax { Initializer.Value: { } initializer })
			return null;

		// Compilation references can expose syntax that belongs to a different project.
		if (!compilation.ContainsSyntaxTree(initializer.SyntaxTree))
			return null;

		var operation = compilation.GetSemanticModel(initializer.SyntaxTree).GetOperation(initializer, CancellationToken.None);
		while (operation is IConversionOperation conversion)
			operation = conversion.Operand;

		switch (operation)
		{
			// XProperty = XPropertyKey.BindableProperty
			case IPropertyReferenceOperation { Property.Name: "BindableProperty", Instance: IFieldReferenceOperation keyField }
				when keyField.Field.Type.ToFQDisplayString() == "global::Microsoft.Maui.Controls.BindablePropertyKey":
				return GetFromSource(keyField.Field, compilation, depth + 1);

			// BindableProperty.Create(...), CreateAttached(...), CreateReadOnly(...), CreateAttachedReadOnly(...)
			case IInvocationOperation invocation
				when invocation.TargetMethod.ContainingType.ToFQDisplayString() == "global::Microsoft.Maui.Controls.BindableProperty"
					&& invocation.TargetMethod.Name.StartsWith("Create", System.StringComparison.Ordinal):
				var argument = invocation.Arguments.FirstOrDefault(a => a.Parameter?.Name == "defaultBindingMode");
				if (argument?.Value.ConstantValue is not { HasValue: true, Value: int value })
					return null;
				return value switch
				{
					// Values of Microsoft.Maui.Controls.BindingMode
					1 => "TwoWay",
					2 => "OneWay",
					3 => "OneWayToSource",
					4 => "OneTime",
					_ => null,
				};

			default:
				return null;
		}
	}
}
