using System;

namespace Microsoft.Maui.Graphics
{
	/// <summary>
	/// Represents a method that performs drawing operations on a canvas.
	/// </summary>
	/// <param name="canvas">The canvas on which to perform drawing operations.</param>
	public delegate void DrawingCommand(ICanvas canvas);

	/// <summary>
	/// Provides a standard implementation of the <see cref="IPicture"/> interface using drawing commands.
	/// </summary>
	public class StandardPicture : IPicture
	{
		internal static readonly DrawingCommand SaveCommand = static canvas => canvas.SaveState();
		internal static readonly DrawingCommand RestoreCommand = static canvas => canvas.RestoreState();
		internal static readonly DrawingCommand ResetCommand = static _ => throw new InvalidOperationException();

		private readonly DrawingCommand[] _commands;
		private readonly bool _hasReset;

		/// <summary>
		/// Gets the x-coordinate of the picture's origin.
		/// </summary>
		public float X { get; }

		/// <summary>
		/// Gets the y-coordinate of the picture's origin.
		/// </summary>
		public float Y { get; }

		/// <summary>
		/// Gets the width of the picture.
		/// </summary>
		public float Width { get; }

		/// <summary>
		/// Gets the height of the picture.
		/// </summary>
		public float Height { get; }

		/// <summary>
		/// Gets or sets a hash value that uniquely identifies this picture's content.
		/// </summary>
		public string Hash { get; set; }

		/// <summary>
		/// Initializes a new instance of the <see cref="StandardPicture"/> class with the specified location, size, and drawing commands.
		/// </summary>
		/// <param name="x">The x-coordinate of the picture's origin.</param>
		/// <param name="y">The y-coordinate of the picture's origin.</param>
		/// <param name="width">The width of the picture.</param>
		/// <param name="height">The height of the picture.</param>
		/// <param name="commands">The drawing commands that define the picture's content.</param>
		/// <param name="hash">An optional hash value that uniquely identifies this picture's content.</param>
		public StandardPicture(float x, float y, float width, float height, DrawingCommand[] commands, string hash = null)
		{
			X = x;
			Y = y;
			Width = width;
			Height = height;
			_commands = commands;

			Hash = hash;
		}

		internal StandardPicture(float x, float y, float width, float height, DrawingCommand[] commands, bool hasReset)
			: this(x, y, width, height, commands)
		{
			_hasReset = hasReset;
		}

		public void Draw(ICanvas canvas)
		{
			if (_hasReset)
			{
				DrawWithScopedState(canvas);
			}
			else if (_commands != null)
			{
				foreach (var command in _commands)
					command.Invoke(canvas);
			}
		}

		private void DrawWithScopedState(ICanvas canvas)
		{
			// A picture resets to its entry state, not the destination canvas's global defaults.
			canvas.SaveState();
			var depth = 1;
			try
			{
				foreach (var command in _commands)
				{
					if (command == ResetCommand)
					{
						while (depth > 0)
						{
							depth--;
							canvas.RestoreState();
						}
						canvas.SaveState();
						depth = 1;
					}
					else if (command == RestoreCommand)
					{
						if (depth > 1)
						{
							depth--;
							canvas.RestoreState();
						}
					}
					else
					{
						command.Invoke(canvas);
						if (command == SaveCommand)
							depth++;
					}
				}
			}
			finally
			{
				while (depth-- > 0)
					canvas.RestoreState();
			}
		}
	}
}
