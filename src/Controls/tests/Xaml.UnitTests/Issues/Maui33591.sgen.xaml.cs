using System;
using Microsoft.Maui.Controls.Core.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public sealed class Maui33591EventTarget : View
{
	public int EventCount { get; set; }

	public void Raise()
		=> Raised?.Invoke(this, EventArgs.Empty);

	public event EventHandler Raised;
}

public sealed class Maui33591EventAction : TriggerAction<Maui33591EventTarget>
{
	protected override void Invoke(Maui33591EventTarget sender)
		=> sender.EventCount++;
}

public partial class Maui33591 : ContentPage
{
	public Maui33591() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : IDisposable
	{
		public Tests()
		{
			Application.Current = new MockApplication
			{
				Resources = new ResourceDictionary()
			};
		}

		public void Dispose() => Application.ClearCurrent();

		[Fact]
		internal void SourceGeneratedImplicitStyleEventTriggerFiresOnce()
		{
			var page = new Maui33591(XamlInflator.SourceGen);
			var style = Assert.IsType<Style>(page.Resources["EventTriggerStyle"]);
			Application.Current.Resources.Add(style);
			var target = new Maui33591EventTarget();

			target.Raise();

			Assert.Equal(1, target.EventCount);
		}
	}
}
