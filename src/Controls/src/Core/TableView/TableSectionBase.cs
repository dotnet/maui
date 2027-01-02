#nullable disable
using System;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Abstract base class for a section in a <see cref="TableView"/>.
	/// </summary>
#if WINDOWS
	[WinRT.GeneratedBindableCustomProperty(new[] { nameof(Title), nameof(TextColor) }, new Type[] { })]
#endif
	public abstract partial class TableSectionBase : BindableObject
	{
		/// <summary>Bindable property for <see cref="Title"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty TitleProperty = BindableProperty<string>.CreateCompatible(nameof(Title), typeof(TableSectionBase), null);
		/// <summary>Bindable property for <see cref="TextColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty TextColorProperty = BindableProperty<Color>.CreateCompatible(nameof(TextColor), typeof(TableSectionBase), null);

		/// <summary>
		/// Creates a new <see cref="TableSectionBase"/> with default values.
		/// </summary>
		protected TableSectionBase()
		{
		}

		/// <summary>
		/// Creates a new <see cref="TableSectionBase"/> with the specified title.
		/// </summary>
		protected TableSectionBase(string title)
		{
			if (title == null)
				throw new ArgumentNullException(nameof(title));

			Title = title;
		}

		/// <summary>
		/// Gets or sets the title for the section. This is a bindable property.
		/// </summary>
		public string Title
		{
			get { return GetValue((BindableProperty<string>)TitleProperty); }
			set { SetValue((BindableProperty<string>)TitleProperty, value); }
		}

		/// <summary>
		/// Gets or sets the text color for the section header. This is a bindable property.
		/// </summary>
		public Color TextColor
		{
			get { return GetValue((BindableProperty<Color>)TextColorProperty); }
			set { SetValue((BindableProperty<Color>)TextColorProperty, value); }
		}
	}
}