using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class BindingExpressionTests : BaseTestFixture
	{
		[Fact]
		public void Ctor()
		{
			string path = "Foo.Bar";
			var binding = new Binding(path);

			var be = new BindingExpression(binding, path);

			Assert.Same(binding, be.Binding);
			Assert.Equal(path, be.Path);
		}

		[Fact]
		public void CtorInvalid()
		{
			string path = "Foo.Bar";
			var binding = new Binding(path);

			Assert.Throws<ArgumentNullException>(() => new BindingExpression(binding, null));

			Assert.Throws<ArgumentNullException>(() => new BindingExpression(null, path));
		}

		[Fact]
		public void ApplyNull()
		{
			const string path = "Foo.Bar";
			var binding = new Binding(path);
			var be = new BindingExpression(binding, path);
			be.Apply(null, new MockBindable(), TextCell.TextProperty, SetterSpecificity.FromBinding);
		}

		// We only throw on invalid path features, if they give an invalid property
		// name, it won't have compiled in the first place or they misstyped.
		[InlineData("Foo.")]
		[InlineData("Foo[]")]
		[InlineData("Foo.Bar[]")]
		[InlineData("Foo[1")]
		[Theory]
		public void InvalidPaths(string path)
		{
			var fex = Assert.Throws<FormatException>(() =>
			{
				var binding = new Binding(path);
				new BindingExpression(binding, path);
			});

			Assert.False(String.IsNullOrWhiteSpace(fex.Message),
				"FormatException did not contain an explanation");
		}

		public static IEnumerable<object[]> ValidPathsData()
		{
			var paths = new List<string> { ".", "[1]", "[1 ]", ".[1]", ". [1]",
				"Foo", "Foo.Bar", "Foo. Bar", "Foo.Bar[1]",
				"Foo.Bar [1]" };

			foreach (var path in paths)
			{
				yield return new object[] { path, true, true };
				yield return new object[] { path, true, false };
				yield return new object[] { path, false, true };
				yield return new object[] { path, false, false };
			}
		}

		[Theory, MemberData(nameof(ValidPathsData))]
		public void ValidPaths(
			string path,
			bool spaceBefore,
			bool spaceAfter)
		{
			if (spaceBefore)
				path = " " + path;
			if (spaceAfter)
				path = path + " ";

			var binding = new Binding(path);
			_ = new BindingExpression(binding, path);
		}

		[Theory]
		[InlineData(".", ".")]
		[InlineData(" . ", ".")]
		[InlineData("Foo", ".|Foo")]
		[InlineData(".Foo", ".|Foo")]
		[InlineData(" Foo . Bar ", ".|Foo|Bar")]
		[InlineData("Foo.Bar.Baz", ".|Foo|Bar|Baz")]
		[InlineData("[1]", ".|[1]")]
		[InlineData(".[1]", ".|[1]")]
		[InlineData("Foo[1].Bar", ".|Foo|[1]|Bar")]
		[InlineData("Foo [ 1 ]", ".|Foo|[ 1 ]")]
		[InlineData("Foo\t[Key]", ".|Foo|[Key]")]
		[InlineData("Foo[1][2]", ".|Foo|[1][2]")]
		[InlineData("Foo[key(].Bar", ".|Foo|[key(]|Bar")]
		[InlineData("Foo]", ".|Foo]")]
		[InlineData("(Grid.Row)", ".|(Grid.Row)")]
		[InlineData("Foo.(local:MyLayout.Altitude).Bar", ".|Foo|(local:MyLayout.Altitude)|Bar")]
		[InlineData("(Grid.Row)[0]", ".|(Grid.Row)|[0]")]
		public void ParsedPathParts(string path, string expected)
		{
			var be = new BindingExpression(new Binding(path), path);

			var parts = (System.Collections.IEnumerable)typeof(BindingExpression)
				.GetField("_parts", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
				.GetValue(be);

			var actual = new List<string>();
			foreach (var part in parts)
			{
				var type = part.GetType();
				var content = (string)type.GetProperty("Content").GetValue(part);
				var isIndexer = (bool)type.GetProperty("IsIndexer").GetValue(part);
				actual.Add(isIndexer ? $"[{content}]" : content);
			}

			Assert.Equal(expected, string.Join("|", actual));
		}

		[Theory]
		[InlineData("..")]
		[InlineData("Foo..Bar")]
		[InlineData("Foo. .Bar")]
		[InlineData(".Foo.")]
		[InlineData("Foo[1]Bar")]
		[InlineData("Foo[a.b]")]
		[InlineData(" [] ")]
		[InlineData("(Grid.Row")]
		[InlineData("(Row)")]
		public void InvalidPathsThrowFormatException(string path)
		{
			Assert.Throws<FormatException>(() => new BindingExpression(new Binding(path), path));
		}

		[Theory]
		[InlineData("")]
		[InlineData("   ")]
		public void EmptyPathThrowsIndexOutOfRange(string path)
		{
			Assert.Throws<IndexOutOfRangeException>(() => new BindingExpression(new Binding(), path));
		}

		[Fact]
		public void BindingToAttachedPropertyTracksChanges()
		{
			var source = new Label();
			Grid.SetRow(source, 1);
			var target = new Label();
			target.SetBinding(Label.TextProperty, new Binding("(Grid.Row)", source: source));

			Assert.Equal("1", target.Text);

			Grid.SetRow(source, 3);
			Assert.Equal("3", target.Text);
		}

		[Fact]
		public void BindingToAttachedPropertyInPathTracksChanges()
		{
			var item = new Label();
			Grid.SetColumn(item, 2);
			var target = new Label { BindingContext = new AttachedPropertyItemHolder { Item = item } };
			target.SetBinding(Label.TextProperty, "Item.(Grid.Column)");

			Assert.Equal("2", target.Text);

			Grid.SetColumn(item, 4);
			Assert.Equal("4", target.Text);
		}

		public class AttachedPropertyItemHolder
		{
			public Label Item { get; set; }
		}

		[Fact]
		public void TwoWayBindingToAttachedPropertyUpdatesSource()
		{
			var source = new Label();
			var target = new Entry();
			target.SetBinding(Entry.TextProperty, new Binding("(Grid.Row)", BindingMode.TwoWay, source: source));

			target.Text = "2";

			Assert.Equal(2, Grid.GetRow(source));
		}

		[Theory]
		[InlineData("(AbsoluteLayout.LayoutBounds).X")]
		[InlineData("(AbsoluteLayout.LayoutBounds).Location.X")]
		public void TwoWayBindingThroughAttachedStructUpdatesSource(string path)
		{
			var source = new Label();
			AbsoluteLayout.SetLayoutBounds(source, new Rect(1, 2, 10, 20));
			var target = new Entry();
			target.SetBinding(Entry.TextProperty, new Binding(path, BindingMode.TwoWay, source: source));
			var observer = new Label();
			observer.SetBinding(Label.TextProperty, new Binding(path, source: source));
			Assert.Equal("1", target.Text);

			target.Text = "3";

			Assert.Equal(new Rect(3, 2, 10, 20), AbsoluteLayout.GetLayoutBounds(source));
			Assert.Equal("3", observer.Text);
		}

		[Fact]
		public void BindingToUnresolvedAttachedPropertyUsesFallback()
		{
			var source = new Label();
			var target = new Label();
			target.SetBinding(Label.TextProperty, new Binding("(local:Unknown.Row)", source: source) { FallbackValue = "fallback" });

			Assert.Equal("fallback", target.Text);
		}

		[Fact]
		public void SourceBindingContextNotificationsDoNotAllocate()
		{
			var source = new NotificationSource();
			int notifications = 0;
			string propertyName = null;
			PropertyChangedEventHandler handler = (_, args) =>
			{
				notifications++;
				propertyName = args.PropertyName;
			};
			var proxy = new BindingExpression.WeakPropertyChangedProxy(source, handler);
			source.RaiseBindingContextChanged();

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				source.RaiseBindingContextChanged();
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			proxy.Unsubscribe();
			GC.KeepAlive(handler);
			Assert.Equal(0, allocated);
			Assert.Equal(101, notifications);
			Assert.Equal(nameof(BindableObject.BindingContext), propertyName);
		}

		[Fact]
		public void ResubscribingToNewIntermediateSourceDoesNotAllocate()
		{
			var children = new[]
			{
				new NotificationSource { Value = "value" },
				new NotificationSource { Value = "value" },
			};
			var source = new NotificationSource { Child = children[0] };
			var target = new MockBindable();
			target.SetBinding(MockBindable.TextProperty, new Binding("Child.Value", BindingMode.OneWay, source: source));
			for (int i = 1; i <= 2; i++)
			{
				source.Child = children[i & 1];
				source.Raise(nameof(NotificationSource.Child));
			}

			// Re-applying the binding for an unchanged child is the baseline; switching the child also resubscribes.
			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 1; i <= 100; i++)
				source.Raise(nameof(NotificationSource.Child));
			long reapplied = GC.GetAllocatedBytesForCurrentThread() - before;

			before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 1; i <= 100; i++)
			{
				source.Child = children[i & 1];
				source.Raise(nameof(NotificationSource.Child));
			}
			long resubscribed = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(reapplied, resubscribed);
			Assert.Equal("value", target.Text);

			// The binding now observes children[0] only.
			children[1].Value = "stale";
			children[1].Raise(nameof(NotificationSource.Value));
			Assert.Equal("value", target.Text);
			children[0].Value = "changed";
			children[0].Raise(nameof(NotificationSource.Value));
			Assert.Equal("changed", target.Text);
		}

		[Fact]
		public void ReapplyingAfterBindingContextChangeDoesNotAllocate()
		{
			var contexts = new[]
			{
				new NotificationSource { Child = new NotificationSource { Value = "value" } },
				new NotificationSource { Child = new NotificationSource { Value = "value" } },
			};
			var target = new MockBindable();
			target.SetBinding(MockBindable.TextProperty, new Binding("Child.Value", BindingMode.OneWay));
			target.BindingContext = contexts[0];
			target.BindingContext = contexts[1];

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				target.BindingContext = contexts[i & 1];
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Equal("value", target.Text);

			// The binding now observes contexts[1] only.
			contexts[0].Child.Value = "stale";
			contexts[0].Child.Raise(nameof(NotificationSource.Value));
			contexts[0].Raise(nameof(NotificationSource.Child));
			Assert.Equal("value", target.Text);
			contexts[1].Child.Value = "changed";
			contexts[1].Child.Raise(nameof(NotificationSource.Value));
			Assert.Equal("changed", target.Text);
		}

		[Fact]
		public void UnrelatedIndexedNotificationsDoNotAllocate()
		{
			var source = new NotificationSource { [0] = "initial" };
			var target = new MockBindable();
			target.SetBinding(MockBindable.TextProperty, new Binding("[0]", BindingMode.OneWay, source: source));
			source[0] = "changed";
			source.Raise("Entry[1]");

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				source.Raise("Entry[1]");
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			source.Raise("Entry[0]suffix");
			source.Raise("Entry[]");
			Assert.Equal("initial", target.Text);
			source.Raise("Entry[0]");
			Assert.Equal("changed", target.Text);
		}

		[Theory]
		[InlineData("Value", BindingMode.TwoWay)]
		[InlineData("[0]", BindingMode.TwoWay)]
		[InlineData("Value", BindingMode.OneWayToSource)]
		[InlineData("[0]", BindingMode.OneWayToSource)]
		public void RepeatedReflectionWriteBackDoesNotAllocate(string path, BindingMode mode)
		{
			var source = new NotificationSource();
			var target = new MockBindable();
			target.SetBinding(MockBindable.TextProperty, new Binding(path, mode, source: source));
			target.Text = "a";
			target.Text = "d";

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				target.Text = (i & 1) == 0 ? "b" : "c";
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Equal("c", path == "[0]" ? source[0] : source.Value);
		}

		[Theory]
		[InlineData("Missing")]
		[InlineData("Child.Missing")]
		[InlineData("[0]")]
		public void ReapplyingWithMissingPropertyDoesNotAllocate(string path)
		{
			var source = new PlainSource { Child = new PlainSource() };
			var target = new MockBindable();
			var binding = new Binding(path, BindingMode.OneWay, source: source);
			target.SetBinding(MockBindable.TextProperty, binding);
			binding.Apply(false);

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				binding.Apply(false);
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Equal(MockBindable.TextProperty.DefaultValue, target.Text);
		}

		[Fact]
		public void WritingBackToMissingPropertyDoesNotAllocate()
		{
			var source = new PlainSource();
			var target = new MockBindable();
			target.SetBinding(MockBindable.TextProperty, new Binding("Missing", BindingMode.OneWayToSource, source: source));
			target.Text = "a";

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				target.Text = (i & 1) == 0 ? "b" : "c";
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
		}

		sealed class PlainSource : INotifyPropertyChanged
		{
			public event PropertyChangedEventHandler PropertyChanged { add { } remove { } }

			public PlainSource Child { get; set; }
		}

		sealed class NotificationSource : BindableObject
		{
			readonly string[] _values = new string[2];

			public string Value { get; set; }

			public NotificationSource Child { get; set; }

			[IndexerName("Entry")]
			public string this[int index]
			{
				get => _values[index];
				set => _values[index] = value;
			}

			public void Raise(string propertyName) => OnPropertyChanged(propertyName);

			public void RaiseBindingContextChanged() => OnBindingContextChanged();
		}

		static object[] TryConvertWithNumbersAndCulturesCases => new object[]
		{
			new object[]{ "4.2", new CultureInfo("en"), 4.2m },
			new object[]{ "4,2", new CultureInfo("de"), 4.2m },
			new object[]{ "-4.2", new CultureInfo("en"), -4.2m },
			new object[]{ "-4,2", new CultureInfo("de"), -4.2m },

			new object[]{ "4.2", new CultureInfo("en"), new decimal?(4.2m)},
			new object[]{ "4,2", new CultureInfo("de"), new decimal?(4.2m) },
			new object[]{ "-4.2", new CultureInfo("en"), new decimal?(-4.2m)},
			new object[]{ "-4,2", new CultureInfo("de"), new decimal?(-4.2m) },

			new object[]{ "4.2", new CultureInfo("en"), 4.2d },
			new object[]{ "4,2", new CultureInfo("de"), 4.2d },
			new object[]{ "-4.2", new CultureInfo("en"), -4.2d },
			new object[]{ "-4,2", new CultureInfo("de"), -4.2d },

			new object[]{ "4.2", new CultureInfo("en"), new double?(4.2d)},
			new object[]{ "4,2", new CultureInfo("de"), new double?(4.2d) },
			new object[]{ "-4.2", new CultureInfo("en"), new double?(-4.2d)},
			new object[]{ "-4,2", new CultureInfo("de"), new double?(-4.2d) },

			new object[]{ "4.2", new CultureInfo("en"), 4.2f },
			new object[]{ "4,2", new CultureInfo("de"), 4.2f },
			new object[]{ "-4.2", new CultureInfo("en"), -4.2f },
			new object[]{ "-4,2", new CultureInfo("de"), -4.2f },

			new object[]{ "4.2", new CultureInfo("en"), new float?(4.2f)},
			new object[]{ "4,2", new CultureInfo("de"), new float?(4.2f) },
			new object[]{ "-4.2", new CultureInfo("en"), new float?(-4.2f)},
			new object[]{ "-4,2", new CultureInfo("de"), new float?(-4.2f) },

			new object[]{ "4.", new CultureInfo("en"), "4." },
			new object[]{ "4,", new CultureInfo("de"), "4," },
			new object[]{ "-0", new CultureInfo("en"), "-0" },
			new object[]{ "-0", new CultureInfo("de"), "-0" },
		};

		public static IEnumerable<object[]> TryConvertWithNumbersAndCulturesCasesData()
		{
			foreach (var testCase in TryConvertWithNumbersAndCulturesCases)
			{
				yield return (object[])testCase;
			}
		}

		[Fact]
		public void SourceToTargetUpdatesOfAStringPathBindingDoNotAllocate()
		{
			var source = new AllocationTestSource();
			var target = new AllocationTestTarget { BindingContext = source };
			target.SetBinding(AllocationTestTarget.TextProperty, new Binding(nameof(AllocationTestSource.Text), BindingMode.OneWay));
			const string first = "first";
			const string second = "second";

			source.SetText(first);
			source.SetText(second);
			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				source.SetText((i & 1) == 0 ? first : second);
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Equal(second, target.Text);
			GC.KeepAlive(source);
		}

		sealed class AllocationTestSource : INotifyPropertyChanged
		{
			static readonly PropertyChangedEventArgs s_textChanged = new(nameof(Text));

			public string Text { get; private set; }

			public event PropertyChangedEventHandler PropertyChanged;

			public void SetText(string value)
			{
				Text = value;
				PropertyChanged?.Invoke(this, s_textChanged);
			}
		}

		sealed class AllocationTestTarget : BindableObject
		{
			public static readonly BindableProperty TextProperty =
				BindableProperty.Create(nameof(Text), typeof(string), typeof(AllocationTestTarget));

			public string Text => (string)GetValue(TextProperty);
		}

		[Theory, MemberData(nameof(TryConvertWithNumbersAndCulturesCasesData))]
		public void TryConvertWithNumbersAndCultures(object inputString, CultureInfo culture, object expected)
		{
			CultureInfo.CurrentCulture = culture;
			BindingExpressionHelper.TryConvert(ref inputString, Entry.TextProperty, expected.GetType(), false);

			Assert.Equal(expected, inputString);
		}
	}
}
