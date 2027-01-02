#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// An abstract base class for all bindings providing <see cref="BindingMode" /> selection, fallback/target null values, and formatting support.
	/// </summary>
	/// <remarks>
	/// This class underlies concrete binding implementations (e.g., <see cref="Binding"/>, <see cref="MultiBinding"/>) and supplies common features such as
	/// binding mode control, string formatting and thread-safe collection synchronization helpers.
	/// </remarks>
	public abstract partial class BindingBase : IBinding
	{
		static readonly ConditionalWeakTable<IEnumerable, CollectionSynchronizationContext> SynchronizedCollections = new ConditionalWeakTable<IEnumerable, CollectionSynchronizationContext>();

		[ThreadStatic]
		static Stack<(BindingBase Binding, object Owner)> s_sourceWritebacks;

		BindingMode _mode = BindingMode.Default;
		string _stringFormat;
		object _targetNullValue;
		object _fallbackValue;
		WeakReference<Element> _relativeSourceTargetOverride;
		CancellationTokenSource _pendingTemplatedParentLookup;

		internal BindingBase()
		{
		}

		void IBinding.Apply(bool fromTarget) => Apply(fromTarget);
		void IBinding.Apply(object context, BindableObject target, BindableProperty property, bool fromBindingContextChanged, SetterSpecificity specificity)
			=> Apply(context, target, property, fromBindingContextChanged, specificity);
		void IBinding.Unapply(bool fromBindingContextChanged) => Unapply(fromBindingContextChanged);
		IBinding IBinding.Clone() => Clone();

		/// <summary>Gets or sets the mode for this binding.</summary>
		public BindingMode Mode
		{
			get { return _mode; }
			set
			{
				if (value != BindingMode.Default
					&& value != BindingMode.OneWay
					&& value != BindingMode.OneWayToSource
					&& value != BindingMode.TwoWay
					&& value != BindingMode.OneTime)
					throw new ArgumentException("mode is not a valid BindingMode", "mode");

				ThrowIfApplied();

				_mode = value;
			}
		}

		/// <summary>Gets or sets the string format applied to the bound value.</summary>
		/// <value>A standard <see cref="string.Format(string,object)" /> composite format string. For single-value bindings use one placeholder (e.g., <c>{0:C2}</c>).</value>
		/// <remarks>
		/// Used to format or composite the resulting bound value for display. Implementations follow standard <see cref="string.Format(string,object)" /> semantics.
		/// </remarks>
		public string StringFormat
		{
			get { return _stringFormat; }
			set
			{
				ThrowIfApplied();
				_stringFormat = value;
			}
		}

		/// <summary>
		/// Gets or sets the value to use when the binding successfully resolves the source path and the resulting source value is
		/// <see langword="null" />.
		/// </summary>
		/// <value>The value that will replace a resolved <see langword="null" /> source value when updating the target.</value>
		/// <remarks>
		/// <para><c>TargetNullValue</c> acts like a null-coalescing value for the binding source result: if the binding path resolves and the value is
		/// <see langword="null" />, the target receives <c>TargetNullValue</c> instead. It is <em>not</em> used when the binding cannot resolve (e.g. missing
		/// property, conversion error) — in those cases <see cref="FallbackValue" /> is considered.</para>
		/// </remarks>
		public object TargetNullValue
		{
			get { return _targetNullValue; }
			set
			{
				ThrowIfApplied();
				_targetNullValue = value;
			}
		}

		/// <summary>Gets or sets the value used when the binding cannot produce a source value (e.g. path not found, conversion failure).</summary>
		/// <value>The fallback value used instead of the target property's default value when source resolution fails entirely.</value>
		/// <remarks>
		/// <para><c>FallbackValue</c> is applied when the binding engine fails to obtain a value (e.g., missing source, unresolved path, or type conversion failure within the binding engine itself).
		/// It is not used for errors that occur inside value converters; such errors may be handled by the converter or use different fallback mechanisms. If the source resolves to <see langword="null" />, <see cref="TargetNullValue" /> is applied if set.</para>
		/// <para>Together with <see cref="TargetNullValue" /> this allows differentiating between a legitimate <see langword="null" /> value and an unresolved binding.</para>
		/// </remarks>
		public object FallbackValue
		{
			get => _fallbackValue;
			set
			{
				ThrowIfApplied();
				_fallbackValue = value;
			}
		}

		internal bool AllowChaining { get; set; }

		internal bool IsApplied { get; private set; }

		internal Element RelativeSourceTargetOverride
		{
			get
			{
				Element element = null;
				_relativeSourceTargetOverride?.TryGetTarget(out element);
				return element;
			}
			set
			{
				if (value != null)
					_relativeSourceTargetOverride = new WeakReference<Element>(value);
				else
					_relativeSourceTargetOverride = null;
			}
		}

		/// <summary>Stops collection synchronization previously enabled for <paramref name="collection" />.</summary>
		/// <param name="collection">The collection on which to disable synchronization.</param>
		/// <remarks>See <see cref="EnableCollectionSynchronization(IEnumerable, object, CollectionSynchronizationCallback)" /> for details on thread-safe collection access.</remarks>
		public static void DisableCollectionSynchronization(IEnumerable collection)
		{
			if (collection == null)
				throw new ArgumentNullException(nameof(collection));

			if (SynchronizedCollections.TryGetValue(collection, out var synchronizationContext))
			{
				SynchronizedCollections.Remove(collection);
				synchronizationContext.Release();
			}
		}

		/// <summary>Enables synchronized (thread-safe) access to <paramref name="collection" /> using the supplied callback.</summary>
		/// <param name="collection">The collection that will be read or updated from multiple threads.</param>
		/// <param name="context">A context object (optionally a lock object) passed to <paramref name="callback" />; may be <see langword="null" />.</param>
		/// <param name="callback">Delegate invoked by the framework to perform collection access under synchronization.</param>
		/// <remarks>
		/// The framework holds only weak references to the collection and the context. The callback receives parameters indicating whether write access is required;
		/// implementers should perform appropriate locking (often on <paramref name="context" />) before invoking the supplied access delegate.
		/// When <paramref name="context" /> is not <see langword="null" />, the callback is kept alive only while both the collection and the context are alive,
		/// so an instance-method callback does not keep its target (for example a view-model owning the context) alive. Keep the context alive for as long as
		/// synchronization is needed, and call <see cref="DisableCollectionSynchronization(IEnumerable)" /> when the owner of the callback is done with the collection.
		/// </remarks>
		public static void EnableCollectionSynchronization(IEnumerable collection, object context, CollectionSynchronizationCallback callback)
		{
			if (collection == null)
				throw new ArgumentNullException(nameof(collection));
			if (callback == null)
				throw new ArgumentNullException(nameof(callback));

			SynchronizedCollections.Add(collection, new CollectionSynchronizationContext(context, callback));
		}

		/// <summary>Enables synchronized access without keeping the primary callback's target alive.</summary>
		/// <param name="collection">The collection to synchronize.</param>
		/// <param name="context">The target of the primary callback, held weakly.</param>
		/// <param name="callback">A single callback whose target is <paramref name="context" />.</param>
		/// <param name="fallbackCallback">The callback used after the context is collected. It receives a null context and is held strongly.</param>
		/// <remarks>
		/// Both callbacks must use the same synchronization mechanism as the collection's writers.
		/// The fallback must not reference <paramref name="context" /> directly or indirectly.
		/// </remarks>
		internal static void EnableCollectionSynchronization(IEnumerable collection, object context, CollectionSynchronizationCallback callback, CollectionSynchronizationCallback fallbackCallback)
		{
			if (collection is null)
			{
				throw new ArgumentNullException(nameof(collection));
			}

			if (context is null)
			{
				throw new ArgumentNullException(nameof(context));
			}

			if (callback is null)
			{
				throw new ArgumentNullException(nameof(callback));
			}

			if (fallbackCallback is null)
			{
				throw new ArgumentNullException(nameof(fallbackCallback));
			}

			if (!ReferenceEquals(callback.Target, context) || callback.GetInvocationList().Length != 1)
			{
				throw new ArgumentException("The callback must have a single invocation that targets the synchronization context.", nameof(callback));
			}

			var callbacks = new ConditionalWeakTable<object, CollectionSynchronizationCallback>();
			callbacks.Add(context, callback);
			SynchronizedCollections.Add(collection, new CollectionSynchronizationContext(context, InvokeCallback));

			void InvokeCallback(IEnumerable items, object currentContext, Action accessMethod, bool writeAccess)
			{
				if (currentContext is not null && callbacks.TryGetValue(currentContext, out var currentCallback))
				{
					currentCallback(items, currentContext, accessMethod, writeAccess);
				}
				else
				{
					fallbackCallback(items, null, accessMethod, writeAccess);
				}
			}
		}

		/// <summary>Throws <see cref="InvalidOperationException" /> if the binding has already been applied.</summary>
		/// <remarks>Used by property setters to prevent mutation after the binding has been attached to a target.</remarks>
		/// <exception cref="InvalidOperationException">The binding has already been applied.</exception>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		protected void ThrowIfApplied()
		{
			if (IsApplied)
				throw new InvalidOperationException("Cannot change a binding while it's applied");
		}

		internal virtual void Apply(bool fromTarget)
				=> IsApplied = true;

		internal virtual void Apply(object context, BindableObject bindObj, BindableProperty targetProperty, bool fromBindingContextChanged, SetterSpecificity specificity)
			=> IsApplied = true;

		internal abstract BindingBase Clone();

		internal virtual object GetSourceValue(object value, Type targetPropertyType, out bool isSubstitute)
		{
			isSubstitute = false;
			// A converter returning Binding.DoNothing means "leave the target untouched" (#11740)
			if (ReferenceEquals(value, MultiBinding.DoNothing))
				return value;

			if (value == null && TargetNullValue != null)
			{
				isSubstitute = true;
				return TargetNullValue;
			}

			if (StringFormat != null && TryFormat(StringFormat, value, StringFormatCulture, out var formatted))
				return formatted;

			return value;
		}

		internal virtual CultureInfo StringFormatCulture => null;

		internal static bool TryFormat(string format, object arg0, IFormatProvider provider, out string value)
		{
			try
			{
				value = string.Format(provider, format, arg0);
				return true;
			}
			catch (FormatException)
			{
				value = null;
				MauiLogger<BindingBase>.Log(LogLevel.Warning, "FormatException");
				return false;
			}
		}

		internal static bool TryFormat(string format, object[] args, IFormatProvider provider, out string value)
		{
			try
			{
				value = string.Format(provider, format, args);
				return true;
			}
			catch (FormatException)
			{
				value = null;
				MauiLogger<BindingBase>.Log(LogLevel.Warning, "FormatException");
				return false;
			}
		}

		internal virtual object GetTargetValue(object value, Type sourcePropertyType) => value;

		internal static bool TryGetSynchronizedCollection(IEnumerable collection, out CollectionSynchronizationContext synchronizationContext)
		{
			if (collection == null)
				throw new ArgumentNullException(nameof(collection));

			return SynchronizedCollections.TryGetValue(collection, out synchronizationContext);
		}

		internal async Task ApplyToTemplatedParentAsync(Element target, Action<Element> apply)
		{
			CancelPendingTemplatedParentLookup();
			var lookup = new CancellationTokenSource();
			_pendingTemplatedParentLookup = lookup;
			var token = lookup.Token;

			try
			{
				var parent = await TemplateUtilities.FindTemplatedParentAsync(target, token);
				if (!token.IsCancellationRequested)
				{
					apply(parent);
				}
			}
			finally
			{
				if (_pendingTemplatedParentLookup == lookup)
				{
					_pendingTemplatedParentLookup = null;
					lookup.Dispose();
				}
			}
		}

		internal void CancelPendingTemplatedParentLookup()
		{
			var lookup = _pendingTemplatedParentLookup;
			if (lookup is null)
			{
				return;
			}

			_pendingTemplatedParentLookup = null;
			using (lookup)
			{
				lookup.Cancel();
			}
		}

		internal virtual void Unapply(bool fromBindingContextChanged = false)
		{
			IsApplied = false;
			CancelPendingTemplatedParentLookup();
		}
	}
}
