#nullable disable
namespace Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.AppCompat
{
	using Microsoft.Maui.Controls.Internals;
	using FormsElement = Maui.Controls.Application;

	/// <summary>AppCompat application instance on Android.</summary>
	public static class Application
	{
		/// <summary>Bindable property for <see cref="SendDisappearingEventOnPause"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty SendDisappearingEventOnPauseProperty = BindableProperty<bool>.CreateCompatible(nameof(SendDisappearingEventOnPause), typeof(Application), true);

		/// <summary>Returns a Boolean value that controls whether the disappearing event is sent when the application is paused.</summary>
		/// <param name="element">The platform specific element on which to perform the operation.</param>
		/// <returns><see langword="true"/> if the disappearing event is sent when the application is paused; otherwise, <see langword="false"/>.</returns>
		public static bool GetSendDisappearingEventOnPause(BindableObject element)
		{
			return element.GetValue((BindableProperty<bool>)SendDisappearingEventOnPauseProperty);
		}

		/// <summary>Sets a Boolean value that controls whether the disappearing event is sent when the application is paused.</summary>
		/// <param name="element">The platform specific element on which to perform the operation.</param>
		/// <param name="value">The new property value to assign.</param>
		public static void SetSendDisappearingEventOnPause(BindableObject element, bool value)
		{
			element.SetValue((BindableProperty<bool>)SendDisappearingEventOnPauseProperty, value);
		}

		/// <summary>Returns a Boolean value that controls whether the disappearing event is sent when the application is paused.</summary>
		/// <param name="config">The platform specific configuration that contains the element on which to perform the operation.</param>
		/// <returns><see langword="true"/> if the disappearing event is sent when the application is paused; otherwise, <see langword="false"/>.</returns>
		public static bool GetSendDisappearingEventOnPause(this IPlatformElementConfiguration<Android, FormsElement> config)
		{
			return GetSendDisappearingEventOnPause(config.Element);
		}

		/// <summary>Sets a Boolean value that controls whether the disappearing event is sent when the application is paused.</summary>
		/// <param name="config">The platform specific configuration that contains the element on which to perform the operation.</param>
		/// <param name="value">The new property value to assign.</param>
		public static IPlatformElementConfiguration<Android, FormsElement> SendDisappearingEventOnPause(this IPlatformElementConfiguration<Android, FormsElement> config, bool value)
		{
			SetSendDisappearingEventOnPause(config.Element, value);
			return config;
		}

		/// <summary>Bindable property for <see cref="SendAppearingEventOnResume"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty SendAppearingEventOnResumeProperty = BindableProperty<bool>.CreateCompatible(nameof(SendAppearingEventOnResume), typeof(Application), true);

		/// <summary>Returns a Boolean value that controls whether the appearing event is sent when the application resumes.</summary>
		/// <param name="element">The platform specific element on which to perform the operation.</param>
		/// <returns><see langword="true"/> if the appearing event is sent when the application resumes; otherwise, <see langword="false"/>.</returns>
		public static bool GetSendAppearingEventOnResume(BindableObject element)
		{
			return element.GetValue((BindableProperty<bool>)SendAppearingEventOnResumeProperty);
		}

		/// <summary>Sets a Boolean value that controls whether the appearing event is sent when the application resumes.</summary>
		/// <param name="element">The platform specific element on which to perform the operation.</param>
		/// <param name="value">The new property value to assign.</param>
		public static void SetSendAppearingEventOnResume(BindableObject element, bool value)
		{
			element.SetValue((BindableProperty<bool>)SendAppearingEventOnResumeProperty, value);
		}

		/// <summary>Returns a Boolean value that controls whether the appearing event is sent when the application resumes.</summary>
		/// <param name="config">The platform specific configuration that contains the element on which to perform the operation.</param>
		/// <returns><see langword="true"/> if the appearing event is sent when the application resumes; otherwise, <see langword="false"/>.</returns>
		public static bool GetSendAppearingEventOnResume(this IPlatformElementConfiguration<Android, FormsElement> config)
		{
			return GetSendAppearingEventOnResume(config.Element);
		}

		/// <summary>Sets a value that controls whether the appearing event is sent when the application resumes.</summary>
		/// <param name="config">The platform specific configuration that contains the element on which to perform the operation.</param>
		/// <param name="value">The new property value to assign.</param>
		public static IPlatformElementConfiguration<Android, FormsElement> SendAppearingEventOnResume(this IPlatformElementConfiguration<Android, FormsElement> config, bool value)
		{
			SetSendAppearingEventOnResume(config.Element, value);
			return config;
		}

		/// <summary>Bindable property for <see cref="ShouldPreserveKeyboardOnResume"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty ShouldPreserveKeyboardOnResumeProperty = BindableProperty<bool>.CreateCompatible(nameof(ShouldPreserveKeyboardOnResume), typeof(Application), false);

		/// <summary>Returns a Boolean value that controls whether the keyboard state should be preserved when the application resumes.</summary>
		/// <param name="element">The platform specific element on which to perform the operation.</param>
		/// <returns><see langword="true"/> if the keyboard state should be preserved when the application resumes; otherwise, <see langword="false"/>.</returns>
		public static bool GetShouldPreserveKeyboardOnResume(BindableObject element)
		{
			return element.GetValue((BindableProperty<bool>)ShouldPreserveKeyboardOnResumeProperty);
		}

		/// <summary>Sets a Boolean value that controls whether the keyboard state should be preserved when the application resumes.</summary>
		/// <param name="element">The platform specific element on which to perform the operation.</param>
		/// <param name="value">The new property value to assign.</param>
		public static void SetShouldPreserveKeyboardOnResume(BindableObject element, bool value)
		{
			element.SetValue((BindableProperty<bool>)ShouldPreserveKeyboardOnResumeProperty, value);
		}

		/// <summary>Returns a Boolean value that controls whether the keyboard state should be preserved when the application resumes.</summary>
		/// <param name="config">The platform specific configuration that contains the element on which to perform the operation.</param>
		/// <returns><see langword="true"/> if the keyboard state should be preserved when the application resumes; otherwise, <see langword="false"/>.</returns>
		public static bool GetShouldPreserveKeyboardOnResume(this IPlatformElementConfiguration<Android, FormsElement> config)
		{
			return GetShouldPreserveKeyboardOnResume(config.Element);
		}

		/// <summary>Sets a Boolean value that controls whether the keyboard state should be preserved when the application resumes.</summary>
		/// <param name="config">The platform specific configuration that contains the element on which to perform the operation.</param>
		/// <param name="value">The new property value to assign.</param>
		public static IPlatformElementConfiguration<Android, FormsElement> ShouldPreserveKeyboardOnResume(this IPlatformElementConfiguration<Android, FormsElement> config, bool value)
		{
			SetShouldPreserveKeyboardOnResume(config.Element, value);
			return config;
		}
	}
}
