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

		// The top of the tree, and every element that declares stylesheets: like the document element in browsers,
		// :root then matches the top of the tree each stylesheet applies to.
		bool IStyleSelectable.IsCssRoot => Parent is null or Window or Application || (this as IResourcesProvider)?.GetStyleSheets() != null;

		bool IStyleSelectable.IsInState(CssPseudoClass pseudoClass) => IsInCssState(pseudoClass);

		private protected virtual bool IsInCssState(CssPseudoClass pseudoClass) => false;

		/// <summary>
		/// Set once the first enhanced CSS stylesheet is created. Until then the enhanced cascade has nothing to apply, so
		/// per-element paths (property, child and parent changes) skip it without reading the feature switches.
		/// </summary>
		internal static bool HasEnhancedStyleSheets { get; set; }

		//on parent set, or on parent stylesheet changed, reapply all
		internal void ApplyStyleSheets(bool parentChanged = false)
		{
			if (HasEnhancedStyleSheets && RuntimeFeature.IsEnhancedCssEnabled && RuntimeFeature.IsCssEnabled)
			{
				CssCascade.ApplyInScope(this, parentChanged);
				return;
			}

			ApplyStyleSheets(GetStyleSheetsInScope(), this);
		}

		void OnCssChildrenChanged()
		{
			if (HasEnhancedStyleSheets && RuntimeFeature.IsEnhancedCssEnabled && RuntimeFeature.IsCssEnabled)
				CssCascade.OnChildrenChanged(this);
		}

		/// <summary>Returns the sheets in scope, or <see langword="null"/>. Cascade order is ancestor first, preserving insertion order within each scope.</summary>
		internal List<StyleSheet> GetStyleSheetsInScope(bool cascadeOrder = false)
		{
			List<StyleSheet> sheets = null;
			Element parent = this;
			while (parent != null)
			{
				var vpSheets = (parent as IResourcesProvider)?.GetStyleSheets();
				if (vpSheets != null)
				{
					sheets ??= new List<StyleSheet>(vpSheets.Count);
					var start = sheets.Count;
					sheets.AddRange(vpSheets);
					if (cascadeOrder)
						sheets.Reverse(start, sheets.Count - start);
				}
				parent = parent.Parent;
			}
			if (cascadeOrder)
				sheets?.Reverse();
			return sheets;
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