#nullable disable
using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls.Platform
{
	public partial class ImageConverter : Microsoft.UI.Xaml.Data.IValueConverter
	{
		public object Convert(object value, Type targetType, object parameter, string language)
		{
			if (value is not ImageSource source)
				return null;

			// A replacement source can be converted before it has been attached to its parent.
			var context = parameter as IMauiContext ?? source.FindMauiContext(true);
			return new ImageSourceContext(source.GetPlatformImageAsync(context).ContinueWith(task => task.Result.Value));
		}

		public object ConvertBack(object value, Type targetType, object parameter, string language)
		{
			throw new NotSupportedException();
		}
	}

	// Generated binding metadata requires a non-generic type, unlike AsyncValue<T>.
	[WinRT.GeneratedBindableCustomProperty]
	internal sealed partial class ImageSourceContext : INotifyPropertyChanged
	{
		readonly AsyncValue<Microsoft.UI.Xaml.Media.ImageSource> _value;

		internal ImageSourceContext(Task<Microsoft.UI.Xaml.Media.ImageSource> value)
		{
			_value = value.AsAsyncValue();
			_value.PropertyChanged += OnPropertyChanged;
		}

		public Microsoft.UI.Xaml.Media.ImageSource Value => _value.Value;

		public bool IsRunning
		{
			get => _value.IsRunning;
			set => _value.IsRunning = value;
		}

		public event PropertyChangedEventHandler PropertyChanged;

		void OnPropertyChanged(object sender, PropertyChangedEventArgs e) =>
			PropertyChanged?.Invoke(this, e);
	}
}