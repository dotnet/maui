using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class InputViewTests : BaseTestFixture
	{
		[Theory]
		[InlineData(TextTransform.Uppercase, "d", "D")]
		[InlineData(TextTransform.Lowercase, "D", "d")]
		[InlineData(TextTransform.None, "d", "d")]
		public void HandlerTextChangesRaiseOneEventWithTransformedText(TextTransform transform, string input, string expected)
		{
			foreach (var view in new InputView[] { new Entry(), new Editor(), new SearchBar() })
			{
				view.TextTransform = transform;
				view.Text = "123";
				view.Handler = view switch
				{
					Entry => new BuiltInTextEntryHandler(),
					Editor => new BuiltInTextEditorHandler(),
					_ => new BuiltInTextSearchBarHandler(),
				};
				var changes = new List<TextChangedEventArgs>();
				view.TextChanged += (_, args) => changes.Add(args);

				var textInput = (ITextInput)view;
				textInput.UpdateTextFromEchoingHandler(view.Handler, input);
				textInput.UpdateTextFromEchoingHandler(view.Handler, expected); // Simulate the native echo after mapping.

				Assert.Equal(expected, view.Text);
				var change = Assert.Single(changes);
				Assert.Equal("123", change.OldTextValue);
				Assert.Equal(expected, change.NewTextValue);
			}
		}

		[Fact]
		public void HandlerSubclassUsingOrdinaryTextUpdatePreservesRawInput()
		{
			var source = new Entry { Text = "initial" };
			var entry = new Entry { TextTransform = TextTransform.Uppercase };
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));
			entry.Handler = new BuiltInTextEntryHandler();
			var changes = new List<string>();
			entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

			((ITextInput)entry).UpdateText("aB");

			Assert.Equal("aB", entry.Text);
			Assert.Equal("aB", source.Text);
			Assert.Equal("aB", Assert.Single(changes));
		}

		[Fact]
		public void OrdinaryTextUpdateFromTextChangedDoesNotInheritNativeProvenance()
		{
			var entry = new Entry { TextTransform = TextTransform.Uppercase };
			entry.Handler = new BuiltInTextEntryHandler();
			var input = (ITextInput)entry;
			var changes = new List<string>();
			entry.TextChanged += (_, args) =>
			{
				changes.Add(args.NewTextValue);
				if (args.NewTextValue == "AB")
					input.UpdateText("cD");
			};

			input.UpdateTextFromEchoingHandler(entry.Handler, "aB");

			Assert.Equal(new[] { "AB", "cD" }, changes);
			Assert.Equal("cD", entry.Text);
		}

		[Fact]
		public void StockCallbackStillUsesCustomTextInputSetter()
		{
			var entry = new CustomTextInputEntry { TextTransform = TextTransform.Uppercase };
			entry.Handler = new BuiltInTextEntryHandler();

			((ITextInput)entry).UpdateTextFromEchoingHandler(entry.Handler, "aB");

			Assert.Equal("custom: aB", entry.Text);
		}

		[Fact]
		public void CallbackFromPreviousHandlerDoesNotNormalizeText()
		{
			var source = new Entry { Text = "initial" };
			var entry = new Entry { TextTransform = TextTransform.Uppercase };
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));
			entry.Handler = new BuiltInTextEntryHandler();
			var previousHandler = entry.Handler;
			entry.Handler = new BuiltInTextEntryHandler();
			var changes = new List<string>();
			entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

			((ITextInput)entry).UpdateTextFromEchoingHandler(previousHandler, "aB");

			Assert.Equal("aB", entry.Text);
			Assert.Equal("aB", source.Text);
			Assert.Equal("aB", Assert.Single(changes));
		}

		[Theory]
		[InlineData(TextTransform.Uppercase)]
		[InlineData(TextTransform.Lowercase)]
		public void TextInputAssignmentBeforeHandlerPreservesRawText(TextTransform transform)
		{
			foreach (var view in new InputView[] { new Entry(), new Editor(), new SearchBar() })
			{
				view.TextTransform = transform;
				var source = new Entry { Text = "initial" };
				view.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));
				var changes = new List<TextChangedEventArgs>();
				view.TextChanged += (_, args) => changes.Add(args);

				((ITextInput)view).Text = "aB";

				Assert.Equal("aB", view.Text);
				Assert.Equal("aB", source.Text);
				var change = Assert.Single(changes);
				Assert.Equal("initial", change.OldTextValue);
				Assert.Equal("aB", change.NewTextValue);
			}
		}

		[Theory]
		[InlineData(TextTransform.Uppercase)]
		[InlineData(TextTransform.Lowercase)]
		public void HandlerTextChangesPreservePasswordCasing(TextTransform transform)
		{
			var entry = new Entry { IsPassword = true, TextTransform = transform };
			var boundEntry = new Entry();
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(InputView.Text), source: boundEntry));
			entry.Handler = new BuiltInTextEntryHandler();
			var changes = new List<TextChangedEventArgs>();
			entry.TextChanged += (_, args) => changes.Add(args);

			((ITextInput)entry).UpdateTextFromEchoingHandler(entry.Handler, "aB");

			Assert.Equal("aB", entry.Text);
			Assert.Equal("aB", boundEntry.Text);
			Assert.Equal("aB", Assert.Single(changes).NewTextValue);
		}

		[Theory]
		[InlineData(TextTransform.Uppercase, "aB")]
		[InlineData(TextTransform.Lowercase, "Ab")]
		public void ReplacementTextMappingPreservesRawInput(TextTransform transform, string input)
		{
			var entry = new Entry { TextTransform = transform };
			var source = new Entry { Text = "initial" };
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));
			var handler = new ReplacementTextEntryHandler();
			entry.Handler = handler;
			var changes = new List<string>();
			entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

			handler.PlatformText = input;
			((ITextInput)entry).UpdateTextFromEchoingHandler(handler, input);

			Assert.Equal(input, handler.PlatformText);
			Assert.Equal(input, entry.Text);
			Assert.Equal(input, source.Text);
			Assert.Equal(input, Assert.Single(changes));
		}

		[Theory]
		[InlineData(null, TextTransform.Default)]
		[InlineData("x", TextTransform.Default)]
		[InlineData(null, TextTransform.Uppercase)]
		[InlineData("x", TextTransform.Uppercase)]
		[InlineData("x", TextTransform.Lowercase)]
		public void DirectTextInputNullAssignmentPreservesNull(string initialText, TextTransform transform)
		{
			var source = new Entry { Text = initialText };
			var editor = new Editor { TextTransform = transform };
			editor.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));
			if (transform != TextTransform.Default)
				editor.Handler = new BuiltInTextEditorHandler();
			var changes = new List<TextChangedEventArgs>();
			editor.TextChanged += (_, args) => changes.Add(args);

			((ITextInput)editor).Text = null;

			Assert.Null(editor.Text);
			Assert.Null(source.Text);
			if (initialText is null)
				Assert.Empty(changes);
			else
			{
				var change = Assert.Single(changes);
				Assert.Equal(initialText, change.OldTextValue);
				Assert.Null(change.NewTextValue);
			}
		}

		[Theory]
		[InlineData(TextTransform.Uppercase, "aB")]
		[InlineData(TextTransform.Lowercase, "Ab")]
		public void InterfaceHandlerReusingBuiltInMapperPreservesRawInput(TextTransform transform, string input)
		{
			var entry = new Entry { TextTransform = transform };
			var source = new Entry { Text = "initial" };
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));
			entry.Handler = new InterfaceEntryHandler();
			var changes = new List<string>();
			entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

			((ITextInput)entry).UpdateText(input);

			Assert.Equal(input, entry.Text);
			Assert.Equal(input, source.Text);
			Assert.Equal(input, Assert.Single(changes));
		}

		[Theory]
		[InlineData(false, "AB")]
		[InlineData(true, "aB")]
		public void NativeEditPreservesRawInputOnlyWhenMapperInterceptsText(bool interceptsText, string expected)
		{
			var entry = new Entry { TextTransform = TextTransform.Uppercase };
			var source = new Entry { Text = string.Empty };
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));
			PropertyMapper<IEntry, IEntryHandler> mapper = interceptsText
				? new SuppressTextMapper()
				: new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper);
			var handler = new BuiltInTextEntryHandler(mapper);
			entry.Handler = handler;
			var changes = new List<string>();
			entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

			((ITextInput)entry).UpdateTextFromEchoingHandler(handler, "aB");

			Assert.Equal(expected, entry.Text);
			Assert.Equal(expected, source.Text);
			Assert.Equal(expected, Assert.Single(changes));
		}

		class SuppressTextMapper : PropertyMapper<IEntry, IEntryHandler>, IPropertyMapper
		{
			public SuppressTextMapper() : base(EntryHandler.Mapper)
			{
			}

			void IPropertyMapper.UpdateProperty(IElementHandler handler, IElement view, string property)
			{
				if (property != nameof(IEntry.Text))
					UpdateProperty(handler, view, property);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void HandlerSuppressingTextMappingPreservesRawInput(bool explicitImplementation)
		{
			var entry = new Entry { TextTransform = TextTransform.Uppercase };
			var source = new Entry { Text = string.Empty };
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));
			EntryHandler handler = explicitImplementation ? new ExplicitUpdateValueEntryHandler() : new OverridingUpdateValueEntryHandler();
			entry.Handler = handler;
			var changes = new List<string>();
			entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

			((ITextInput)entry).UpdateTextFromEchoingHandler(handler, "aB");

			Assert.Equal("aB", entry.Text);
			Assert.Equal("aB", source.Text);
			Assert.Equal("aB", Assert.Single(changes));
		}

		class OverridingUpdateValueEntryHandler : BuiltInTextEntryHandler
		{
			public override void UpdateValue(string property)
			{
				if (property != nameof(IEntry.Text))
					base.UpdateValue(property);
			}
		}

		class ExplicitUpdateValueEntryHandler : BuiltInTextEntryHandler, IElementHandler
		{
			void IElementHandler.UpdateValue(string property)
			{
				if (property != nameof(IEntry.Text))
					base.UpdateValue(property);
			}
		}

		class CustomTextInputEntry : Entry, ITextInput
		{
			string ITextInput.Text
			{
				get => Text;
				set => Text = "custom: " + value;
			}
		}

		class InterfaceEntryHandler : ViewHandler<IEntry, object>, IEntryHandler
		{
			public InterfaceEntryHandler() : base(EntryHandler.Mapper, EntryHandler.CommandMapper)
			{
			}

			protected override object CreatePlatformView() => new object();
		}

		class BuiltInTextEntryHandler : EntryHandler
		{
			public BuiltInTextEntryHandler()
			{
			}

			public BuiltInTextEntryHandler(IPropertyMapper mapper) : base(mapper)
			{
			}

			protected override object CreatePlatformView() => new object();
		}

		class BuiltInTextEditorHandler : EditorHandler
		{
			protected override object CreatePlatformView() => new object();
		}

		class BuiltInTextSearchBarHandler : SearchBarHandler
		{
			protected override object CreatePlatformView() => new object();
		}

		class ReplacementTextEntryHandler : EntryHandler
		{
			static readonly PropertyMapper<IEntry, ReplacementTextEntryHandler> ReplacementMapper = new(EntryHandler.Mapper)
			{
				[nameof(IEntry.Text)] = (handler, view) => handler.PlatformText = view.Text,
			};

			public ReplacementTextEntryHandler() : base(ReplacementMapper)
			{
			}

			public string PlatformText { get; set; }

			protected override object CreatePlatformView() => new object();
		}

		[Theory]
		[InlineData(typeof(Entry))]
		[InlineData(typeof(Editor))]
		[InlineData(typeof(SearchBar))]
		public void TwoWayBindingsStayWorking(Type type)
		{
			var inputView = Activator.CreateInstance(type) as InputView;
			var bindInputView = Activator.CreateInstance(type) as InputView;

			inputView.BindingContext = bindInputView;
			inputView.SetBinding(InputView.TextProperty, nameof(InputView.Text), BindingMode.TwoWay);
			(inputView as ITextInput).Text = "Some other text";

			Assert.Equal(inputView.Text, bindInputView.Text);
			bindInputView.Text = "Different Text";
			Assert.Equal(inputView.Text, bindInputView.Text);
		}

		[Theory]
		[InlineData(typeof(Entry))]
		[InlineData(typeof(Editor))]
		[InlineData(typeof(SearchBar))]
		public void TwoWayBindingsStayWorkingSelectionLength(Type type)
		{
			var inputView = Activator.CreateInstance(type) as InputView;
			var bindToInputView = Activator.CreateInstance(type) as InputView;

			inputView.Text = "This is some text";
			bindToInputView.Text = "This is some other text";

			inputView.BindingContext = bindToInputView;
			inputView.SetBinding(InputView.SelectionLengthProperty, nameof(InputView.SelectionLength), BindingMode.TwoWay);
			(inputView as ITextInput).SelectionLength = 10;

			Assert.Equal(inputView.SelectionLength, bindToInputView.SelectionLength);
			bindToInputView.SelectionLength = 5;
			Assert.Equal(inputView.SelectionLength, bindToInputView.SelectionLength);
		}

		[Theory]
		[InlineData(typeof(Entry))]
		[InlineData(typeof(Editor))]
		[InlineData(typeof(SearchBar))]
		public void TwoWayBindingsStayWorkingCursorPosition(Type type)
		{
			var inputView = Activator.CreateInstance(type) as InputView;
			var bindToInputView = Activator.CreateInstance(type) as InputView;

			inputView.Text = "This is some text";
			bindToInputView.Text = "This is some other text";

			inputView.BindingContext = bindToInputView;
			inputView.SetBinding(InputView.CursorPositionProperty, nameof(InputView.CursorPosition), BindingMode.TwoWay);
			(inputView as ITextInput).CursorPosition = 10;

			Assert.Equal(inputView.CursorPosition, bindToInputView.CursorPosition);
			bindToInputView.CursorPosition = 5;
			Assert.Equal(inputView.CursorPosition, bindToInputView.CursorPosition);
		}
	}
}
