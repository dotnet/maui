using System;
using System.Collections.Generic;
using Xunit;

namespace Microsoft.Maui.UnitTests
{
	[Category(TestCategory.Core, TestCategory.PropertyMapping)]
	public class PropertyMapperOverrideDetectionTests
	{
		public static IEnumerable<object[]> Mappers() =>
		[
			[new PropertyMapper<IView, IViewHandler>(), false],
			[new PropertyMapper<IView>(), false],
			[new PlainGenericMapper(), false],
			[new OverridingGenericMapper(), true],
			[new DerivedFromOverridingGenericMapper(), true],
			[new SealedOverridingGenericMapper(), true],
			[new PlainDirectMapper(), false],
			[new OverridingDirectMapper(), true],
		];

		[Theory]
		[MemberData(nameof(Mappers))]
		public void DetectsOnlyOverridesOfGetProperty(PropertyMapper mapper, bool expected)
		{
			Assert.Equal(expected, mapper.OverridesGetProperty);
		}

		class PlainGenericMapper : PropertyMapper<IView, IViewHandler> { }

		class OverridingGenericMapper : PropertyMapper<IView, IViewHandler>
		{
			public override Action<IElementHandler, IElement> GetProperty(string key) => base.GetProperty(key);
		}

		class DerivedFromOverridingGenericMapper : OverridingGenericMapper { }

		sealed class SealedOverridingGenericMapper : PropertyMapper<IView, IViewHandler>
		{
			public override Action<IElementHandler, IElement> GetProperty(string key) => base.GetProperty(key);
		}

		class PlainDirectMapper : PropertyMapper { }

		class OverridingDirectMapper : PropertyMapper
		{
			public override Action<IElementHandler, IElement> GetProperty(string key) => base.GetProperty(key);
		}
	}
}
