using Xunit;
using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ThemeTargetTests : BaseTestFixture
	{
		[Fact, Category(TestCategory.Memory)]
		public async Task RetainedBindingDoesNotKeepLabelAlive()
		{
			var binding = new AppThemeBinding { Light = "Light", Dark = "Dark" };
			var reference = BindLabel(binding);
			await TestHelpers.Collect();
			Assert.False(reference.IsAlive);
			GC.KeepAlive(binding);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference BindLabel(AppThemeBinding binding)
		{
			var label = new Label();
			label.SetBinding(Label.TextProperty, binding);
			return new WeakReference(label);
		}
	}
}
