using System;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ListViewScrolledTests : BaseTestFixture
	{
		[Fact]
		public void HasScrolledObserversTracksScrolledSubscribers()
		{
			var listView = new ListView();
			Assert.False(listView.HasScrolledObservers);

			EventHandler<ScrolledEventArgs> first = (_, _) => { };
			EventHandler<ScrolledEventArgs> second = (_, _) => { };
			listView.Scrolled += first;
			listView.Scrolled += second;
			Assert.True(listView.HasScrolledObservers);

			listView.Scrolled -= first;
			Assert.True(listView.HasScrolledObservers);

			listView.Scrolled -= second;
			Assert.False(listView.HasScrolledObservers);
		}

		[Fact]
		public void SendScrolledReachesSubscribersWhenObserved()
		{
			var listView = new ListView();
			ScrolledEventArgs received = null;
			listView.Scrolled += (_, args) => received = args;

			Assert.True(listView.HasScrolledObservers);
			var sent = new ScrolledEventArgs(0, 42);
			listView.SendScrolled(sent);

			Assert.Same(sent, received);
		}
	}
}
