using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Compatibility.Platform.Android;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Compatibility)]
	[Obsolete("Exercises the retained named-size implementation for binary compatibility.")]
	public class FontNamedSizeServiceTests
	{
		[Theory]
		[InlineData(typeof(Entry))]
		[InlineData(typeof(Editor))]
		[InlineData(typeof(DerivedEntry))]
		[InlineData(typeof(DerivedEditor))]
		public void TextInputsUseEditTextDefaultSize(Type targetType)
		{
			var service = new FontNamedSizeService();
			var expected = service.GetNamedSize(NamedSize.Default, typeof(Entry), true);

			Assert.True(expected > 0);
			Assert.Equal(expected, service.GetNamedSize(NamedSize.Default, targetType, true));
			Assert.Equal(expected, service.GetNamedSize(NamedSize.Default, targetType, false));
		}
		[Theory]
		[InlineData(typeof(SearchBar))]
		[InlineData(typeof(DerivedSearchBar))]
		public void SearchBarPreservesLegacyAndModernDefaultSizes(Type targetType)
		{
			var service = new FontNamedSizeService();

			Assert.Equal(
				service.GetNamedSize(NamedSize.Default, typeof(Entry), true),
				service.GetNamedSize(NamedSize.Default, targetType, true));
			Assert.Equal(
				service.GetNamedSize(NamedSize.Medium, typeof(Label), false),
				service.GetNamedSize(NamedSize.Default, targetType, false));
		}

		class DerivedEntry : Entry { }
		class DerivedEditor : Editor { }
		class DerivedSearchBar : SearchBar { }
	}
}
