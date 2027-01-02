namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal static class ItemViewType
	{
		public const int TextItem = 41;
		public const int TemplatedItem = 42;
		public const int Header = 43;
		public const int Footer = 44;
		public const int GroupHeader = 45;
		public const int GroupFooter = 46;
		public const int RebindableFooter = 47;

		internal static bool IsFooter(int viewType) => viewType is Footer or RebindableFooter;
	}
}
