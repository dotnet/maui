using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ContentPresenterTests : BaseTestFixture
	{
		[Fact]
		public void ContentAcceptsAnUntypedReplacementProperty()
		{
			var originalProperty = ContentPresenter.ContentProperty;
			try
			{
				var defaultContent = new Label();
				ContentPresenter.ContentProperty = BindableProperty.Create(
					nameof(ContentPresenter.Content), typeof(View), typeof(ContentPresenter), defaultContent);

				var presenter = new ContentPresenter();
				Assert.Same(defaultContent, presenter.Content);

				var content = new Label();
				presenter.Content = content;
				Assert.Same(content, presenter.GetValue(ContentPresenter.ContentProperty));
				Assert.Same(content, presenter.Content);
			}
			finally
			{
				ContentPresenter.ContentProperty = originalProperty;
			}
		}
	}
}
