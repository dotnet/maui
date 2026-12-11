#nullable disable
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Maui.Controls.StyleSheets;

namespace Microsoft.Maui.Controls
{
	public partial class Element : IStyleSelectable
	{
		/// <inheritdoc/>
		IEnumerable<IStyleSelectable> IStyleSelectable.Children => LogicalChildrenInternal;

		/// <inheritdoc/>
		IList<string> IStyleSelectable.Classes => null;

		/// <inheritdoc/>
		string IStyleSelectable.Id => StyleId;

		string[] _styleSelectableNameAndBaseNames;

		/// <inheritdoc/>
		string[] IStyleSelectable.NameAndBases
		{
			get
			{
				if (_styleSelectableNameAndBaseNames == null)
				{
					var list = new List<string>();
					var t = GetType();
					while (t != typeof(BindableObject))
					{
						list.Add(t.Name);
						t = t.BaseType;
					}
					_styleSelectableNameAndBaseNames = list.ToArray();
				}
				return _styleSelectableNameAndBaseNames;
			}
		}

		/// <inheritdoc/>
		IStyleSelectable IStyleSelectable.Parent => Parent;

		//on parent set, or on parent stylesheet changed, reapply all
		internal void ApplyStyleSheets()
		{
			List<StyleSheet> sheets = null;
			Element parent = this;
			while (parent != null)
			{
				var vpSheets = (parent as IResourcesProvider)?.GetStyleSheets();
				if (vpSheets != null)
					(sheets ??= new List<StyleSheet>(vpSheets.Count)).AddRange(vpSheets);
				parent = parent.Parent;
			}

			ApplyStyleSheets(sheets, this);
		}

		// sheets may be null when no ancestor declares any stylesheet
		void ApplyStyleSheets(List<StyleSheet> sheets, IVisualTreeElement element)
		{
			if (sheets is not null && element is BindableObject bo)
			{
				for (var i = sheets.Count - 1; i >= 0; i--)
					//FIXME: is it ok to ignore specificty here ?
					((IStyle)sheets[i]).Apply(bo, new SetterSpecificity());
			}

			var children = element.GetVisualChildren();
			for (var i = 0; i < children.Count; i++)
			{
				var child = children[i];
				var mergedSheets = sheets;
				var childSheets = (child as IResourcesProvider)?.GetStyleSheets();
				if (childSheets != null)
				{
					mergedSheets = new List<StyleSheet>(childSheets);
					if (sheets != null)
						mergedSheets.AddRange(sheets);
				}
				ApplyStyleSheets(mergedSheets, child);
			}
		}
	}
}