#nullable disable
namespace Microsoft.Maui.Controls
{
	static class CornerElement
	{
		/// <summary>Bindable property for <see cref="CornerRadius"/>.</summary>
		[BindableProperty<CornerRadius>]
		public static readonly BindableProperty CornerRadiusProperty =
			BindableProperty<CornerRadius>.CreateCompatible(nameof(CornerRadius), typeof(ICornerElement), default(CornerRadius));
	}
}