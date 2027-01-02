using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.StyleSheets;

namespace Microsoft.Maui.Controls
{
	/// <summary>Represents an <see cref="Element"/> with base functionality for styling. Does not necessarily render on screen.</summary>
	public abstract class StyleableElement : Element, IStyleSelectable
	{
		/// <summary>Bindable property for <see cref="Style"/>.</summary>
		[BindableProperty<Style>]
		public static readonly BindableProperty StyleProperty =
			BindableProperty<Style?>.CreateCompatible(nameof(Style), typeof(StyleableElement), default(Style),
				propertyChanged: (bindable, oldvalue, newvalue) => ((StyleableElement)bindable).MergedStyle.Style = newvalue);

		// Created on first use: most elements never get an explicit, implicit or class style.
		internal MergedStyle? _mergedStyle;

		internal MergedStyle MergedStyle => _mergedStyle ??= new MergedStyle(this);

		public StyleableElement()
		{
			MergedStyle.RegisterImplicitStyles(this);
		}

		/// <summary>Gets or sets the unique <see cref="Style"/> for this element.</summary>
		public Style? Style
		{
			get { return GetValue((BindableProperty<Style?>)StyleProperty); }
			set { SetValue((BindableProperty<Style?>)StyleProperty, value); }
		}

		/// <summary>Gets or sets the style classes for the element.</summary>
		/// <remarks>
		///		<para>Equiavalent to <see cref="@class"/>.</para>
		///		<para>Style classes enable multiple styles to be applied to a control, without resorting to style inheritance.</para>
		/// </remarks>
		/// <seealso href="https://learn.microsoft.com/dotnet/maui/user-interface/styles/xaml?view=net-maui-8.0#style-classes">Conceptual documentation on style classes</seealso>
		[System.ComponentModel.TypeConverter(typeof(ListStringTypeConverter))]
		public IList<string> StyleClass
		{
			get => @class;
			set => @class = value;
		}

		/// <summary>Gets or sets the style classes for the element.</summary>
		/// <remarks>
		///		<para>Equiavalent to <see cref="StyleClass"/>.</para>
		///		<para>Style classes enable multiple styles to be applied to a control, without resorting to style inheritance.</para>
		/// </remarks>
		/// <seealso href="https://learn.microsoft.com/dotnet/maui/user-interface/styles/xaml?view=net-maui-8.0#style-classes">Conceptual documentation on style classes</seealso>
		[System.ComponentModel.TypeConverter(typeof(ListStringTypeConverter))]
		public IList<string> @class
		{
			get => _mergedStyle?.StyleClass!;
			set
			{
				if (value is not null || _mergedStyle is not null)
					MergedStyle.StyleClass = value;
			}
		}

		IList<string> IStyleSelectable.Classes => StyleClass;

		/// <summary>
		/// Forces unapply and reapply of the current merged style.
		/// This method is intended for infrastructure use (e.g., Hot Reload) and should not be used in application code.
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void InvalidateStyle() => _mergedStyle?.Reapply();
	}
}
