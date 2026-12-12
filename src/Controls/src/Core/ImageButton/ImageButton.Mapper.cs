namespace Microsoft.Maui.Controls
{
	public partial class ImageButton
	{
		internal new static void RemapForControls()
		{
#if ANDROID
			PropertyMapper.RegisterFrameworkMappings(ImageButtonHandler.Mapper, static mapper =>
			{
				mapper.ReplaceMapping<ImageButton, IImageButtonHandler>(PlatformConfiguration.AndroidSpecific.ImageButton.RippleColorProperty.PropertyName, MapRippleColor);
				mapper.AppendToMapping<ImageButton, IImageButtonHandler>(nameof(Background), MapRippleColor);
			});
#endif
		}
	}
}
