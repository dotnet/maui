using System.ComponentModel;
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class PinTests : BaseTestFixture
	{
		[Fact]
		public void Constructor()
		{
			Pin pin = new Pin
			{
				Type = PinType.SavedPin,
				Location = new Location(-90, 178),
				Label = "My Desktop",
				Address = "123 Hello World Street"
			};

			Assert.Equal(PinType.SavedPin, pin.Type);
			Assert.Equal(-90, pin.Location.Latitude);
			Assert.Equal(178, pin.Location.Longitude);
			Assert.Equal("My Desktop", pin.Label);
			Assert.Equal("123 Hello World Street", pin.Address);
		}

		[Fact]
		public void EqualsTest()
		{
			Pin pin1 = new Pin();
			Pin pin2 = new Pin();
			Pin pin3 = new Pin
			{
				Type = PinType.Place,
				Location = new Location(12, -24),
				Label = "Test",
				Address = "123 Test street"
			};

			Pin pin4 = new Pin
			{
				Type = PinType.Place,
				Location = new Location(12, -24),
				Label = "Test",
				Address = "123 Test street"
			};

			Assert.True(pin1.Equals(pin2));
			Assert.True(pin3.Equals(pin4));
			Assert.False(pin1.Equals(pin3));
		}

		[Fact]
		public void EqualsOp()
		{
			var pin1 = new Pin
			{
				Type = PinType.Place,
				Location = new Location(12, -24),
				Label = "Test",
				Address = "123 Test street"
			};

			var pin2 = new Pin
			{
				Type = PinType.Place,
				Location = new Location(12, -24),
				Label = "Test",
				Address = "123 Test street"
			};

			Assert.True(pin1 == pin2);
		}

		[Fact]
		public void InEqualsOp()
		{
			var pin1 = new Pin
			{
				Type = PinType.Place,
				Location = new Location(11.9, -24),
				Label = "Test",
				Address = "123 Test street"
			};

			var pin2 = new Pin
			{
				Type = PinType.Place,
				Location = new Location(12, -24),
				Label = "Test",
				Address = "123 Test street"
			};

			Assert.True(pin1 != pin2);
		}

		[Fact]
		public void Label()
		{
			var pin = new Pin
			{
				Label = "OriginalLabel"
			};

			bool signaled = false;
			pin.PropertyChanged += (sender, args) =>
			{
				if (args.PropertyName == "Label")
					signaled = true;
			};

			pin.Label = "Should Signal";

			Assert.True(signaled);
		}

		[Fact]
		public void ImageSourceDefaultsToNull()
		{
			var pin = new Pin();
			Assert.Null(pin.ImageSource);
		}

		[Fact]
		public void ImageSourceCanBeSet()
		{
			var pin = new Pin
			{
				ImageSource = ImageSource.FromFile("test.png")
			};

			Assert.NotNull(pin.ImageSource);
			Assert.IsType<FileImageSource>(pin.ImageSource);
		}

		[Fact]
		public void ImageSourcePropertyChanged()
		{
			var pin = new Pin();

			bool signaled = false;
			pin.PropertyChanged += (sender, args) =>
			{
				if (args.PropertyName == "ImageSource")
					signaled = true;
			};

			pin.ImageSource = ImageSource.FromFile("test.png");

			Assert.True(signaled);
		}

		[Fact]
		public void BoundImageSourceColorChangeNotifiesPin()
		{
			var source = new FontImageSource { Glyph = "X" };
			source.SetBinding(FontImageSource.ColorProperty, nameof(PinItem.Color));
			var item = new PinItem();
			var pin = new Pin { ImageSource = source, BindingContext = item };

			int notifications = 0;
			pin.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Pin.ImageSource))
					notifications++;
			};

			Assert.Equal(Colors.Blue, source.Color);
			item.Select();
			Assert.Same(source, pin.ImageSource);
			Assert.Equal(Colors.Red, source.Color);
			Assert.Equal(1, notifications);

			var nextItem = new PinItem();
			pin.BindingContext = nextItem;
			Assert.Equal(Colors.Blue, source.Color);
			notifications = 0;
			nextItem.Select();
			Assert.Equal(Colors.Red, source.Color);
			Assert.Equal(1, notifications);

			pin.ImageSource = new FontImageSource { Glyph = "Y" };
			notifications = 0;
			Assert.Null(source.BindingContext);
			source.Glyph = "Z";
			Assert.Equal("Z", source.Glyph);
			Assert.Equal(0, notifications);
		}

		[Fact]
		public void ActiveImageCellWithNullContextPreventsPinAdoption()
		{
			var source = new FontImageSource { Glyph = "X" };
			source.SetBinding(FontImageSource.ColorProperty, nameof(PinItem.Color));
			var cell = new ImageCell { ImageSource = source };
			var originalColor = source.Color;

			Assert.Null(cell.BindingContext);
			Assert.Null(source.BindingContext);
			Assert.Null(source.Parent);

			var pin = new Pin { BindingContext = new PinItem(), ImageSource = source };

			Assert.Same(source, pin.ImageSource);
			Assert.Null(source.Parent);
			Assert.Null(source.BindingContext);
			Assert.Equal(originalColor, source.Color);
			Assert.Same(source, cell.ImageSource);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void PinImageSourceDynamicResourceKeepsApplicationLookup(bool assignResourceAfterImageSource)
		{
			var previousApplication = Application.Current;
			try
			{
				var application = new Application();
				const string colorKey = "PinColor";
				application.Resources[colorKey] = Colors.Blue;
				var item = new PinItem();
				var pin = new Pin { Label = "Pin", BindingContext = item };
				var map = new Map { Pins = { pin } };
				map.Resources[colorKey] = Colors.Red;
				var source = new FontImageSource { Glyph = "X" };

				if (assignResourceAfterImageSource)
					pin.ImageSource = source;

				source.SetDynamicResource(FontImageSource.ColorProperty, colorKey);
				Assert.Equal(Colors.Blue, source.Color);

				if (!assignResourceAfterImageSource)
					pin.ImageSource = source;

				Assert.Equal(Colors.Blue, source.Color);
				Assert.Same(item, source.BindingContext);

				map.Resources[colorKey] = Colors.Green;
				Assert.Equal(Colors.Blue, source.Color);
			}
			finally
			{
				Application.Current = previousApplication;
			}
		}

		[Fact]
		public void SharedImageCellSourceKeepsItsBindingContext()
		{
			var source = new FontImageSource { Glyph = "X" };
			source.SetBinding(FontImageSource.ColorProperty, nameof(PinItem.Color));
			var cellItem = new PinItem();
			var cell = new ImageCell { BindingContext = cellItem, ImageSource = source };
			var pinItem = new PinItem();
			pinItem.Select();
			var pin = new Pin { BindingContext = pinItem };

			Assert.Null(source.Parent);
			Assert.Equal(Colors.Blue, source.Color);
			pin.ImageSource = source;
			Assert.Same(cell.BindingContext, source.BindingContext);
			Assert.Null(source.Parent);
			Assert.Equal(Colors.Blue, source.Color);

			pin.BindingContext = new PinItem();
			Assert.Same(cellItem, source.BindingContext);
			Assert.PropertyChanged(cell, nameof(ImageCell.ImageSource), () =>
				Assert.PropertyChanged(pin, nameof(Pin.ImageSource), cellItem.Select));
			Assert.Equal(Colors.Red, source.Color);

			pin.ImageSource = null;
			Assert.Same(cellItem, source.BindingContext);
			int pinNotifications = 0;
			pin.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Pin.ImageSource))
					pinNotifications++;
			};

			Assert.PropertyChanged(cell, nameof(ImageCell.ImageSource), () => cellItem.SetSelected(false));
			Assert.Equal(Colors.Blue, source.Color);
			Assert.Equal(0, pinNotifications);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void PinFirstImageCellSourceKeepsItsBindingContext(bool sameContext)
		{
			var source = new FontImageSource { Glyph = "X" };
			source.SetBinding(FontImageSource.ColorProperty, nameof(PinItem.Color));
			var cellItem = new PinItem();
			cellItem.Select();
			var pin = new Pin { BindingContext = sameContext ? cellItem : new PinItem(), ImageSource = source };
			var cell = new ImageCell { BindingContext = cellItem, ImageSource = source };

			Assert.Same(cellItem, source.BindingContext);
			Assert.Equal(Colors.Red, source.Color);

			pin.BindingContext = new PinItem();
			Assert.Same(cellItem, source.BindingContext);
			Assert.Equal(Colors.Red, source.Color);

			pin.ImageSource = null;
			Assert.Null(source.Parent);
			Assert.Same(cellItem, source.BindingContext);
			Assert.PropertyChanged(cell, nameof(ImageCell.ImageSource), () => cellItem.SetSelected(false));
			Assert.Equal(Colors.Blue, source.Color);
		}

		[Fact]
		public void ImageSourceBindingContextBindingFollowsPinContext()
		{
			var source = new FontImageSource { Glyph = "X" };
			source.SetBinding(BindableObject.BindingContextProperty, nameof(PinImageContext.Appearance));
			source.SetBinding(FontImageSource.ColorProperty, nameof(PinItem.Color));
			var first = new PinItem();
			var second = new PinItem();
			second.Select();
			var pin = new Pin { BindingContext = new PinImageContext(first), ImageSource = source };

			Assert.Same(first, source.BindingContext);
			Assert.Equal(Colors.Blue, source.Color);

			Assert.PropertyChanged(pin, nameof(Pin.ImageSource), () => pin.BindingContext = new PinImageContext(second));
			Assert.Same(second, source.BindingContext);
			Assert.Equal(Colors.Red, source.Color);

			pin.ImageSource = null;
			Assert.Null(source.BindingContext);
		}

		sealed record PinImageContext(PinItem Appearance);

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ImageSourceSelfBindingClearsWithInheritedContext(bool detachImageSource)
		{
			var source = new FontImageSource { Glyph = "X" };
			var defaultColor = source.Color;
			source.SetBinding(BindableObject.BindingContextProperty, ".");
			source.SetBinding(FontImageSource.ColorProperty, nameof(PinItem.Color));
			var item = new PinItem();
			var pin = new Pin { BindingContext = item, ImageSource = source };

			Assert.Same(item, source.BindingContext);
			Assert.Equal(Colors.Blue, source.Color);

			if (detachImageSource)
				pin.ImageSource = null;
			else
				pin.BindingContext = null;

			Assert.Null(source.BindingContext);
			Assert.Equal(defaultColor, source.Color);
			item.Select();
			Assert.Equal(defaultColor, source.Color);
		}

		[Fact]
		public void PinCanInheritContextAfterImageCellReleasesSource()
		{
			var source = new FontImageSource { Glyph = "X" };
			source.SetBinding(FontImageSource.ColorProperty, nameof(PinItem.Color));
			var cell = new ImageCell { ImageSource = source };
			cell.ImageSource = null;

			var item = new PinItem();
			var pin = new Pin { BindingContext = item, ImageSource = source };
			Assert.PropertyChanged(pin, nameof(Pin.ImageSource), item.Select);
			Assert.Equal(Colors.Red, source.Color);
		}

		[Fact]
		public void SharedPinSourceKeepsItsFirstPinAsOwner()
		{
			var source = new FontImageSource { Glyph = "X" };
			source.SetBinding(FontImageSource.ColorProperty, nameof(PinItem.Color));
			var owner = new Pin { ImageSource = source };
			var otherItem = new PinItem();
			otherItem.Select();
			var otherPin = new Pin { BindingContext = otherItem, ImageSource = source };

			Assert.Null(source.BindingContext);
			var ownerItem = new PinItem();
			owner.BindingContext = ownerItem;
			Assert.Same(ownerItem, source.BindingContext);
			Assert.Equal(Colors.Blue, source.Color);

			var nextOtherItem = new PinItem();
			nextOtherItem.Select();
			otherPin.BindingContext = nextOtherItem;
			Assert.Same(ownerItem, source.BindingContext);
			Assert.Equal(Colors.Blue, source.Color);

			Assert.PropertyChanged(owner, nameof(Pin.ImageSource), () =>
				Assert.PropertyChanged(otherPin, nameof(Pin.ImageSource), ownerItem.Select));
			Assert.Equal(Colors.Red, source.Color);

			otherPin.ImageSource = new FontImageSource { Glyph = "Y" };
			Assert.Same(ownerItem, source.BindingContext);
			int otherNotifications = 0;
			otherPin.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Pin.ImageSource))
					otherNotifications++;
			};

			Assert.PropertyChanged(owner, nameof(Pin.ImageSource), () => ownerItem.SetSelected(false));
			Assert.Equal(Colors.Blue, source.Color);
			Assert.Equal(0, otherNotifications);
		}

		[Fact]
		public void ImageSourceBindableProperty()
		{
			var pin = new Pin();
			pin.SetValue(Pin.ImageSourceProperty, ImageSource.FromFile("bound.png"));

			Assert.NotNull(pin.ImageSource);
			Assert.IsType<FileImageSource>(pin.ImageSource);
		}

		[Fact]
		public void IMapPinImageSourceReturnsValue()
		{
			var pin = new Pin
			{
				ImageSource = ImageSource.FromFile("test.png")
			};

			// Access through interface to test explicit implementation
			var mapPin = (Microsoft.Maui.Maps.IMapPin)pin;
			Assert.NotNull(mapPin.ImageSource);
		}

		public sealed class PinItem : INotifyPropertyChanged
		{
			bool _isSelected;

			public Color Color => _isSelected ? Colors.Red : Colors.Blue;

			public event PropertyChangedEventHandler PropertyChanged;

			public void Select() => SetSelected(true);

			public void SetSelected(bool isSelected)
			{
				_isSelected = isSelected;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Color)));
			}
		}
	}
}
