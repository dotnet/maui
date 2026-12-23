namespace Microsoft.Maui.Controls.Internals;

/// <summary>
/// Shared boxes for small <see cref="int"/> values, such as selected indexes, that are written through the
/// object setter pipeline.
/// </summary>
internal static class Int32Boxes
{
	const int Min = -1;
	const int Max = 31;

	static readonly object[] s_boxes = CreateBoxes();

	static object[] CreateBoxes()
	{
		var boxes = new object[Max - Min + 1];
		for (var i = 0; i < boxes.Length; i++)
			boxes[i] = i + Min;
		return boxes;
	}

	internal static object Box(int value) =>
		(uint)(value - Min) < (uint)s_boxes.Length ? s_boxes[value - Min] : value;
}
