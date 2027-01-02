#nullable disable
using System;
using System.ComponentModel;

namespace Microsoft.Maui.Controls
{
	public class SemanticProperties
	{
		/// <summary>Bindable property for attached property <c>Description</c>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty DescriptionProperty = BindableProperty<string>.CreateCompatible("Description", typeof(SemanticProperties), default(string));

		/// <summary>Bindable property for attached property <c>Hint</c>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty HintProperty = BindableProperty<string>.CreateCompatible("Hint", typeof(SemanticProperties), default(string));

		/// <summary>Bindable property for attached property <c>HeadingLevel</c>.</summary>
		[BindableProperty<SemanticHeadingLevel>]
		public static readonly BindableProperty HeadingLevelProperty = BindableProperty<SemanticHeadingLevel>.CreateCompatible("HeadingLevel", typeof(SemanticProperties), SemanticHeadingLevel.None);

		public static string GetDescription(BindableObject bindable)
		{
			return bindable.GetValue((BindableProperty<string>)DescriptionProperty);
		}

		public static void SetDescription(BindableObject bindable, string value)
		{
			bindable.SetValue((BindableProperty<string>)DescriptionProperty, value);
		}

		public static string GetHint(BindableObject bindable)
		{
			return bindable.GetValue((BindableProperty<string>)HintProperty);
		}

		public static void SetHint(BindableObject bindable, string value)
		{
			bindable.SetValue((BindableProperty<string>)HintProperty, value);
		}

		public static SemanticHeadingLevel GetHeadingLevel(BindableObject bindable)
		{
			return bindable.GetValue((BindableProperty<SemanticHeadingLevel>)HeadingLevelProperty);
		}

		public static void SetHeadingLevel(BindableObject bindable, SemanticHeadingLevel value)
		{
			bindable.SetValue((BindableProperty<SemanticHeadingLevel>)HeadingLevelProperty, value);
		}

		static BindableProperty[] _semanticPropertiesToWatch = new[]
		{
			SemanticProperties.DescriptionProperty,
			SemanticProperties.HintProperty,
			SemanticProperties.HeadingLevelProperty,
#pragma warning disable CS0618 // Type or member is obsolete
			AutomationProperties.NameProperty,
			AutomationProperties.LabeledByProperty,
			AutomationProperties.HelpTextProperty,
#pragma warning restore CS0618 // Type or member is obsolete
			AutomationProperties.IsInAccessibleTreeProperty,
		};

		// https://github.com/dotnet/maui/issues/9156
		// this is currently required because you can't bind to an attached property
		internal static ActionDisposable FakeBindSemanticProperties(BindableObject source, BindableObject dest)
		{
			foreach (var bp in _semanticPropertiesToWatch)
			{
				CopyProperty(bp, source, dest);
			}

			var weakDest = new WeakReference<BindableObject>(dest);
			source.PropertyChanged += PropagateSemanticProperties;

			// The BindingContext on the template might get changed if the
			// platform is recycling the views so we need to detach the grid
			// from watching the FlyoutItem that it's associated with
			return new ActionDisposable(() => source.PropertyChanged -= PropagateSemanticProperties);

			void PropagateSemanticProperties(Object sender, PropertyChangedEventArgs args)
			{
				if (!weakDest.TryGetTarget(out var target))
				{
					source.PropertyChanged -= PropagateSemanticProperties;
					return;
				}

				foreach (var bp in _semanticPropertiesToWatch)
				{
					if (args.Is(bp))
						CopyProperty(bp, source, target);
				}
			}

			void CopyProperty(BindableProperty bp, BindableObject source, BindableObject dest)
			{
				if (source.IsSet(bp))
					dest.SetValue(bp, source.GetValue(bp));
			}
		}

#nullable enable
		internal static Semantics? UpdateSemantics(BindableObject bindable, Semantics? semantics)
		{
			if (!bindable.IsSet(HintProperty) &&
				!bindable.IsSet(DescriptionProperty) &&
				!bindable.IsSet(HeadingLevelProperty))
			{
				return null;
			}

			semantics ??= new Semantics();
			semantics.Description = GetDescription(bindable);
			semantics.HeadingLevel = GetHeadingLevel(bindable);
			semantics.Hint = GetHint(bindable);
			return semantics;
		}
	}
}
