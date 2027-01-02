#nullable disable
namespace Microsoft.Maui.Controls.PlatformConfiguration.TizenSpecific
{
	using Microsoft.Maui.Graphics;
	using FormsElement = Maui.Controls.Image;

	/// <summary>Provides access to the blend color for images on the Tizen platform.</summary>
	public static class Image
	{
		/// <summary>Bindable property for attached property <c>BlendColor</c>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty BlendColorProperty = BindableProperty<Color>.CreateCompatible("BlendColor", typeof(FormsElement), null);

		/// <summary>Bindable property for attached property <c>File</c>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty FileProperty = BindableProperty<string>.CreateCompatible("File", typeof(FormsElement), default(string));

		/// <summary>Gets the blend color for the image.</summary>
		/// <param name="element">The image element whose blend color to get.</param>
		/// <returns>The blend color.</returns>
		public static Color GetBlendColor(BindableObject element)
		{
			return element.GetValue((BindableProperty<Color>)BlendColorProperty);
		}

		/// <summary>Sets the blend color for the image.</summary>
		/// <param name="element">The image element whose blend color to set.</param>
		/// <param name="color">The blend color.</param>
		public static void SetBlendColor(BindableObject element, Color color)
		{
			element.SetValue((BindableProperty<Color>)BlendColorProperty, color);
		}

		/// <summary>Gets the blend color for the image.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <returns>The blend color.</returns>
		public static Color GetBlendColor(this IPlatformElementConfiguration<Tizen, FormsElement> config)
		{
			return GetBlendColor(config.Element);
		}

		/// <summary>Sets the blend color for the image.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <param name="color">The blend color.</param>
		/// <returns>The updated platform configuration.</returns>
		public static IPlatformElementConfiguration<Tizen, FormsElement> SetBlendColor(this IPlatformElementConfiguration<Tizen, FormsElement> config, Color color)
		{
			SetBlendColor(config.Element, color);
			return config;
		}

		/// <summary>Gets the file path for the image.</summary>
		/// <param name="element">The image element whose file path to get.</param>
		/// <returns>The file path.</returns>
		public static string GetFile(BindableObject element)
		{
			return element.GetValue((BindableProperty<string>)FileProperty);
		}

		/// <summary>Sets the file path for the image.</summary>
		/// <param name="element">The image element whose file path to set.</param>
		/// <param name="file">The file path.</param>
		public static void SetFile(BindableObject element, string file)
		{
			element.SetValue((BindableProperty<string>)FileProperty, file);
		}

		/// <summary>Gets the file path for the image.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <returns>The file path.</returns>
		public static string GetFile(this IPlatformElementConfiguration<Tizen, FormsElement> config)
		{
			return GetFile(config.Element);
		}

		/// <summary>Sets the file path for the image.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <param name="file">The file path.</param>
		/// <returns>The updated platform configuration.</returns>
		public static IPlatformElementConfiguration<Tizen, FormsElement> SetFile(this IPlatformElementConfiguration<Tizen, FormsElement> config, string file)
		{
			SetFile(config.Element, file);
			return config;
		}
	}
}
