using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ShellNavigationStateTests : ShellTestBase
	{
		[Fact]
		public void LocationInitializedWithUri()
		{
			var uri = new Uri($"//test/IMPL_TEST/D_FAULT_TEST", UriKind.Relative);
			var uriState = new ShellNavigationState(uri);

			Assert.Equal("//test", uriState.Location.ToString());
			Assert.Equal("//test/IMPL_TEST/D_FAULT_TEST", uriState.FullLocation.ToString());
		}

		[Theory]
		[InlineData("//test/IMPL_TEST/D_FAULT_TEST?x=1", "//test?x=1")]
		[InlineData("//test/IMPL_TEST?x=1", "//test?x=1")]
		[InlineData("//test/IMPL_TEST/D_FAULT_TEST?url=a/b?x=1&value=%2F", "//test?url=a/b?x=1&value=%2F")]
		[InlineData("//test/IMPL_TEST/D_FAULT_TEST?", "//test?")]
		[InlineData("//test/page#frag/?x=1", "//test/page#frag/?x=1")]
		public void LocationPreservesQueryWhenTrimmingImplicitRoutes(string location, string expected)
		{
			var state = new ShellNavigationState(location);
			var uriState = new ShellNavigationState(new Uri(location, UriKind.Relative));

			Assert.Equal(expected, state.Location.OriginalString);
			Assert.Equal(expected, uriState.Location.OriginalString);
		}

		[Fact]
		public void LocationInitializedWithString()
		{
			var uri = new Uri("//test/IMPL_TEST/D_FAULT_TEST", UriKind.Relative);
			var strState = new ShellNavigationState(uri.ToString());

			Assert.Equal("//test", strState.Location.ToString());
			Assert.Equal("//test/IMPL_TEST/D_FAULT_TEST", strState.FullLocation.ToString());
		}
	}
}
