using System;
using System.Collections.Generic;
using Microsoft.Maui.Controls.Shapes;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class DeferredDefaultValueCreationTests : BaseTestFixture
	{
		sealed class Owner : BindableObject
		{
		}

		sealed class Recorder
		{
			public int Created;
			public readonly List<(object Old, object New)> Changes = new();
		}

		static BindableProperty CreateUntyped(Recorder recorder, bool defer)
		{
			var property = BindableProperty.Create("Foo", typeof(List<int>), typeof(Owner), null,
				propertyChanged: (_, o, n) => recorder.Changes.Add((o, n)),
				defaultValueCreator: _ =>
				{
					recorder.Created++;
					return new List<int>();
				});
			return defer ? property.WithDeferredDefaultValueCreation() : property;
		}

		static BindableProperty CreateTyped(Recorder recorder)
			=> BindableProperty<List<int>>.Create("Foo", typeof(Owner),
				propertyChanged: (_, o, n) => recorder.Changes.Add((o, n)),
				defaultValueCreator: _ =>
				{
					recorder.Created++;
					return new List<int>();
				}).WithDeferredDefaultValueCreation();

		public static IEnumerable<object[]> Kinds() => new[] { new object[] { false }, new object[] { true } };

		static BindableProperty Create(Recorder recorder, bool typed) => typed ? CreateTyped(recorder) : CreateUntyped(recorder, defer: true);

		static void Set(BindableObject bindable, BindableProperty property, List<int> value, bool typed)
		{
			if (typed)
				bindable.SetValue((BindableProperty<List<int>>)property, value);
			else
				bindable.SetValue(property, value);
		}

		static List<int> Get(BindableObject bindable, BindableProperty property, bool typed)
			=> typed ? bindable.GetValue((BindableProperty<List<int>>)property) : (List<int>)bindable.GetValue(property);

		[Theory]
		[MemberData(nameof(Kinds))]
		public void SettingDoesNotCreateTheDefault(bool typed)
		{
			var recorder = new Recorder();
			var property = Create(recorder, typed);
			var bindable = new Owner();
			var value = new List<int>();

			Set(bindable, property, value, typed);

			Assert.Same(value, Get(bindable, property, typed));
			Assert.True(bindable.IsSet(property));
			Assert.Equal(0, recorder.Created);
			// The first write reports the property's DefaultValue as the old value.
			Assert.Equal(new (object, object)[] { (null, value) }, recorder.Changes);
		}

		[Fact]
		public void StyleValuesDoNotCreateTheDefault()
		{
			var recorder = new Recorder();
			var property = CreateUntyped(recorder, defer: true);
			var bindable = new Owner();
			var styled = new List<int>();
			var local = new List<int>();

			bindable.SetValue(property, styled, new SetterSpecificity(0, 0, 0, 1));
			bindable.SetValue(property, local);

			Assert.Same(local, bindable.GetValue(property));
			Assert.Equal(0, recorder.Created);

			bindable.ClearValue(property);

			Assert.Same(styled, bindable.GetValue(property));
			Assert.Equal(1, recorder.Created);
		}

		[Theory]
		[MemberData(nameof(Kinds))]
		public void ClearValueRestoresACreatedDefault(bool typed)
		{
			var recorder = new Recorder();
			var property = Create(recorder, typed);
			var bindable = new Owner();
			var value = new List<int>();
			Set(bindable, property, value, typed);
			recorder.Changes.Clear();

			bindable.ClearValue(property);

			Assert.Equal(1, recorder.Created);
			var restored = Get(bindable, property, typed);
			Assert.NotNull(restored);
			Assert.NotSame(value, restored);
			Assert.Same(restored, Get(bindable, property, typed));
			Assert.False(bindable.IsSet(property));
			Assert.Equal(new (object, object)[] { (value, restored) }, recorder.Changes);
			Assert.Equal(1, recorder.Created);
		}

		[Theory]
		[MemberData(nameof(Kinds))]
		public void SettingTheDefaultValueCreatesTheDefault(bool typed)
		{
			var recorder = new Recorder();
			var property = Create(recorder, typed);
			var bindable = new Owner();

			// Equal to the placeholder: compared with the created default instead, so the change is still raised.
			Set(bindable, property, null, typed);

			Assert.Equal(1, recorder.Created);
			Assert.Single(recorder.Changes);
			Assert.NotNull(recorder.Changes[0].Old);
			Assert.Null(recorder.Changes[0].New);
			Assert.Null(Get(bindable, property, typed));
		}

		[Fact]
		public void ReadingTheDefaultBeforeSettingCreatesItOnce()
		{
			var recorder = new Recorder();
			var property = CreateUntyped(recorder, defer: true);
			var bindable = new Owner();

			var created = bindable.GetValue(property);
			var value = new List<int>();
			bindable.SetValue(property, value);
			bindable.ClearValue(property);

			Assert.Equal(1, recorder.Created);
			Assert.Same(created, bindable.GetValue(property));
			Assert.Equal(new (object, object)[] { (created, value), (value, created) }, recorder.Changes);
		}

		[Fact]
		public void PropertiesThatDoNotDeferCreateTheDefaultWhenSet()
		{
			var recorder = new Recorder();
			var property = CreateUntyped(recorder, defer: false);
			var bindable = new Owner();
			var value = new List<int>();

			bindable.SetValue(property, value);

			Assert.Equal(1, recorder.Created);
			Assert.Single(recorder.Changes);
			Assert.NotNull(recorder.Changes[0].Old);
		}

		[Fact]
		public void BorderStrokeShapeDefaultIsCreatedOnlyWhenNeeded()
		{
			var border = new Border();
			var shape = new RoundRectangle();

			border.StrokeShape = shape;

			Assert.Same(shape, border.StrokeShape);
			Assert.True(HasDeferredDefault(border, Border.StrokeShapeProperty));

			border.ClearValue(Border.StrokeShapeProperty);

			Assert.False(HasDeferredDefault(border, Border.StrokeShapeProperty));
			Assert.IsType<Rectangle>(border.StrokeShape);
		}

		[Fact]
		public void GridDefinitionsDefaultIsCreatedOnlyWhenNeeded()
		{
			var grid = new Grid();
			var rows = new RowDefinitionCollection(new RowDefinition(GridLength.Auto));

			grid.RowDefinitions = rows;

			Assert.Same(rows, grid.RowDefinitions);
			Assert.True(HasDeferredDefault(grid, Grid.RowDefinitionsProperty));

			grid.ClearValue(Grid.RowDefinitionsProperty);

			Assert.False(HasDeferredDefault(grid, Grid.RowDefinitionsProperty));
			Assert.Empty(grid.RowDefinitions);
			Assert.NotSame(rows, grid.RowDefinitions);
		}

		[Fact]
		public void StyledVisualStateGroupsDoNotCreateTheDefaultList()
		{
			var groups = new VisualStateGroupList { new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = "Normal" }, new VisualState { Name = "Disabled" } } } };
			var style = new Style(typeof(Label)) { Setters = { new Setter { Property = VisualStateManager.VisualStateGroupsProperty, Value = groups } } };
			var label = new Label { Style = style };

			Assert.True(HasDeferredDefault(label, VisualStateManager.VisualStateGroupsProperty));
			Assert.True(VisualStateManager.GoToState(label, "Disabled"));
			// Reads of the effective value leave the default deferred.
			Assert.True(HasDeferredDefault(label, VisualStateManager.VisualStateGroupsProperty));
			Assert.False(VisualStateManager.GetVisualStateGroups(label).IsDefault);

			label.Style = null;

			Assert.False(HasDeferredDefault(label, VisualStateManager.VisualStateGroupsProperty));
			var restored = VisualStateManager.GetVisualStateGroups(label);
			Assert.True(restored.IsDefault);
			Assert.Same(label, restored.VisualElement);
		}

		[Fact]
		public void FontSizeDefaultIsCreatedOnlyWhenNeeded()
		{
			var label = new Label();
			var computed = new Label().FontSize;

			label.FontSize = computed + 10;

			Assert.Equal(computed + 10, label.FontSize);
			Assert.True(HasDeferredDefault(label, Label.FontSizeProperty));

			label.ClearValue(Label.FontSizeProperty);

			Assert.False(HasDeferredDefault(label, Label.FontSizeProperty));
			Assert.Equal(computed, label.FontSize);
		}

		[Fact]
		public void ItemsLayoutDefaultIsCreatedOnlyWhenNeeded()
		{
			var collectionView = new CollectionView();
			var layout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);

			collectionView.ItemsLayout = layout;

			Assert.Same(layout, collectionView.ItemsLayout);
			Assert.True(HasDeferredDefault(collectionView, StructuredItemsView.ItemsLayoutProperty));

			collectionView.ClearValue(StructuredItemsView.ItemsLayoutProperty);

			Assert.False(HasDeferredDefault(collectionView, StructuredItemsView.ItemsLayoutProperty));
			Assert.IsType<LinearItemsLayout>(collectionView.ItemsLayout);
		}

		[Fact]
		public void RestoredGridDefinitionsDefaultIsSubscribedOnce()
		{
			var grid = new Grid();
			grid.RowDefinitions = new RowDefinitionCollection(new RowDefinition(GridLength.Auto));
			grid.ClearValue(Grid.RowDefinitionsProperty);
			var restored = grid.RowDefinitions;
			int invalidated = 0;
			grid.MeasureInvalidated += (_, _) => invalidated++;

			restored.Add(new RowDefinition(GridLength.Star));

			Assert.Equal(1, invalidated);

			grid.RowDefinitions = new RowDefinitionCollection();
			invalidated = 0;
			restored.Add(new RowDefinition(GridLength.Star));

			Assert.Equal(0, invalidated);
		}

		[Fact]
		public void ThrowingCreatorLeavesTheDefaultDeferred()
		{
			bool fail = true;
			var property = BindableProperty.Create("Foo", typeof(List<int>), typeof(Owner), null,
				defaultValueCreator: _ => fail ? throw new InvalidOperationException() : new List<int>()).WithDeferredDefaultValueCreation();
			var bindable = new Owner();
			bindable.SetValue(property, new List<int>());

			Assert.Throws<InvalidOperationException>(() => bindable.ClearValue(property));
			fail = false;
			bindable.ClearValue(property);

			Assert.NotNull(bindable.GetValue(property));
		}

		[Fact]
		public void WritingAtDefaultSpecificityReplacesTheDeferredDefault()
		{
			var recorder = new Recorder();
			var property = CreateUntyped(recorder, defer: true);
			var bindable = new Owner();
			var local = new List<int>();
			var asDefault = new List<int>();

			bindable.SetValue(property, local);
			bindable.SetValue(property, asDefault, SetterSpecificity.DefaultValue);
			bindable.ClearValue(property);

			Assert.Same(asDefault, bindable.GetValue(property));
			Assert.Equal(0, recorder.Created);
		}

		static bool HasDeferredDefault(BindableObject bindable, BindableProperty property)
		{
			// The enumerator reads values above the default without creating it.
			using var enumerator = bindable.GetLocalValueEnumerator();
			while (enumerator.MoveNext())
				if (enumerator.Current.Property == property)
					return (enumerator.Current.Attributes & BindableObject.BindableContextAttributes.IsDefaultValueDeferred) != 0;
			return false;
		}
	}
}
