using System;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class WeakEventProxyFinalizerTests : BaseTestFixture
	{
		public static TheoryData<string> Elements => new()
		{
			nameof(Label),
			nameof(BoxView),
			nameof(Border),
			nameof(Grid),
			nameof(Rectangle),
			nameof(Path),
			nameof(Picker),
			nameof(SwipeView),
			nameof(IndicatorView),
			nameof(ShellContent),
			nameof(LinearGradientBrush),
			nameof(TransformGroup),
			nameof(PathGeometry),
		};

		static BindableObject Create(string name) => name switch
		{
			nameof(Label) => new Label { Text = "Text" },
			nameof(BoxView) => new BoxView(),
			nameof(Border) => new Border(),
			nameof(Grid) => new Grid(),
			nameof(Rectangle) => new Rectangle(),
			nameof(Path) => new Path(),
			nameof(Picker) => new Picker(),
			nameof(SwipeView) => new SwipeView(),
			nameof(IndicatorView) => new IndicatorView(),
			nameof(ShellContent) => new ShellContent(),
			nameof(LinearGradientBrush) => new LinearGradientBrush { GradientStops = { new GradientStop(Colors.Red, 0) } },
			nameof(TransformGroup) => new TransformGroup { Children = { new ScaleTransform(2, 2) } },
			nameof(PathGeometry) => new PathGeometry(),
			_ => throw new ArgumentOutOfRangeException(nameof(name)),
		};

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateTrackingResurrection(string name)
			=> new(Create(name), trackResurrection: true);

		[Theory]
		[MemberData(nameof(Elements))]
		public void IsCollectedWithoutWaitingForFinalization(string name)
		{
			// A long weak reference stays alive while its target waits in the finalization queue, so this fails
			// for a finalizable object: it would survive this collection and only go away in the next one.
			var reference = CreateTrackingResurrection(name);

			GC.Collect();

			Assert.False(reference.IsAlive, $"{name} survived a collection, so it is finalizable.");
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateWithBackground(Brush background)
			=> new(new Label { Background = background }, trackResurrection: true);

		[Fact]
		public void SubscribedElementIsCollectedWithoutWaitingForFinalization()
		{
			var background = new SolidColorBrush(Colors.Red);
			var reference = CreateWithBackground(background);

			GC.Collect();

			Assert.False(reference.IsAlive, "A Label subscribed to its background survived a collection.");
			GC.KeepAlive(background);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void CreateLabelsWithBackground(Brush background, int count)
		{
			for (int i = 0; i < count; i++)
			{
				_ = new Label { Background = background };
			}
		}

		[Fact]
		public void CollectedElementsUnsubscribeFromLongLivedSource()
		{
			// Like a brush from App.Resources: it outlives every element using it and never raises PropertyChanged,
			// so nothing else would ever prune the subscriptions of the elements that were collected.
			var background = new SolidColorBrush(Colors.Red);
			var baseline = PropertyChangedSubscriberCount(background);

			CreateLabelsWithBackground(background, 10);
			Assert.Equal(baseline + 10, PropertyChangedSubscriberCount(background));

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.Equal(baseline, PropertyChangedSubscriberCount(background));
			GC.KeepAlive(background);
		}

		[Fact]
		public void LiveElementStaysSubscribed()
		{
			var background = new SolidColorBrush(Colors.Red);
			var label = new Label { Background = background };
			var changes = 0;
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Background))
					changes++;
			};

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			background.Color = Colors.Blue;

			Assert.Equal(1, changes);
			GC.KeepAlive(label);
		}

		static int PropertyChangedSubscriberCount(BindableObject source)
		{
			var field = typeof(BindableObject).GetField(nameof(BindableObject.PropertyChanged), BindingFlags.Instance | BindingFlags.NonPublic);
			return (field.GetValue(source) as PropertyChangedEventHandler)?.GetInvocationList().Length ?? 0;
		}
	}
}
