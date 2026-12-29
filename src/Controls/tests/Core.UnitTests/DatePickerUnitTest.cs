using System;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class DatePickerUnitTest : BaseTestFixture
	{
		[Fact]
		public void TestMinimumDate()
		{
			DatePicker picker = new DatePicker();

			picker.MinimumDate = new DateTime(1950, 1, 1);

			Assert.Equal(new DateTime(1950, 1, 1), picker.MinimumDate);

			picker.MinimumDate = new DateTime(2200, 1, 1);
			Assert.Equal(new DateTime(1950, 1, 1), picker.MinimumDate);
		}

		[Fact]
		public void TestMinimumDateNull()
		{
			DatePicker picker = new DatePicker();

			picker.MinimumDate = null;

			Assert.Null(picker.MinimumDate);
		}

		[Fact]
		public void TestMaximumDate()
		{
			DatePicker picker = new DatePicker();

			picker.MaximumDate = new DateTime(2050, 1, 1);

			Assert.Equal(new DateTime(2050, 1, 1), picker.MaximumDate);

			picker.MaximumDate = new DateTime(1800, 1, 1);
			Assert.Equal(new DateTime(2050, 1, 1), picker.MaximumDate);
		}

		[Fact]
		public void TestMaximumDateNull()
		{
			DatePicker picker = new DatePicker();

			picker.MaximumDate = null;

			Assert.Null(picker.MaximumDate);
		}

		[Fact]
		public void TestMaximumDateClamping()
		{
			DatePicker picker = new DatePicker();

			picker.Date = new DateTime(2050, 1, 1);

			Assert.Equal(new DateTime(2050, 1, 1), picker.Date);

			bool dateChanged = false;
			bool maximumDateChanged = false;
			picker.PropertyChanged += (sender, e) =>
			{
				switch (e.PropertyName)
				{
					case "MaximumDate":
						maximumDateChanged = true;
						break;
					case "Date":
						dateChanged = true;
						Assert.False(maximumDateChanged);
						break;
				}
			};

			var newDate = new DateTime(2000, 1, 1);
			picker.MaximumDate = newDate;

			Assert.True(maximumDateChanged);
			Assert.True(dateChanged);

			Assert.Equal(newDate, picker.MaximumDate);
			Assert.Equal(newDate, picker.Date);
			Assert.Equal(picker.MaximumDate, picker.Date);
		}

		[Fact]
		public void TestMinimumDateClamping()
		{
			DatePicker picker = new DatePicker();

			picker.Date = new DateTime(1950, 1, 1);

			Assert.Equal(new DateTime(1950, 1, 1), picker.Date);

			bool dateChanged = false;
			bool minimumDateChanged = false;
			picker.PropertyChanged += (sender, e) =>
			{
				switch (e.PropertyName)
				{
					case "MinimumDate":
						minimumDateChanged = true;
						break;
					case "Date":
						dateChanged = true;
						Assert.False(minimumDateChanged);
						break;
				}
			};

			var newDate = new DateTime(2000, 1, 1);
			picker.MinimumDate = newDate;

			Assert.True(minimumDateChanged);
			Assert.True(dateChanged);

			Assert.Equal(newDate, picker.MinimumDate);
			Assert.Equal(newDate, picker.Date);
			Assert.Equal(picker.MinimumDate, picker.Date);
		}

		[Fact]
		public void TestDateClamping()
		{
			DatePicker picker = new DatePicker();

			picker.Date = new DateTime(1500, 1, 1);

			Assert.Equal(picker.MinimumDate, picker.Date);

			picker.Date = new DateTime(2500, 1, 1);

			Assert.Equal(picker.MaximumDate, picker.Date);
		}

		[Theory]
		[InlineData("MinimumDate", false)]
		[InlineData("MinimumDate", true)]
		[InlineData("MaximumDate", false)]
		[InlineData("MaximumDate", true)]
		[InlineData("Both", false)]
		[InlineData("Both", true)]
		public void SwitchingBindingContextKeepsBoundDates(string limits, bool dateFirst)
		{
			var picker = new DatePicker();
			if (dateFirst)
				picker.SetBinding(DatePicker.DateProperty, nameof(DateRange.Date));
			if (limits != "MaximumDate")
				picker.SetBinding(DatePicker.MinimumDateProperty, nameof(DateRange.Start));
			if (limits != "MinimumDate")
				picker.SetBinding(DatePicker.MaximumDateProperty, nameof(DateRange.End));
			if (!dateFirst)
				picker.SetBinding(DatePicker.DateProperty, nameof(DateRange.Date));

			var january = new DateRange(1);
			var june = new DateRange(6);
			foreach (var item in new[] { january, june, january })
			{
				picker.BindingContext = item;

				Assert.Equal(0, january.DateWrites);
				Assert.Equal(0, june.DateWrites);
				Assert.Equal(item.Date, picker.Date);
				if (limits != "MaximumDate")
					Assert.Equal(item.Start, picker.MinimumDate);
				if (limits != "MinimumDate")
					Assert.Equal(item.End, picker.MaximumDate);
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void ReplacingBoundDateRangeKeepsBoundDates(bool compiled, bool dateFirst)
		{
			var picker = new DatePicker();
			var date = compiled ? Binding.Create(static (DateRangeSource source) => source.SelectedRange.Date, BindingMode.TwoWay)
				: new Binding("SelectedRange.Date");
			if (dateFirst)
				picker.SetBinding(DatePicker.DateProperty, date);
			picker.SetBinding(DatePicker.MinimumDateProperty, compiled
				? Binding.Create(static (DateRangeSource source) => source.SelectedRange.Start) : new Binding("SelectedRange.Start"));
			picker.SetBinding(DatePicker.MaximumDateProperty, compiled
				? Binding.Create(static (DateRangeSource source) => source.SelectedRange.End) : new Binding("SelectedRange.End"));
			if (!dateFirst)
				picker.SetBinding(DatePicker.DateProperty, date);

			var january = new DateRange(1);
			var june = new DateRange(6);
			var source = new DateRangeSource { SelectedRange = january };
			picker.BindingContext = source;

			foreach (var item in new[] { june, january })
			{
				source.SelectedRange = item;

				Assert.Equal(0, january.DateWrites);
				Assert.Equal(0, june.DateWrites);
				Assert.Equal(item.Start, picker.MinimumDate);
				Assert.Equal(item.End, picker.MaximumDate);
				Assert.Equal(item.Date, picker.Date);
			}

			picker.Date = january.Start.Value.AddDays(1);
			Assert.Equal(picker.Date, january.Date);
			Assert.Equal(1, january.DateWrites);
		}

		[Theory]
		[InlineData(7)]
		[InlineData(12)]
		public void ReplacingBoundDateRangeDuringMaximumDateChangeKeepsLatestSelection(int latestDay)
		{
			var first = new DateRange(1, day: 5, endDay: 10);
			var second = new DateRange(1, day: 6, endDay: 11);
			var latest = new DateRange(1, day: latestDay, endDay: 12);
			var source = new DateRangeSource { SelectedRange = first };
			var picker = new DatePicker();
			picker.SetBinding(DatePicker.DateProperty, "SelectedRange.Date");
			picker.SetBinding(DatePicker.MinimumDateProperty, "SelectedRange.Start");
			picker.SetBinding(DatePicker.MaximumDateProperty, "SelectedRange.End");
			picker.BindingContext = source;

			picker.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(DatePicker.MaximumDate) && picker.MaximumDate == second.End)
					source.SelectedRange = latest;
			};

			source.SelectedRange = second;

			Assert.Same(latest, source.SelectedRange);
			Assert.Equal(latest.End, picker.MaximumDate);
			Assert.Equal(new DateTime(2026, 1, latestDay), picker.Date);
			Assert.Equal(0, first.DateWrites);
			Assert.Equal(0, second.DateWrites);
			Assert.Equal(0, latest.DateWrites);
		}

		[Fact]
		public void ReplacingBoundDateRangeStillClampsAnInvalidDate()
		{
			var january = new DateRange(1);
			var june = new DateRange(6, day: 15);
			var source = new DateRangeSource { SelectedRange = january };
			var picker = new DatePicker();
			picker.SetBinding(DatePicker.DateProperty, "SelectedRange.Date");
			picker.SetBinding(DatePicker.MinimumDateProperty, "SelectedRange.Start");
			picker.SetBinding(DatePicker.MaximumDateProperty, "SelectedRange.End");
			picker.BindingContext = source;

			source.SelectedRange = june;

			Assert.Equal(june.End, picker.Date);
			Assert.Equal(june.End, june.Date);
			Assert.Equal(1, june.DateWrites);
			Assert.Equal(0, january.DateWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SwitchingAncestorBindingContextKeepsBoundDate(bool compiled)
		{
			var january = new DateRange(1);
			var june = new DateRange(6);
			var picker = new DatePicker { BindingContext = new object() };
			var form = new ContentView { BindingContext = january, Content = picker };
			var relative = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(DateRange));
			if (compiled)
			{
				picker.SetBinding(DatePicker.DateProperty, static (DateRange item) => item.Date, mode: BindingMode.TwoWay, source: relative);
				picker.SetBinding(DatePicker.MaximumDateProperty, static (DateRange item) => item.End, source: relative);
			}
			else
			{
				picker.SetBinding(DatePicker.DateProperty, new Binding(nameof(DateRange.Date), source: relative));
				picker.SetBinding(DatePicker.MaximumDateProperty, new Binding(nameof(DateRange.End), source: relative));
			}
			Assert.Equal(january.Date, picker.Date);

			form.BindingContext = june;

			Assert.Equal(june.End, picker.MaximumDate);
			Assert.Equal(new DateTime(2026, 6, 5), picker.Date);
			Assert.Equal(0, june.DateWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void OpeningBoundPickerMapsTheNewDateAndLimitsFirst(bool replaceSelection)
		{
			var picker = new DatePicker();
			var january = new DateRange(1);
			var source = new DateRangeSource { SelectedRange = january };
			if (replaceSelection)
			{
				picker.SetBinding(DatePicker.IsOpenProperty, "SelectedRange.Open");
				picker.SetBinding(DatePicker.DateProperty, "SelectedRange.Date");
				picker.SetBinding(DatePicker.MaximumDateProperty, "SelectedRange.End");
				picker.BindingContext = source;
			}
			else
			{
				picker.SetBinding(DatePicker.DateProperty, nameof(DateRange.Date));
				picker.SetBinding(DatePicker.MaximumDateProperty, nameof(DateRange.End));
				picker.SetBinding(DatePicker.IsOpenProperty, nameof(DateRange.Open));
				picker.BindingContext = january;
			}
			var june = new DateRange(6) { Open = true };
			var opened = new List<(DateTime? Date, DateTime? Maximum)>();
			picker.Handler = new DatePickerOpeningHandler(opened);

			if (replaceSelection)
				source.SelectedRange = june;
			else
				picker.BindingContext = june;

			Assert.Equal((june.Date, june.End), Assert.Single(opened));
		}

		[Fact]
		public void ReentrantBoundMaximumReturningToOriginalValueStillClampsDate()
		{
			var original = new DateRange(1);
			var expanded = new DateRange(1, day: 15, endDay: 20);
			var source = new DateRangeSource { SelectedRange = original };
			var picker = new DatePicker();
			picker.SetBinding(DatePicker.DateProperty, "SelectedRange.Date");
			picker.SetBinding(DatePicker.MaximumDateProperty, "SelectedRange.End");
			picker.BindingContext = source;
			picker.DateSelected += (_, e) =>
			{
				if (e.NewDate == new DateTime(2026, 1, 15))
					expanded.End = original.End;
			};

			source.SelectedRange = expanded;

			Assert.Equal(original.End, picker.MaximumDate);
			Assert.Equal(original.End, picker.Date);
			Assert.Equal(picker.Date, expanded.Date);
		}

		[Fact]
		public void UpdatingOnlyBoundLimitsStillClampsLocalDate()
		{
			var january = new DateRange(1);
			var june = new DateRange(6);
			var source = new DateRangeSource { SelectedRange = january };
			var picker = new DatePicker { Date = january.Date };
			picker.SetBinding(DatePicker.MinimumDateProperty, "SelectedRange.Start");
			picker.SetBinding(DatePicker.MaximumDateProperty, "SelectedRange.End");
			picker.BindingContext = source;

			source.SelectedRange = june;

			Assert.Equal(june.Start, picker.Date);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingDateBindingDuringMaximumDateChangeDiscardsTheOldValue(bool compiled)
		{
			var replacement = new DateRange(1, day: 8);
			var source = new DateRangeSource { SelectedRange = new DateRange(1) };
			var picker = new DatePicker();
			picker.SetBinding(DatePicker.DateProperty, compiled
				? Binding.Create(static (DateRangeSource item) => item.SelectedRange.Date, BindingMode.TwoWay)
				: new Binding("SelectedRange.Date"));
			picker.SetBinding(DatePicker.MaximumDateProperty, "SelectedRange.End");
			picker.BindingContext = source;
			var next = new DateRange(1, day: 7, endDay: 12);
			picker.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(DatePicker.MaximumDate) && picker.MaximumDate == next.End)
					picker.SetBinding(DatePicker.DateProperty, new Binding(nameof(DateRange.Date), source: replacement));
			};

			source.SelectedRange = next;

			Assert.Equal(replacement.Date, picker.Date);
			Assert.Equal(0, replacement.DateWrites);
			Assert.Equal(0, next.DateWrites);
		}

		[Fact]
		public void CorrectingCoercedBoundDateDuringPropertyChangingKeepsSourceCorrection()
		{
			var source = new DateRange(1);
			var picker = new DatePicker { BindingContext = source, MaximumDate = source.End };
			picker.SetBinding(DatePicker.DateProperty, nameof(DateRange.Date));
			var corrected = new DateTime(2026, 1, 8);
			picker.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(DatePicker.Date) && source.Date > source.End)
					source.NotifyDateChanged(corrected);
			};

			source.NotifyDateChanged(new DateTime(2026, 1, 15));

			Assert.Equal(corrected, source.Date);
			Assert.Equal(corrected, picker.Date);
			Assert.Equal(0, source.DateWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void QueuedMultiBindingDateOnlyAppliesWhileBindingIsCurrent(bool replaceBinding)
		{
			var first = new DateRange(1);
			var next = new DateRange(1, day: 7, endDay: 12);
			var replacement = new DateRange(1, day: 8);
			var picker = new DatePicker();
			picker.SetBinding(DatePicker.DateProperty, new MultiBinding
			{
				Bindings = [new Binding(nameof(DateRange.Date))],
				Converter = new FirstDateConverter()
			});
			picker.SetBinding(DatePicker.MaximumDateProperty, nameof(DateRange.End));
			picker.BindingContext = first;
			if (replaceBinding)
			{
				picker.PropertyChanged += (_, e) =>
				{
					if (e.PropertyName == nameof(DatePicker.MaximumDate))
						picker.SetBinding(DatePicker.DateProperty, new Binding(nameof(DateRange.Date), source: replacement));
				};
			}

			picker.BindingContext = next;

			Assert.Equal(replaceBinding ? replacement.Date : next.Date, picker.Date);
			var updated = new DateTime(2026, 1, 9);
			next.NotifyDateChanged(updated);
			Assert.Equal(replaceBinding ? replacement.Date : updated, picker.Date);
			Assert.Equal(0, replacement.DateWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void MovingBetweenFormsDoesNotWriteToPreviousAncestor(bool compiled)
		{
			var first = new DateRange(1);
			var next = new DateRange(2);
			var picker = new DatePicker { BindingContext = new object() };
			var firstForm = new ContentView { BindingContext = first, Content = picker };
			var nextForm = new ContentView { BindingContext = next };
			var relative = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(DateRange));
			var fallback = new DateTime(2026, 3, 1);
			if (compiled)
			{
				picker.SetBinding(DatePicker.MaximumDateProperty, static (DateRange item) => item.End, source: relative);
				picker.SetBinding(DatePicker.DateProperty, static (DateRange item) => item.Date, mode: BindingMode.TwoWay, source: relative, fallbackValue: fallback);
			}
			else
			{
				picker.SetBinding(DatePicker.MaximumDateProperty, new Binding(nameof(DateRange.End), source: relative));
				picker.SetBinding(DatePicker.DateProperty, new Binding(nameof(DateRange.Date), source: relative) { FallbackValue = fallback });
			}
			Assert.Equal(first.Date, picker.Date);

			firstForm.Content = null;
			Assert.Equal(fallback, picker.Date);
			nextForm.Content = picker;

			Assert.Equal(next.End, picker.MaximumDate);
			Assert.Equal(next.Date, picker.Date);
			Assert.Equal(0, first.DateWrites);
			Assert.Equal(0, next.DateWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReentrantDatelessSelectionDoesNotApplySupersededDate(bool compiled)
		{
			var first = new DateRange(1);
			var next = new DateRange(1, day: 6, endDay: 11);
			var latest = new DateRange(1, endDay: 12);
			latest.NotifyDateChanged(null);
			var source = new DateRangeSource { SelectedRange = first };
			var converter = new IgnoreNullDateConverter();
			var picker = new DatePicker();
			picker.SetBinding(DatePicker.MaximumDateProperty, "SelectedRange.End");
			picker.SetBinding(DatePicker.DateProperty, compiled
				? Binding.Create(static (DateRangeSource item) => item.SelectedRange.Date, BindingMode.OneWay, converter: converter)
				: new Binding("SelectedRange.Date", BindingMode.OneWay, converter: converter));
			picker.BindingContext = source;
			picker.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(DatePicker.MaximumDate) && picker.MaximumDate == next.End)
					source.SelectedRange = latest;
			};

			source.SelectedRange = next;

			Assert.Same(latest, source.SelectedRange);
			Assert.Equal(latest.End, picker.MaximumDate);
			Assert.Equal(first.Date, picker.Date);
		}

		sealed class FirstDateConverter : IMultiValueConverter
		{
			public object Convert(object[] values, Type targetType, object parameter, System.Globalization.CultureInfo culture) => values[0];
			public object[] ConvertBack(object value, Type[] targetTypes, object parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
		}

		sealed class IgnoreNullDateConverter : IValueConverter
		{
			public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value ?? Binding.DoNothing;
			public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
		}

		sealed class DatePickerOpeningHandler(List<(DateTime? Date, DateTime? Maximum)> opened)
			: ViewHandler<DatePicker, object>(new PropertyMapper<DatePicker, DatePickerOpeningHandler>(ViewHandler.ViewMapper)
			{
				[nameof(DatePicker.IsOpen)] = (handler, picker) =>
				{
					if (picker.IsOpen)
						handler.RecordOpen(picker);
				}
			})
		{
			protected override object CreatePlatformView() => new();

			void RecordOpen(DatePicker picker) => opened.Add((picker.Date, picker.MaximumDate));
		}

		internal class DateRange(int month, int day = 5, int endDay = 10) : INotifyPropertyChanged
		{
			DateTime? _date = new DateTime(2026, month, day);
			DateTime? _end = new DateTime(2026, month, endDay);

			public DateTime? Start { get; } = new DateTime(2026, month, 1);
			public DateTime? End
			{
				get => _end;
				set
				{
					_end = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(End)));
				}
			}

			public bool Open { get; init; }
			public int DateWrites { get; private set; }
			public event PropertyChangedEventHandler PropertyChanged;

			public void NotifyDateChanged(DateTime? date)
			{
				_date = date;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Date)));
			}

			public DateTime? Date
			{
				get => _date;
				set
				{
					_date = value;
					DateWrites++;
				}
			}
		}

		internal class DateRangeSource : INotifyPropertyChanged
		{
			DateRange _selectedRange;
			public event PropertyChangedEventHandler PropertyChanged;

			public DateRange SelectedRange
			{
				get => _selectedRange;
				set
				{
					_selectedRange = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedRange)));
				}
			}
		}

		[Fact]
		public void TestDateSelected()
		{
			var picker = new DatePicker();

			bool selected = false;
			picker.DateSelected += (sender, arg) => selected = true;

			// we can be fairly sure it wont ever be 2008 again
			picker.Date = new DateTime(2008, 5, 5);

			Assert.True(selected);
		}

		readonly static object[] DateTimes = {
			new object[] { new DateTime (2006, 12, 20), new DateTime (2011, 11, 30) },
			new object[] { new DateTime (1900, 1, 1), new DateTime (1999, 01, 15) }, // Minimum Date
			new object[] { new DateTime (2006, 12, 20), new DateTime (2100, 12, 31) }, // Maximum Date
			new object[] { new DateTime (2006, 12, 20), null },
			new object[] { null, new DateTime (2006, 12, 20) },
		};

		public static IEnumerable<object[]> DateTimesData()
		{
			foreach (var o in DateTimes)
			{
				yield return o as object[];
			}
		}

		[Theory, MemberData(nameof(DateTimesData))]
		public void DatePickerSelectedEventArgs(DateTime? initialDate, DateTime? finalDate)
		{
			var datePicker = new DatePicker();
			datePicker.Date = initialDate;

			DatePicker pickerFromSender = null;
			DateTime? oldDate = new DateTime();
			DateTime? newDate = new DateTime();

			datePicker.DateSelected += (s, e) =>
			{
				pickerFromSender = (DatePicker)s;
				oldDate = e.OldDate;
				newDate = e.NewDate;
			};

			datePicker.Date = finalDate;

			Assert.Equal(datePicker, pickerFromSender);
			Assert.Equal(initialDate, oldDate);
			Assert.Equal(finalDate, newDate);
		}

		readonly static object[] DateTimesForSelectedTrigger = [
			new object[] { new DateTime (2006, 12, 20), new DateTime (2011, 11, 30), true },
			new object[] { new DateTime (1900, 1, 1), new DateTime (1999, 01, 15), true }, // Minimum Date
			new object[] { new DateTime (2006, 12, 20), new DateTime (2100, 12, 31), true }, // Maximum Date
			new object[] { new DateTime (2006, 12, 20), null, true },
			new object[] { null, new DateTime (2006, 12, 20), true },
			new object[] { new DateTime(2006, 12, 20), new DateTime (2006, 12, 20), false },
			new object[] { null, null, false },
		];

		public static IEnumerable<object[]> DateTimesForSelectedTriggerData()
		{
			foreach (var o in DateTimesForSelectedTrigger)
			{
				yield return o as object[];
			}
		}

		[Theory, MemberData(nameof(DateTimesForSelectedTriggerData))]
		public void DatePickerSelectedEventTriggered(DateTime? initialDate, DateTime? finalDate, bool shouldDateSelectedTrigger)
		{
			bool isDateSelectedTriggered = false;

			var datePicker = new DatePicker();
			datePicker.Date = initialDate;

			DateTime? oldDate = new DateTime();
			DateTime? newDate = new DateTime();

			datePicker.DateSelected += (s, e) =>
			{
				isDateSelectedTriggered = true;
			};

			datePicker.Date = finalDate;

			Assert.Equal(shouldDateSelectedTrigger, isDateSelectedTriggered);
		}

		[Fact]
		//https://bugzilla.xamarin.com/show_bug.cgi?id=32144
		public void SetNullValueDoesNotThrow()
		{
			var datePicker = new DatePicker();
			datePicker.SetValue(DatePicker.DateProperty, null);
			Assert.Null(datePicker.Date);
		}

		[Fact]
		public void SetNullableDateTime()
		{
			var datePicker = new DatePicker();
			var dateTime = new DateTime(2015, 7, 21);
			DateTime? nullableDateTime = dateTime;
			datePicker.SetValue(DatePicker.DateProperty, nullableDateTime);
			Assert.Equal(dateTime, datePicker.Date);
		}

		[Fact]
		//https://github.com/xamarin/Xamarin.Forms/issues/5784
		public void SetMaxAndMinDateTimeToNow()
		{
			var datePicker = new DatePicker();
			datePicker.SetValue(DatePicker.MaximumDateProperty, DateTime.Now);
			datePicker.SetValue(DatePicker.MinimumDateProperty, DateTime.Now);
		}
	}
}
