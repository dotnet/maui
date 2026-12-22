#nullable disable
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.StyleSheets;

namespace Microsoft.Maui.Controls
{
	/// <summary>Represents an <see cref="Element"/> with base functionality for <see cref="Page"/> navigation. Does not necessarily render on screen.</summary>
	/// <remarks>Not meant to be used directly. Instead, opt to use derived types, such as <see cref="View"/>.</remarks>
	public class NavigableElement : StyleableElement, INavigationProxy
	{
		// Until something sets Navigation, it is a NavigationProxy the element creates on first read: most elements are
		// never asked, so they need neither the proxy nor a context for it.
		static readonly BindablePropertyKey NavigationPropertyKey = CreateNavigationPropertyKey();

		static BindablePropertyKey CreateNavigationPropertyKey()
		{
			var key = BindableProperty<INavigation>.CreateReadOnlyCompatible(nameof(Navigation), typeof(NavigableElement), default(INavigation));
			((BindableProperty<INavigation>)key.BindableProperty).WithInstanceDefault(static bindable => (bindable as NavigableElement)?.GetOrCreateDefaultNavigation(),
				static bindable => bindable is NavigableElement);
			return key;
		}

		/// <summary>Bindable property for <see cref="Navigation"/>.</summary>
		[BindableProperty<INavigation>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty NavigationProperty = NavigationPropertyKey.BindableProperty;

		/// <inheritdoc cref="StyleableElement.StyleProperty" />
		[BindableProperty<Style>]
		public static readonly new BindableProperty StyleProperty = StyleableElement.StyleProperty;

		internal NavigableElement()
		{
		}

		NavigationProxy _defaultNavigation;

		NavigationProxy GetOrCreateDefaultNavigation()
		{
			if (_defaultNavigation is null)
			{
				_defaultNavigation = new NavigationProxy();
				_defaultNavigation.Inner = FindNavigationParent()?.NavigationProxy;
			}

			return _defaultNavigation;
		}

		INavigationProxy FindNavigationParent()
		{
			Element parent = Parent;
			while (parent != null)
			{
				if (parent is INavigationProxy proxy)
					return proxy;
				parent = parent.RealParent;
			}

			return null;
		}

		/// <summary>Gets the object responsible for handling stack-based navigation.</summary>
		/// <remarks>Binds to the <see cref="NavigationProperty"/> <see cref="BindableProperty"/>.</remarks>
		public INavigation Navigation
		{
			get { return GetValue((BindableProperty<INavigation>)NavigationProperty); }
			internal set { SetValueTyped<INavigation>(NavigationPropertyKey, value); }
		}

		/// <summary>Gets the cast of <see cref="Navigation"/> to a <see cref="Maui.Controls.Internals.NavigationProxy"/>.</summary>
		/// <remarks>
		///		<para>Determines whether the element will proxy navigation calls.</para>
		///		<para>For internal use by .NET MAUI.</para>
		/// </remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public NavigationProxy NavigationProxy
		{
			get { return Navigation as NavigationProxy; }
		}


		/// <summary>Raises the (internal) <c>ParentSet</c> event.</summary>
		/// <remarks>
		/// Will set the <see cref="NavigationProxy">NavigationProxy's</see> inner navigation object to closest topmost element capable of handling navigation calls.
		/// </remarks>
		/// <seealso cref="Element.OnParentSet"/>
		protected override void OnParentSet()
		{
			base.OnParentSet();

			// A default proxy not created yet finds its parent's when it is.
			if (_defaultNavigation is null && GetContext(NavigationProperty) is null)
				return;

			INavigationProxy navProxy = FindNavigationParent();

			if (navProxy != null)
			{
				NavigationProxy.Inner = navProxy.NavigationProxy;
			}
			else
			{
				NavigationProxy.Inner = null;
			}
		}
	}
}
