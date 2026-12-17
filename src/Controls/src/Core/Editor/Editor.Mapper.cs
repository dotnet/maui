#nullable disable
using System;
using Microsoft.Maui.Controls.Compatibility;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	public partial class Editor
	{
		internal static new void RemapForControls()
		{
			PropertyMapper.RegisterFrameworkMappings(EditorHandler.Mapper, RemapPropertiesForControls);
		}

		static void RemapPropertiesForControls(IPropertyMapper<IEditor, IEditorHandler> mapper)
		{
			// Adjust the mappings to preserve Controls.Editor legacy behaviors
#if WINDOWS
			mapper.ReplaceMapping<Editor, IEditorHandler>(PlatformConfiguration.WindowsSpecific.InputView.DetectReadingOrderFromContentProperty.PropertyName, MapDetectReadingOrderFromContent);
#endif
			mapper.ReplaceMapping<Editor, IEditorHandler>(nameof(Text), MapText);
			mapper.ReplaceMapping<Editor, IEditorHandler>(nameof(TextTransform), MapText);

#if ANDROID
			if (RuntimeFeature.IsMaterial3Enabled)
			{
				EditorHandler2.Mapper.ReplaceMapping<Editor, EditorHandler2>(nameof(Text), MapText);
				EditorHandler2.Mapper.ReplaceMapping<Editor, EditorHandler2>(nameof(TextTransform), MapText);
				EditorHandler2.Mapper.AppendToMapping<Editor, EditorHandler2>(nameof(VisualElement.IsFocused), InputView.MapIsFocused);
				EditorHandler2.CommandMapper.PrependToMapping<Editor, EditorHandler2>(nameof(IEditor.Focus), InputView.MapFocus);
			}
#endif

#if IOS || ANDROID
			mapper.AppendToMapping(nameof(VisualElement.IsFocused), InputView.MapIsFocused);
			mapper.AppendToMapping(nameof(VisualElement.IsVisible), InputView.MapIsVisible);
#endif

#if IOS || MACCATALYST
			mapper.AppendToMapping<Editor, IEditorHandler>(nameof(AutoSize), MapAutoSize);
#endif

#if ANDROID
			EditorHandler.CommandMapper.PrependToMapping(nameof(IEditor.Focus), InputView.MapFocus);
#endif
		}
	}
}