namespace Microsoft.Maui.Graphics.Platform
{
	public class PlatformCanvasState : CanvasState
	{
		private bool _shadowed;

		internal Color FontColor { get; set; } = Colors.Black;

		public PlatformCanvasState() : base()
		{
		}

		public PlatformCanvasState(PlatformCanvasState prototype) : base(prototype)
		{
			_shadowed = prototype._shadowed;
			FontColor = prototype.FontColor;
		}

		public bool Shadowed
		{
			get => _shadowed;
			set => _shadowed = value;
		}
	}
}
