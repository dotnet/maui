using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Diagnostics;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.UnitTests.Layouts
{
	[Category(TestCategory.Core, TestCategory.Layout)]
	public class LayoutDiagnosticsTests
	{
		[Fact]
		public void MeasureAndArrangeEmitActivitiesWithTagsWhenListening()
		{
			var diagnostics = CreateDiagnosticsManager(new TestMeterFactory());
			var view = CreateView(diagnostics);

			var activities = new List<Activity>();
			using var listener = new ActivityListener
			{
				ShouldListenTo = source => ReferenceEquals(source, diagnostics.ActivitySource),
				Sample = (ref ActivityCreationOptions<ActivityContext> options) => ActivitySamplingResult.AllData,
				ActivityStopped = activities.Add,
			};
			ActivitySource.AddActivityListener(listener);

			using (DiagnosticInstrumentation.StartLayoutMeasure(view))
			{
			}

			using (DiagnosticInstrumentation.StartLayoutArrange(view))
			{
			}

			Assert.Collection(activities,
				measure =>
				{
					Assert.Equal($"Measure {nameof(ViewStub)}", measure.OperationName);
					Assert.Equal(typeof(ViewStub).FullName, measure.GetTagItem("element.type"));
				},
				arrange =>
				{
					Assert.Equal($"Arrange {nameof(ViewStub)}", arrange.OperationName);
					Assert.Equal(typeof(ViewStub).FullName, arrange.GetTagItem("element.type"));
				});
		}

		[Fact]
		public void MeasureAndArrangeRecordMetricsWhenListening()
		{
			var diagnostics = CreateDiagnosticsManager(new TestMeterFactory());
			var view = CreateView(diagnostics);

			var measurements = new List<(string Name, int Value, object Tag)>();
			using var meterListener = new MeterListener
			{
				InstrumentPublished = (instrument, listener) =>
				{
					if (ReferenceEquals(instrument.Meter, diagnostics.Meter))
					{
						listener.EnableMeasurementEvents(instrument);
					}
				}
			};
			meterListener.SetMeasurementEventCallback<int>((instrument, value, tags, state) =>
			{
				object tag = null;
				foreach (var t in tags)
				{
					if (t.Key == "element.type")
					{
						tag = t.Value;
					}
				}
				measurements.Add((instrument.Name, value, tag));
			});
			meterListener.Start();

			using (DiagnosticInstrumentation.StartLayoutMeasure(view))
			{
			}

			using (DiagnosticInstrumentation.StartLayoutArrange(view))
			{
			}

			// Histograms are only recorded alongside an activity, so only the counters are expected here
			Assert.Equal(
				new[]
				{
					("maui.layout.measure_count", 1, (object)typeof(ViewStub).FullName),
					("maui.layout.arrange_count", 1, (object)typeof(ViewStub).FullName),
				},
				measurements);
		}

		[Fact]
		public void MeasureAndArrangeEmitNothingWithoutListeners()
		{
			var diagnostics = CreateDiagnosticsManager(meterFactory: null);
			var view = CreateView(diagnostics);

			var measure = DiagnosticInstrumentation.StartLayoutMeasure(view);
			var arrange = DiagnosticInstrumentation.StartLayoutArrange(view);

			Assert.NotNull(measure);
			Assert.NotNull(arrange);
			Assert.False(measure.Value.IsEnabled(diagnostics));
			Assert.False(arrange.Value.IsEnabled(diagnostics));

			measure.Value.Dispose();
			arrange.Value.Dispose();
		}

		[Fact]
		public void InstrumentationIsSkippedWithoutDiagnosticsManager()
		{
			var view = new ViewStub();

			Assert.Null(DiagnosticInstrumentation.StartLayoutMeasure(view));
			Assert.Null(DiagnosticInstrumentation.StartLayoutArrange(view));
		}

		static DiagnosticsManager CreateDiagnosticsManager(IMeterFactory meterFactory) =>
			new DiagnosticsManager(
				new IDiagnosticMetrics[] { new LayoutDiagnosticMetrics() },
				new IDiagnosticTagger[] { new ViewDiagnosticTagger() },
				meterFactory);

		static ViewStub CreateView(IDiagnosticsManager diagnostics)
		{
			var services = new ServiceCollection()
				.AddSingleton(diagnostics)
				.BuildServiceProvider();

			var context = Substitute.For<IMauiContext>();
			context.Services.Returns(services);

			var handler = Substitute.For<IViewHandler>();
			handler.MauiContext.Returns(context);

			return new ViewStub { Handler = handler };
		}

		sealed class TestMeterFactory : IMeterFactory
		{
			readonly List<Meter> _meters = new();

			public Meter Create(MeterOptions options)
			{
				var meter = new Meter(options);
				_meters.Add(meter);
				return meter;
			}

			public void Dispose()
			{
				foreach (var meter in _meters)
				{
					meter.Dispose();
				}
			}
		}
	}
}
