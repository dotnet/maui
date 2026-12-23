using System;
using System.ComponentModel;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// The cost of a rebind (a new BindingContext) of the bindings that convert their value to the property's type: the
	/// TypedBinding that the XAML source generator creates for them, and the slim binding that converts in its getter.
	/// </summary>
	[MemoryDiagnoser]
	public class SlimConversionRebindBenchmarker
	{
		public sealed class Item : INotifyPropertyChanged
		{
			public string Image { get; set; } = "";
			public Color Accent { get; set; } = Colors.Red;
			public int Count { get; set; }
			#pragma warning disable CS0067 // Subscribed to by the bindings, never raised.
			public event PropertyChangedEventHandler PropertyChanged;
#pragma warning restore CS0067
		}

		sealed class Dispatcher : IDispatcher, IDispatcherProvider
		{
			public bool IsDispatchRequired => false;
			public bool Dispatch(Action action) { action(); return true; }
			public bool DispatchDelayed(TimeSpan delay, Action action) { action(); return true; }
			public IDispatcherTimer CreateTimer() => throw new NotImplementedException();
			public IDispatcher GetForCurrentThread() => this;
		}

		[Params("ImageSource", "Brush", "String")]
		public string Conversion { get; set; }

		Item[] _items;
		View _typed;
		View _slim;
		int _next;

		[GlobalSetup]
		public void Setup()
		{
			DispatcherProvider.SetCurrent(new Dispatcher());
			_items = new Item[2];
			for (int i = 0; i < _items.Length; i++)
				_items[i] = new Item { Image = $"image{i}.png", Accent = i == 0 ? Colors.Red : Colors.Blue, Count = i + 1 };

			static void Listen(Item source, ref TypedBindingListeners listeners) => listeners.Listen(source, "Image");
			static void ListenAccent(Item source, ref TypedBindingListeners listeners) => listeners.Listen(source, "Accent");
			static void ListenCount(Item source, ref TypedBindingListeners listeners) => listeners.Listen(source, "Count");

			switch (Conversion)
			{
				case "ImageSource":
					_typed = new Image();
					_typed.SetBinding(Image.SourceProperty, new TypedBinding<Item, string>(static source => (source.Image, true), null, 1, Listen));
					_slim = new Image();
					_slim.SetBinding(Image.SourceProperty, new OneWayBindingSlim<Item, ImageSource>(
						static source => source.Image switch { string value => (ImageSource)value, _ => null }, 1, Listen));
					break;
				case "Brush":
					_typed = new Label();
					_typed.SetBinding(VisualElement.BackgroundProperty, new TypedBinding<Item, Color>(static source => (source.Accent, true), null, 1, ListenAccent));
					_slim = new Label();
					_slim.SetBinding(VisualElement.BackgroundProperty, new OneWayBindingSlim<Item, Brush>(
						static source => source.Accent switch { Color value => (Brush)value, _ => null }, 1, ListenAccent));
					break;
				case "String":
					_typed = new Label();
					_typed.SetBinding(Label.TextProperty, new TypedBinding<Item, int>(static source => (source.Count, true), null, 1, ListenCount));
					_slim = new Label();
					_slim.SetBinding(Label.TextProperty, new OneWayBindingSlim<Item, string>(static source => ((int)(source.Count)).ToString(), 1, ListenCount));
					break;
			}
		}

		[GlobalCleanup]
		public void Cleanup() => DispatcherProvider.SetCurrent(null);

		[Benchmark(Baseline = true)]
		public void TypedBinding() => _typed.BindingContext = _items[_next++ & 1];

		[Benchmark]
		public void SlimBinding() => _slim.BindingContext = _items[_next++ & 1];
	}
}
