using Microsoft.Maui.ApplicationModel.Communication;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	[Category("Email")]
	public class EmailIntent_Tests
	{
		[Theory]
		[InlineData("Research & development + planning", "A line with +, &, # and café\nSecond line")]
		[InlineData("", "")]
		public void PlainTextIntentIncludesMailtoParameters(string subject, string body)
		{
			var message = new EmailMessage(subject, body, "alice@example.com");
			using var intent = EmailImplementation.CreateIntent(message);
			var parameters = System.Web.HttpUtility.ParseQueryString(new System.Uri(intent.DataString).Query);

			Assert.Equal(global::Android.Content.Intent.ActionSendto, intent.Action);
			Assert.Equal(subject, parameters["subject"] ?? string.Empty);
			Assert.Equal(body, parameters["body"] ?? string.Empty);
			Assert.Equal("alice@example.com", parameters["to"]);
		}

		[Fact]
		public void HtmlIntentKeepsFormattedTextExtras()
		{
			var message = new EmailMessage { Subject = "HTML", Body = "<b>Formatted body</b>", BodyFormat = EmailBodyFormat.Html };
			using var intent = EmailImplementation.CreateIntent(message);

			Assert.Equal("mailto:", intent.DataString);
			Assert.Equal("HTML", intent.GetStringExtra(global::Android.Content.Intent.ExtraSubject));
			Assert.Equal("Formatted body", intent.GetCharSequenceExtra(global::Android.Content.Intent.ExtraText)?.ToString());
		}
	}
}
