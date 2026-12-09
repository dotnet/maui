#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Maui.ApplicationModel;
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
			var sheets = CollectStyleSheets();
			EvaluateNewMediaQueries(sheets);
			ApplyStyleSheets(sheets, this);
		}

		/// <summary>
		/// Evaluates @media conditions of sheets that came into scope after the window was sized,
		/// so they don't wait for the next window resize or theme change.
		/// </summary>
		void EvaluateNewMediaQueries(List<StyleSheet> sheets)
		{
			Window window = null;
			bool lookedUpWindow = false;
			foreach (var sheet in sheets)
			{
				if (sheet.HasEvaluatedMediaQueries || sheet.MediaGroups == null || sheet.MediaGroups.Count == 0)
					continue;

				if (!lookedUpWindow)
				{
					lookedUpWindow = true;
					for (Element e = this; e != null; e = e.Parent)
					{
						if (e is Window w)
						{
							window = w;
							break;
						}
					}
				}

				if (window == null || window.Width <= 0 || window.Height <= 0)
					return;

				sheet.EvaluateMediaQueries(window.Width, window.Height, Application.Current?.RequestedTheme ?? AppTheme.Unspecified);
			}
		}

		/// <summary>
		/// Re-evaluates @media conditions for all stylesheets in scope.
		/// Called when window size changes or theme changes.
		/// If any condition changed state, re-applies stylesheets.
		/// </summary>
		internal void EvaluateMediaQueriesAndReapply(double windowWidth, double windowHeight, AppTheme appTheme)
		{
			var sheets = CollectStyleSheets();
			bool anyChanged = false;
			foreach (var sheet in sheets)
			{
				if (sheet.EvaluateMediaQueries(windowWidth, windowHeight, appTheme))
					anyChanged = true;
			}

			// Sheets declared on descendants (e.g. a ContentView's resources) carry @media rules too
			HashSet<StyleSheet> evaluated = null;
			foreach (var descendant in Descendants())
			{
				var descendantSheets = (descendant as IResourcesProvider)?.GetStyleSheets();
				if (descendantSheets == null)
					continue;
				foreach (var sheet in descendantSheets)
				{
					evaluated ??= new HashSet<StyleSheet>(sheets);
					if (evaluated.Add(sheet) && sheet.EvaluateMediaQueries(windowWidth, windowHeight, appTheme))
						anyChanged = true;
				}
			}
			if (anyChanged)
				ApplyStyleSheets(sheets, this);
		}

		List<StyleSheet> CollectStyleSheets()
		{
			var sheets = new List<StyleSheet>();
			Element parent = this;
			while (parent != null)
			{
				var resourceProvider = parent as IResourcesProvider;
				var vpSheets = resourceProvider?.GetStyleSheets();
				if (vpSheets != null)
					sheets.AddRange(vpSheets);
				parent = parent.Parent;
			}
			return sheets;
		}

		static void MergeVariables(ref Dictionary<string, string> mergedVariables, Dictionary<string, string> vars)
		{
			if (vars == null || vars.Count == 0)
				return;
			mergedVariables ??= new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (var kvp in vars)
				mergedVariables[kvp.Key] = kvp.Value;
		}

		void ApplyStyleSheets(List<StyleSheet> sheets, IVisualTreeElement element)
		{
			// Merge CSS custom properties from all sheets (parent sheets first, child sheets override)
			Dictionary<string, string> mergedVariables = null;
			if (sheets != null)
			{
				for (var i = sheets.Count - 1; i >= 0; i--)
				{
					MergeVariables(ref mergedVariables, sheets[i].Variables);

					// Variables declared in active @media blocks override the sheet's base variables
					var mediaGroups = sheets[i].MediaGroups;
					if (mediaGroups != null)
					{
						foreach (var mg in mediaGroups)
						{
							if (mg.IsActive)
								MergeVariables(ref mergedVariables, mg.Variables);
						}
					}
				}
			}

			for (var i = (sheets?.Count ?? 0) - 1; i >= 0; i--)
			{
				if (element is Element el)
					sheets[i].Apply(el, mergedVariables);
			}

			foreach (var child in element.GetVisualChildren())
			{
				var mergedSheets = sheets;
				var resourceProvider = child as IResourcesProvider;
				var childSheets = resourceProvider?.GetStyleSheets();
				if (childSheets?.Any() ?? false)
				{
					if (child is Element childElement)
						childElement.EvaluateNewMediaQueries(new List<StyleSheet>(childSheets));
					mergedSheets = new List<StyleSheet>(childSheets);
					mergedSheets.AddRange(sheets);
				}
				ApplyStyleSheets(mergedSheets, child);
			}
		}
	}
}