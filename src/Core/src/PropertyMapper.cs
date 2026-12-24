using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
#if IOS || MACCATALYST
using System.Runtime.CompilerServices;
#endif
#if HANDLER_INSTRUMENTATION
using Microsoft.Maui.Diagnostics;
#endif

#if IOS || MACCATALYST
using PlatformView = UIKit.UIView;
#elif ANDROID
using PlatformView = Android.Views.View;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;
#elif !PLATFORM || (!IOS && !ANDROID)
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui
{
	public abstract class PropertyMapper : IPropertyMapper
	{
		private protected readonly Dictionary<string, Action<IElementHandler, IElement>> _mapper = new(StringComparer.Ordinal);
		readonly Dictionary<string, MappingCustomization> _mappingCustomizations = new(StringComparer.Ordinal);
		Dictionary<string, FrameworkCell>? _frameworkCells;
		Dictionary<string, InheritedCapture>? _inheritedCaptures;
		bool _frameworkMappingsSealed;
		bool _preserveMappingCustomizations;
		IPropertyMapper[]? _chained;

		// Every change stamps the changed mapper with the next value of this counter, which is shared by all
		// property mappers.
		static long s_lastVersion;

		// Nonzero while the mapper resolves mappings to invoke or compose them rather than to hand them to a caller;
		// see GetPropertyDirect.
		[ThreadStatic]
		static int t_directResolution;

		// The merged view of this mapper (and its chain) is published as a single reference so that
		// everything derived from one merge - the keys, the mappings, and the key->mapping cache - is
		// always read as a matched set. Mutating the mapper (SetPropertyCore/Chained) drops the reference;
		// the next reader merges again. Readers must therefore snapshot it into a local exactly once.
		// Volatile so a reader on another thread can never see the reference before the merge it points at
		// is fully built.
		volatile MergedMappers? _merged;

		long _version;

		// A merged view also contains mappings from chained mappers, so it is rebuilt when they change.
		MergedMappers Merged
		{
			get
			{
				var merged = _merged;
				return merged is not null && merged.Version == ChainVersion
					? merged
					: SnapshotMappers();
			}
		}

		/// <summary>
		/// Identifies a state of this mapper and its chain. Each change stamps the changed mapper with a value larger
		/// than every earlier stamp of any property mapper, so the largest stamp in the chain changes whenever
		/// anything in it changes, including when a chained mapper is replaced by one that changed less often.
		/// </summary>
		internal long ChainVersion => Math.Max(Volatile.Read(ref _version), GetChainVersion(Chained));

		static long GetChainVersion(IPropertyMapper[]? chained)
		{
			long version = 0;
			if (chained is not null)
			{
				foreach (var mapper in chained)
				{
					if (mapper is PropertyMapper propertyMapper)
						version = Math.Max(version, propertyMapper.ChainVersion);
				}
			}

			return version;
		}

		public PropertyMapper()
		{
		}

		public PropertyMapper(params IPropertyMapper[]? chained)
		{
			Chained = chained;
		}

		protected virtual void SetPropertyCore(string key, Action<IElementHandler, IElement> action)
		{
			// Replacing an existing mapping, or assigning any key after the built-in mappings are sealed, is
			// an app customization. Record it so a later (lazy) framework remap composes underneath it.
			if (!_preserveMappingCustomizations
				&& (_mapper.ContainsKey(key) || _frameworkMappingsSealed))
			{
				// The action already went through this method, so an override's transformation applies once.
				AddMappingCustomization(key, _ => action, transformed: true);
				return;
			}

			_mapper[key] = action;

			ClearMergedMappers();
		}

		void StoreMapping(string key, Action<IElementHandler, IElement> action)
		{
			_mapper[key] = action;
			ClearMergedMappers();
		}

		void SetCustomizedPropertyCore(string key, Action<IElementHandler, IElement> action)
		{
			_preserveMappingCustomizations = true;
			try
			{
				SetPropertyCore(key, action);
			}
			finally
			{
				_preserveMappingCustomizations = false;
			}
		}

		internal void AddMappingCustomization(
			string key,
			Func<Action<IElementHandler, IElement>?, Action<IElementHandler, IElement>> customization,
			bool transformed = false)
		{
			var sequence = MappingCustomizationSequence.Next();
			if (!_mappingCustomizations.TryGetValue(key, out var mappingCustomization))
			{
				// An app customization of a chained key builds on the chained mappings as they are now,
				// matching the historical capture of the previous mapping, while framework remaps of
				// those chained mappings remain visible.
				mappingCustomization = new MappingCustomization(this, key, sequence);
				_mappingCustomizations[key] = mappingCustomization;
			}

			mappingCustomization.AddCustomization(sequence, customization);
			mappingCustomization.Register(transformed);
		}

		/// <summary>
		/// Marks the mappings added so far as the built-in framework mappings. Each one is placed in a cell whose
		/// delegate stays the same when a framework remap later changes it, so delegates the app obtained earlier,
		/// for example to wrap them in a replacement, include the remap as if it had run at startup.
		/// </summary>
		internal void SealFrameworkMappings()
		{
			_frameworkMappingsSealed = true;
			_frameworkCells ??= new(StringComparer.Ordinal);
			foreach (var key in _mapper.Keys.ToList())
			{
				if (_frameworkCells.ContainsKey(key) || _mappingCustomizations.ContainsKey(key))
					continue;

				var cell = new FrameworkCell(_mapper[key]);
				_frameworkCells[key] = cell;
				_mapper[key] = cell.Mapping;
			}

			ClearMergedMappers();
		}

		internal void ModifyFrameworkMapping(
			string key,
			Func<Action<IElementHandler, IElement>?, Action<IElementHandler, IElement>> modification,
			bool keepInheritedMappingLive = false)
		{
			if (_frameworkCells is not null && _frameworkCells.TryGetValue(key, out var cell))
			{
				// Everything built on the cell, including recorded app customizations, observes the change.
				cell.Modify(modification);
				ClearMergedMappers();
				return;
			}

			if (!_mappingCustomizations.TryGetValue(key, out var mappingCustomization))
			{
				// A remap of a key without a framework cell builds on the chained mappings as they are now, like the
				// remaps that captured the previous mapping when they ran at startup.
				mappingCustomization = new MappingCustomization(this, key, MappingCustomizationSequence.Current);
				_mappingCustomizations[key] = mappingCustomization;
			}

			mappingCustomization.ModifyFrameworkMapping(modification, keepInheritedMappingLive);
			mappingCustomization.Register();
		}

		/// <summary>
		/// Gets the mapping for <paramref name="key"/> as it was after the app customizations recorded up to
		/// <paramref name="sequence"/>, including all framework mappings and remaps.
		/// </summary>
		internal Action<IElementHandler, IElement>? GetPropertyAsOf(string key, long sequence)
		{
			if (_mappingCustomizations.TryGetValue(key, out var mappingCustomization))
			{
				return mappingCustomization.TryGetMappingAsOf(sequence, out var mapping)
					? mapping
					: GetChainedPropertyAsOf(mappingCustomization.Chained, key, sequence);
			}

			// Honor GetProperty overrides; only an inherited chained mapping has an earlier state.
			var current = GetPropertyDirect(key);
			if (current is not null && !_mapper.ContainsKey(key) && ReferenceEquals(current, GetChainedPropertyDirect(key)))
				return GetChainedPropertyAsOf(Chained, key, sequence);

			return current;
		}

		internal static bool IsCapturedMapping(Action<IElementHandler, IElement> mapping) =>
			mapping.Target is InheritedCapture;

		Action<IElementHandler, IElement>? GetInheritedPropertyAsOf(string key, long sequence, IPropertyMapper[]? chained)
		{
			if (_mappingCustomizations.TryGetValue(key, out var mappingCustomization)
				&& mappingCustomization.TryGetMappingAsOf(sequence, out var mapping, chained, hasCapturedChain: true))
			{
				return mapping;
			}

			return GetChainedPropertyAsOf(chained, key, sequence);
		}

		static Action<IElementHandler, IElement>? GetChainedPropertyAsOf(IPropertyMapper[]? chained, string key, long sequence)
		{
			if (chained is not null)
			{
				foreach (var ch in chained)
				{
					var returnValue = ch is PropertyMapper propertyMapper
						? propertyMapper.GetPropertyAsOf(key, sequence)
						: ch.GetProperty(key);
					if (returnValue != null)
					{
						return returnValue;
					}
				}
			}

			return null;
		}

		/// <summary>
		/// Gets the mapping <see cref="GetProperty"/> reports, honoring overrides, but resolves inherited mappings of
		/// sealed mappers to the chained mapping itself instead of a mapping bound to this mapper. Use it to invoke or
		/// compose the current mapping, or to compare it by reference.
		/// </summary>
		internal static Action<IElementHandler, IElement>? GetPropertyDirect(IPropertyMapper mapper, string key) =>
			mapper is PropertyMapper propertyMapper ? propertyMapper.GetPropertyDirect(key) : mapper.GetProperty(key);

		Action<IElementHandler, IElement>? GetPropertyDirect(string key)
		{
			t_directResolution++;
			try
			{
				return GetProperty(key);
			}
			finally
			{
				t_directResolution--;
			}
		}

		Action<IElementHandler, IElement>? GetChainedPropertyDirect(string key)
		{
			t_directResolution++;
			try
			{
				return GetChainedProperty(key);
			}
			finally
			{
				t_directResolution--;
			}
		}

		/// <summary>
		/// Gets a mapping for an inherited key that is bound to this mapper: it resolves on invocation to the mapping
		/// as it was after the app customizations recorded so far, including framework remaps of the key on this
		/// mapper that run later.
		/// </summary>
		Action<IElementHandler, IElement> CaptureInheritedProperty(string key)
		{
			var sequence = MappingCustomizationSequence.Current;
			var chained = Chained;
			lock (_mappingCustomizations)
			{
				_inheritedCaptures ??= new(StringComparer.Ordinal);
				if (_inheritedCaptures.TryGetValue(key, out var capture)
					&& capture.Sequence == sequence
					&& ReferenceEquals(capture.Chained, chained))
				{
					return capture.Mapping;
				}

				capture = new InheritedCapture(this, key, sequence, chained);
				_inheritedCaptures[key] = capture;
				return capture.Mapping;
			}
		}

		protected virtual void UpdatePropertyCore(string key, IElementHandler viewHandler, IElement virtualView)
		{
			if (!viewHandler.CanInvokeMappers())
			{
				return;
			}

			TryUpdatePropertyCore(key, viewHandler, virtualView);
		}

		internal bool TryUpdatePropertyCore(string key, IElementHandler viewHandler, IElement virtualView, bool isChainedFallback = false)
		{
			if (!MappingCustomization.HasFrameworkCapture)
				return TryUpdateCurrentProperty(key, viewHandler, virtualView, isChainedFallback);

			using var scope = new MappingCustomization.FrameworkCaptureScope();
			return TryUpdateCurrentProperty(key, viewHandler, virtualView, isChainedFallback);
		}

		bool TryUpdateCurrentProperty(string key, IElementHandler viewHandler, IElement virtualView, bool isChainedFallback)
		{
			var cachedMappers = Merged.CachedMappers;
			if (cachedMappers.TryGetValue(key, out var action))
			{
				if (action is not null)
				{
#if HANDLER_INSTRUMENTATION
					if (!HandlerInstrumentation.HasListeners)
					{
						InvokeMapping(action, viewHandler, virtualView, isChainedFallback);
						return true;
					}

					using (HandlerInstrumentation.StartWhenListening("MapProperty", viewHandler, virtualView, key))
					{
						InvokeMapping(action, viewHandler, virtualView, isChainedFallback);
					}
#else
					InvokeMapping(action, viewHandler, virtualView, isChainedFallback);
#endif

					return true;
				}

				return false;
			}

			// CachedMappers initially contains only the UpdateProperties keys which may not contain the key we are looking for.
			// This should never happen, but there's a chance someone may have customized `GetKeys` to return a subset of the actual registered mapper keys.
			var mapper = GetPropertyDirect(key);
#if IOS || MACCATALYST
			if (mapper is not null)
				mapper = WrapPlatformMapping(key, mapper);
#endif
			cachedMappers[key] = mapper;

			if (mapper is not null)
			{
#if HANDLER_INSTRUMENTATION
				if (!HandlerInstrumentation.HasListeners)
				{
					InvokeMapping(mapper, viewHandler, virtualView, isChainedFallback);
					return true;
				}

				using (HandlerInstrumentation.StartWhenListening("MapProperty", viewHandler, virtualView, key))
				{
					InvokeMapping(mapper, viewHandler, virtualView, isChainedFallback);
				}
#else
				InvokeMapping(mapper, viewHandler, virtualView, isChainedFallback);
#endif

				return true;
			}

			return false;
		}

		/// <summary>
		/// Maps <paramref name="key"/> through the current chained mappers, as a typed mapping does for a virtual view
		/// of another type.
		/// </summary>
		internal void UpdateChainedProperty(string key, IElementHandler viewHandler, IElement virtualView)
		{
			var chainedPropertyMappers = Chained;
			if (chainedPropertyMappers is null)
				return;

			foreach (var chain in chainedPropertyMappers)
			{
				// Try to leverage our internal method which uses merged mappers
				if (chain is PropertyMapper propertyMapper)
				{
					if (propertyMapper.TryUpdatePropertyCore(key, viewHandler, virtualView, isChainedFallback: true))
					{
						break;
					}
				}
				else if (chain.GetProperty(key) != null)
				{
					chain.UpdateProperty(viewHandler, virtualView, key);
					break;
				}
			}
		}

		public virtual Action<IElementHandler, IElement>? GetProperty(string key)
		{
			var mapping = GetPropertyCore(key);
#if IOS || MACCATALYST
			if (t_directResolution == 0 && mapping is not null &&
				(key == nameof(IButtonStroke.CornerRadius) || (key == nameof(IView.Background) && MayMapImageButton)))
			{
				// A direct call through an override may run app code after this base mapping
				// returns. Only handler dispatch can scope the complete override delegate.
				if (OverridesGetProperty)
				{
					if (key == nameof(IButtonStroke.CornerRadius))
						return mapping.Target is CornerRadiusMapping scoped && ReferenceEquals(mapping, scoped.Mapping)
							? scoped.Inner : mapping;

					return s_nativeBackgroundMappings.GetValue(mapping, static action => new NativeBackgroundMapping(action).Mapping);
				}

				return WrapPlatformMapping(key, mapping);
			}
#endif
			return mapping;
		}

		bool? _overridesGetProperty;

		/// <summary>
		/// Whether this mapper's type overrides <see cref="GetProperty(string)"/>. No type in this assembly overrides it.
		/// </summary>
		/// <remarks>
		/// Delegates bound to the same mapper are equal exactly when the virtual call resolves to the base implementation.
		/// This avoids <c>Delegate.Method</c>, whose first call on Native AOT builds a reverse lookup of every method entry point.
		/// </remarks>
		internal bool OverridesGetProperty =>
			_overridesGetProperty ??= ComputeOverridesGetProperty();

		bool ComputeOverridesGetProperty()
		{
			if (CreateBaseGetProperty() is { } baseImplementation)
				return !new Func<string, Action<IElementHandler, IElement>?>(GetProperty).Equals(baseImplementation);

			// Only types outside this assembly that derive from PropertyMapper directly get here; none can supply a
			// non-virtual delegate to the base implementation, so fall back to reflection.
			return new Func<string, Action<IElementHandler, IElement>?>(GetProperty).Method.DeclaringType != typeof(PropertyMapper);
		}

		/// <summary>
		/// Returns a non-virtual delegate to <see cref="PropertyMapper.GetProperty(string)"/> bound to this mapper, or
		/// <see langword="null"/> when it can't be created. Types in this assembly that derive from <see cref="PropertyMapper"/>
		/// directly override it with <c>base.GetProperty</c>.
		/// </summary>
		private protected virtual Func<string, Action<IElementHandler, IElement>?>? CreateBaseGetProperty() => null;

		Action<IElementHandler, IElement>? GetPropertyCore(string key)
		{
			// A customized key holds the registration that includes the app customizations recorded so far. Later
			// customizations register new mappings, so a caller can wrap the returned one without recursion.
			if (_mapper.TryGetValue(key, out var action))
			{
				if (t_directResolution == 0 && _mappingCustomizations.TryGetValue(key, out var customization)
					&& customization.HasLiveInheritedMapping)
					return CaptureInheritedProperty(key);

				return action;
			}

			if (!_frameworkMappingsSealed || t_directResolution > 0)
			{
				return GetChainedProperty(key);
			}

			// A caller that wraps an inherited mapping of a built-in mapper must still observe a later framework
			// remap of the key on this mapper, as it would have when the remaps ran at startup.
			return GetChainedPropertyDirect(key) is null ? null : CaptureInheritedProperty(key);
		}

		Action<IElementHandler, IElement>? GetChainedProperty(string key)
		{
			var chainedPropertyMappers = Chained;
			if (chainedPropertyMappers is not null)
			{
				foreach (var ch in chainedPropertyMappers)
				{
					var returnValue = ch.GetProperty(key);
					if (returnValue != null)
					{
						return returnValue;
					}
				}
			}

			return null;
		}

		public void UpdateProperty(IElementHandler viewHandler, IElement? virtualView, string property)
		{
			if (virtualView == null || !viewHandler.CanInvokeMappers())
			{
				return;
			}

			if (PropertyMapperPassScope.Current is { } pass && pass.IsMappingKey(viewHandler, property))
				UpdatePropertyWithinOwnBulkStep(pass, viewHandler, virtualView, property);
#if WINDOWS
			else if (viewHandler is Handlers.SliderHandler slider && slider.GuardsValueMapping(property) &&
				!PropertyMapperPassScope.IsMapping(viewHandler))
			{
				// A custom bulk mapper can dispatch through this single-key entry point.
				var mapping = PropertyMapperPassScope.BeginPass(viewHandler, keys: null);
				try
				{
					TryUpdatePropertyCore(property, viewHandler, virtualView);
				}
				finally
				{
					PropertyMapperPassScope.EndPass(mapping);
				}
			}
#endif
			else
				TryUpdatePropertyCore(property, viewHandler, virtualView);
		}

		void UpdatePropertyWithinOwnBulkStep(PropertyMapperPass pass, IElementHandler viewHandler, IElement virtualView, string property)
		{
			// A single-key update reentered from its own bulk callback is explicit, not another bulk step.
			var previousIndex = pass.CurrentKeyIndex;
			pass.CurrentKeyIndex = -1;
			try
			{
				TryUpdatePropertyCore(property, viewHandler, virtualView);
			}
			finally
			{
				pass.CurrentKeyIndex = previousIndex;
			}
		}

		public void UpdateProperties(IElementHandler viewHandler, IElement? virtualView)
		{
			if (virtualView == null || !viewHandler.CanInvokeMappers())
			{
				return;
			}

			using var scope = new MappingCustomization.FrameworkCaptureScope();

			// One read of the merged reference: `keys[i]` is then guaranteed to be the key whose mapping is
			// `mappers[i]`, even if another thread replaces the merge (with a same-sized one or not) while
			// this pass is running.
			var merged = Merged;
			var keys = merged.Keys;
			var mappers = merged.Mappers;

			// Scope this bulk enumeration as a single "pass" for viewHandler (see PropertyMapperPassScope)
			// so mapper implementations can tell a genuine step of *this* bulk pass apart from an unrelated
			// single-key UpdateProperty call that merely happens to touch the same handler at a different
			// time. Ended in a finally so the pass is never left open - even if a mapper throws partway
			// through the enumeration - and so a nested pass always restores the pass that enclosed it.
			var pass = PropertyMapperPassScope.BeginPass(viewHandler, keys);
			try
			{
#if HANDLER_INSTRUMENTATION
				if (!HandlerInstrumentation.HasListeners)
				{
					for (int i = 0; i < mappers.Count && !pass.Cancelled; i++)
					{
						pass.CurrentKeyIndex = i;
						InvokeMapping(mappers[i], viewHandler, virtualView);
					}

					return;
				}

				for (int i = 0; i < mappers.Count && !pass.Cancelled; i++)
				{
					pass.CurrentKeyIndex = i;
					using (HandlerInstrumentation.StartWhenListening("MapProperty", viewHandler, virtualView, keys[i]))
					{
						InvokeMapping(mappers[i], viewHandler, virtualView);
					}
				}
#else
				for (int i = 0; i < mappers.Count && !pass.Cancelled; i++)
				{
					pass.CurrentKeyIndex = i;
					InvokeMapping(mappers[i], viewHandler, virtualView);
				}
#endif
			}
			finally
			{
				PropertyMapperPassScope.EndPass(pass);
			}
		}

		public IPropertyMapper[]? Chained
		{
			get => _chained;
			set
			{
				_chained = value;
				ClearMergedMappers();
			}
		}

		void ClearMergedMappers()
		{
			_merged = null;
			Volatile.Write(ref _version, Interlocked.Increment(ref s_lastVersion));
		}

		public virtual IEnumerable<string> GetKeys()
		{
			// We want to retain the initial order of the keys to avoid race conditions
			// when a property mapping is overridden by a new instance of property mapper.
			// As an example, the container view mapper should always run first.
			// Siblings mapper should not have keys intersection.
			var chainedPropertyMappers = Chained;
			if (chainedPropertyMappers is not null)
			{
				for (int i = chainedPropertyMappers.Length - 1; i >= 0; i--)
				{
					foreach (var key in chainedPropertyMappers[i].GetKeys())
					{
						yield return key;
					}
				}
			}

			// Enqueue keys from this mapper.
			foreach (var mapper in _mapper)
			{
				yield return mapper.Key;
			}
		}

		int EstimateKeyCount()
		{
			// Siblings may share ancestors. Size for the longest chain rather than counting shared keys repeatedly.
			int inheritedCount = 0;
			if (Chained is { } chained)
			{
				foreach (var mapper in chained)
				{
					if (mapper is PropertyMapper propertyMapper)
						inheritedCount = Math.Max(inheritedCount, propertyMapper.EstimateKeyCount());
				}
			}

			return _mapper.Count + inheritedCount;
		}

		MergedMappers SnapshotMappers()
		{
			var version = ChainVersion;
			var capacity = EstimateKeyCount();
			var keys = new List<string>(capacity);
			var cachedMappers = new Dictionary<string, Action<IElementHandler, IElement>?>(capacity);

			// Keep the first occurrence of each key and finish enumerating before resolving any mappings.
			foreach (var key in GetKeys())
			{
				if (cachedMappers.TryAdd(key, null))
					keys.Add(key);
			}

			var mappers = new List<Action<IElementHandler, IElement>>(keys.Count);
			foreach (var key in keys)
			{
				var mapper = GetPropertyDirect(key);
#if IOS || MACCATALYST
				if (mapper is not null)
					mapper = WrapPlatformMapping(key, mapper);
#endif
				mappers.Add(mapper!);
				cachedMappers[key] = mapper;
			}

			var merged = new MergedMappers(keys, mappers, cachedMappers, version);
			_merged = merged;

			return merged;
		}

		static void InvokeMapping(Action<IElementHandler, IElement> mapping, IElementHandler handler, IElement view, bool isChainedFallback = false)
		{
#if IOS || MACCATALYST
			// A type-mismatch fallback is part of the current customization, not a new property update.
			if (isChainedFallback)
			{
				InvokeMappingComposition(mapping, handler, view);
				return;
			}

			// A dispatched alias can invoke a captured mapping even on its first registration,
			// before it has a MappingCustomization of its own.
			var button = (handler as Handlers.IImageButtonHandler)?.PlatformView as Platform.MauiImageButton;
			var isRadiusMapping = button is not null && mapping.Target is CornerRadiusMapping scoped
				&& ReferenceEquals(mapping, scoped.Mapping);
			var isBackgroundMapping = button is not null && mapping.Target is BackgroundMapping background
				&& ReferenceEquals(mapping, background.Mapping);
			// A nested property update is independent of delegates invoked inline by a customization.
			if (button is not null || t_mappingComposition.RadiusHandler is not null || t_mappingComposition.BackgroundHandler is not null
				|| t_nativeBackgroundHandler is not null)
			{
				var previous = t_mappingComposition;
				var previousNativeBackground = t_nativeBackgroundHandler;
				t_nativeBackgroundHandler = null;
				var outer = button?.SuspendRadiusMappings() ?? default;
				t_mappingComposition = (button is not null && !isRadiusMapping ? handler : null,
					button is not null && !isBackgroundMapping ? handler : null, null, null, Dispatched: true,
					CustomizedRadiusHandler: isRadiusMapping && mapping.Target is CornerRadiusMapping { IsStock: false } ? handler : null,
					Mapping: mapping);
				try
				{
					mapping(handler, view);
				}
				finally
				{
					try
					{
						EndMappingComposition(default);
					}
					finally
					{
						button?.RestoreRadiusMappings(outer);
						t_mappingComposition = previous;
						t_nativeBackgroundHandler = previousNativeBackground;
					}
				}
				return;
			}
#endif
			mapping(handler, view);
		}

#if IOS || MACCATALYST
		[ThreadStatic]
		static (IElementHandler? RadiusHandler, IElementHandler? BackgroundHandler,
			Platform.MauiImageButton? RadiusButton, Platform.MauiImageButton? BackgroundButton,
			bool Dispatched, IElementHandler? CustomizedRadiusHandler, Action<IElementHandler, IElement>? Mapping) t_mappingComposition;

		static readonly ConditionalWeakTable<Action<IElementHandler, IElement>, Action<IElementHandler, IElement>> s_cornerRadiusMappings = new();
		static readonly ConditionalWeakTable<Action<IElementHandler, IElement>, Action<IElementHandler, IElement>> s_backgroundMappings = new();
		static readonly ConditionalWeakTable<Action<IElementHandler, IElement>, Action<IElementHandler, IElement>> s_nativeBackgroundMappings = new();

		// The handler whose Background mapping is invoked directly through a GetProperty override.
		[ThreadStatic]
		static IElementHandler? t_nativeBackgroundHandler;

		internal static bool EnlistCornerRadiusMapping(IElementHandler handler, Platform.MauiImageButton button, out Action<IElementHandler, IElement>? mapping)
		{
			mapping = t_mappingComposition.Mapping;
			if (!ReferenceEquals(t_mappingComposition.RadiusHandler, handler))
				return ReferenceEquals(t_mappingComposition.CustomizedRadiusHandler, handler);

			if (t_mappingComposition.RadiusButton is null)
			{
				button.BeginCornerRadiusMapping();
				t_mappingComposition.RadiusButton = button;
			}

			return true;
		}

		internal static void EnlistBackgroundMapping(Platform.MauiImageButton button)
		{
			if (t_nativeBackgroundHandler is Handlers.IImageButtonHandler native && ReferenceEquals(native.PlatformView, button))
				return;

			if (t_mappingComposition.BackgroundButton is null &&
				t_mappingComposition.BackgroundHandler is Handlers.IImageButtonHandler handler &&
				ReferenceEquals(handler.PlatformView, button))
			{
				button.BeginBackgroundMapping();
				t_mappingComposition.BackgroundButton = button;
			}
		}

		private protected static void InvokeMappingComposition(Action<IElementHandler, IElement>? mapping, IElementHandler handler, IElement view)
		{
			if (handler is not Handlers.IImageButtonHandler ||
				ReferenceEquals(t_mappingComposition.RadiusHandler, handler) ||
				ReferenceEquals(t_mappingComposition.BackgroundHandler, handler))
			{
				mapping?.Invoke(handler, view);
				return;
			}

			var previous = t_mappingComposition;
			t_mappingComposition = (handler, ReferenceEquals(t_nativeBackgroundHandler, handler) ? null : handler,
				null, null, Dispatched: false, CustomizedRadiusHandler: null, Mapping: mapping);
			try
			{
				mapping?.Invoke(handler, view);
			}
			finally
			{
				EndMappingComposition(previous);
			}
		}

		static void EndMappingComposition((IElementHandler? RadiusHandler, IElementHandler? BackgroundHandler,
			Platform.MauiImageButton? RadiusButton, Platform.MauiImageButton? BackgroundButton,
			bool Dispatched, IElementHandler? CustomizedRadiusHandler, Action<IElementHandler, IElement>? Mapping) previous)
		{
			var composition = t_mappingComposition;
			t_mappingComposition = previous;
			try
			{
				composition.RadiusButton?.EndCornerRadiusMapping();
			}
			finally
			{
				composition.BackgroundButton?.EndBackgroundMapping();
			}
		}

		private protected virtual bool MayMapImageButton => true;

		private protected Action<IElementHandler, IElement> WrapPlatformMapping(string key, Action<IElementHandler, IElement> mapping)
		{
			if (key == nameof(IView.Background) && MayMapImageButton)
			{
				if (mapping.Target is BackgroundMapping background && ReferenceEquals(mapping, background.Mapping))
					return mapping;

				return s_backgroundMappings.GetValue(mapping, static action => new BackgroundMapping(action).Mapping);
			}

			if (key != nameof(IButtonStroke.CornerRadius) ||
				(mapping.Target is CornerRadiusMapping scoped && ReferenceEquals(mapping, scoped.Mapping)))
				return mapping;

			return s_cornerRadiusMappings.GetValue(mapping, static action => new CornerRadiusMapping(action).Mapping);
		}

		sealed class BackgroundMapping
		{
			readonly Action<IElementHandler, IElement> _mapping;

			public BackgroundMapping(Action<IElementHandler, IElement> mapping)
			{
				_mapping = mapping;
				Mapping = Invoke;
			}

			public Action<IElementHandler, IElement> Mapping { get; }

			void Invoke(IElementHandler handler, IElement view)
			{
				if (handler is not Handlers.IImageButtonHandler { PlatformView: Platform.MauiImageButton button }
					|| ReferenceEquals(t_nativeBackgroundHandler, handler))
				{
					_mapping(handler, view);
					return;
				}

				// Keep the gradient's stock radius visible to the callback that invoked this mapping.
				if (ReferenceEquals(t_mappingComposition.BackgroundHandler, handler))
					EnlistBackgroundMapping(button);

				button.BeginBackgroundMapping();
				try
				{
					_mapping(handler, view);
				}
				finally
				{
					button.EndBackgroundMapping();
				}
			}
		}

		/// <summary>
		/// A Background mapping returned by a <see cref="GetProperty"/> override for direct invocation. The override
		/// can customize the gradient after this mapping returns, so the gradient radius stays under native control,
		/// as after a standalone background update.
		/// </summary>
		sealed class NativeBackgroundMapping
		{
			readonly Action<IElementHandler, IElement> _mapping;

			public NativeBackgroundMapping(Action<IElementHandler, IElement> mapping)
			{
				_mapping = mapping;
				Mapping = Invoke;
			}

			public Action<IElementHandler, IElement> Mapping { get; }

			void Invoke(IElementHandler handler, IElement view)
			{
				if (handler is not Handlers.IImageButtonHandler { PlatformView: Platform.MauiImageButton }
					|| (t_mappingComposition.Dispatched && ReferenceEquals(t_mappingComposition.BackgroundHandler, handler)))
				{
					_mapping(handler, view);
					return;
				}

				var previous = t_nativeBackgroundHandler;
				t_nativeBackgroundHandler = handler;
				try
				{
					_mapping(handler, view);
				}
				finally
				{
					t_nativeBackgroundHandler = previous;
				}
			}
		}

		sealed class CornerRadiusMapping
		{
			readonly Action<IElementHandler, IElement> _mapping;

			public CornerRadiusMapping(Action<IElementHandler, IElement> mapping)
			{
				_mapping = mapping;
				Mapping = Invoke;
			}

			public Action<IElementHandler, IElement> Mapping { get; }

			public Action<IElementHandler, IElement> Inner => _mapping;

			public bool IsStock => ReferenceEquals(UnwrapFrameworkMapping(_mapping), Handlers.ImageButtonHandler.StockCornerRadiusMapping);

			// Scope the effective mapping, not the stock delegate inside an app's customization.
			void Invoke(IElementHandler handler, IElement view)
			{
				if (handler is not Handlers.IImageButtonHandler { PlatformView: Platform.MauiImageButton button })
				{
					_mapping(handler, view);
					return;
				}

				EnlistCornerRadiusMapping(handler, button, out _);

				// Direct invocations do not get a Background scope from InvokeMapping.
				var ownsBackground = !ReferenceEquals(t_mappingComposition.BackgroundHandler, handler);
				var previousBackgroundHandler = t_mappingComposition.BackgroundHandler;
				var previousBackgroundButton = t_mappingComposition.BackgroundButton;
				if (ownsBackground)
				{
					t_mappingComposition.BackgroundHandler = handler;
					t_mappingComposition.BackgroundButton = null;
				}

				button.BeginCornerRadiusMapping();
				try
				{
					_mapping(handler, view);
				}
				finally
				{
					try
					{
						button.EndCornerRadiusMapping();
					}
					finally
					{
						if (ownsBackground)
						{
							var enlisted = t_mappingComposition.BackgroundButton;
							t_mappingComposition.BackgroundHandler = previousBackgroundHandler;
							t_mappingComposition.BackgroundButton = previousBackgroundButton;
							enlisted?.EndBackgroundMapping();
						}
					}
				}
			}
		}

		internal static Action<IElementHandler, IElement> UnwrapFrameworkMapping(Action<IElementHandler, IElement> mapping) =>
			mapping.Target is FrameworkCell cell && ReferenceEquals(mapping, cell.Mapping) ? cell.Current : mapping;
#endif

		/// <summary>
		/// A built-in framework mapping of a sealed mapper, changed in place by lazy framework remaps.
		/// </summary>
		sealed class FrameworkCell
		{
			volatile Action<IElementHandler, IElement> _current;

			public FrameworkCell(Action<IElementHandler, IElement> mapping)
			{
				_current = mapping;
				Mapping = (handler, view) => _current(handler, view);
			}

			public Action<IElementHandler, IElement> Mapping { get; }

#if IOS || MACCATALYST
			public Action<IElementHandler, IElement> Current => _current;
#endif

			public void Modify(Func<Action<IElementHandler, IElement>?, Action<IElementHandler, IElement>> modification) =>
				_current = modification(_current);
		}

		/// <summary>
		/// The framework mapping of one key and the app customizations composed on top of it.
		/// </summary>
		/// <remarks>
		/// Framework remaps may run lazily, after app customizations were registered. They therefore modify the
		/// framework layer underneath the recorded customizations, as if they had run first. When the key is not
		/// local, the framework layer is the mapping of the chained mappers the owner had when the record was created.
		/// App customizations of those mappers are only included when they were recorded before the record was
		/// created, which preserves the previously captured mapping semantics. Framework remaps of the chained
		/// mappers, including newly added keys, are always observed because the composition is rebuilt when they
		/// change.
		/// </remarks>
		sealed class MappingCustomization
		{
			[ThreadStatic]
			static CapturedFrameworkMapping? t_capturedFrameworkMapping;

			public static bool HasFrameworkCapture => t_capturedFrameworkMapping is not null;

			// A direct mapper dispatch always resolves the current mapping, even if a wrapper
			// around a saved delegate started the dispatch before forwarding to that delegate.
			public readonly struct FrameworkCaptureScope : IDisposable
			{
				readonly CapturedFrameworkMapping? _capture;

				public FrameworkCaptureScope()
				{
					_capture = t_capturedFrameworkMapping;
					if (_capture is not null)
						t_capturedFrameworkMapping = null;
				}

				public void Dispose()
				{
					if (_capture is not null)
						t_capturedFrameworkMapping = _capture;
				}
			}

			readonly PropertyMapper _owner;
			readonly string _key;
			readonly Action<IElementHandler, IElement>? _localMapping;
			readonly bool _hasLocalMapping;
			long _chainedMappingSequence;
			readonly List<Func<Action<IElementHandler, IElement>?, Action<IElementHandler, IElement>>> _frameworkModifications = new();
			readonly List<long> _sequences = new();
			readonly List<Func<Action<IElementHandler, IElement>?, Action<IElementHandler, IElement>>> _customizations = new();
			readonly List<Action<IElementHandler, IElement>?> _registeredMappings = new();
			volatile Compositions? _compositions;
			volatile HistoricalComposition? _historicalComposition;
			int _revision;
			bool _keepInheritedMappingLive;

			public MappingCustomization(PropertyMapper owner, string key, long chainedMappingSequence)
			{
				_owner = owner;
				_key = key;
				// Start from the mapping GetProperty reports, which honors overrides. Only an inherited mapping is
				// resolved through the chained mappers, at the sequence of the record.
				var mapping = owner.GetPropertyDirect(key);
				_hasLocalMapping = owner._mapper.ContainsKey(key)
					|| (mapping is not null && !ReferenceEquals(mapping, owner.GetChainedPropertyDirect(key)));
				_localMapping = _hasLocalMapping ? mapping : null;
				Chained = owner.Chained;
				_chainedMappingSequence = chainedMappingSequence;
			}

			/// <summary>
			/// The chained mappers an inherited mapping is resolved from. Replacing the owner's chain later does not
			/// change the mapping the recorded customizations build on.
			/// </summary>
			public IPropertyMapper[]? Chained { get; private set; }

			public bool HasLiveInheritedMapping => _keepInheritedMappingLive && !_hasLocalMapping && _customizations.Count == 0;

			public void AddCustomization(
				long sequence,
				Func<Action<IElementHandler, IElement>?, Action<IElementHandler, IElement>> customization)
			{
				if (_keepInheritedMappingLive && _customizations.Count == 0)
				{
					// The first app customization captures the parent as it exists now, not at the earlier remap.
					Chained = _owner.Chained;
					_chainedMappingSequence = sequence;
				}

				_sequences.Add(sequence);
				_customizations.Add(customization);
				Interlocked.Increment(ref _revision);
				_compositions = null;
			}

			public void ModifyFrameworkMapping(
				Func<Action<IElementHandler, IElement>?, Action<IElementHandler, IElement>> modification,
				bool keepInheritedMappingLive)
			{
				_keepInheritedMappingLive |= keepInheritedMappingLive;
				_frameworkModifications.Add(modification);
				Interlocked.Increment(ref _revision);
				_compositions = null;
			}

			/// <summary>
			/// Registers the mapping that includes every customization recorded so far through the owner's
			/// <see cref="SetPropertyCore"/>, so transformations made by an override apply, and remembers what was
			/// registered. A direct replacement that already went through <see cref="SetPropertyCore"/> is
			/// <paramref name="transformed"/> and is stored as is, so the override's transformation applies once. The registered mapping is bound to its position in the composition: it observes later
			/// framework remaps but not later app customizations, which register their own mappings.
			/// </summary>
			public void Register(bool transformed = false)
			{
				var index = _customizations.Count;
				Action<IElementHandler, IElement> mapping = HasLiveInheritedMapping
					? InvokeFrameworkMapping
#if IOS || MACCATALYST
					: index > 0 && _key != nameof(IButtonStroke.CornerRadius)
						? (handler, view) => InvokeMappingComposition(GetMappingAt(index), handler, view)
#endif
					: (handler, view) => GetMappingAt(index)?.Invoke(handler, view);
				if (transformed)
					_owner.StoreMapping(_key, mapping);
				else
					_owner.SetCustomizedPropertyCore(_key, mapping);

				while (_registeredMappings.Count <= index)
					_registeredMappings.Add(null);

				_registeredMappings[index] = _owner._mapper.TryGetValue(_key, out var registered) ? registered : null;
			}

			void InvokeFrameworkMapping(IElementHandler handler, IElement view)
			{
				var capture = t_capturedFrameworkMapping;
				if (capture is null || !ReferenceEquals(capture.Owner, this))
				{
					GetMappingAt(0)?.Invoke(handler, view);
					return;
				}

				// Nested updates from the composed callback must resolve normally.
				t_capturedFrameworkMapping = null;
				try
				{
					capture.Mapping?.Invoke(handler, view);
				}
				finally
				{
					t_capturedFrameworkMapping = capture;
				}
			}

			/// <summary>
			/// Gets the mapping as it was after the app customizations recorded up to <paramref name="sequence"/>.
			/// Returns <see langword="false"/> when the key was still inherited unchanged at that point.
			/// </summary>
			public bool TryGetMappingAsOf(long sequence, out Action<IElementHandler, IElement>? mapping,
				IPropertyMapper[]? capturedChain = null, bool hasCapturedChain = false)
			{
				var count = 0;
				while (count < _sequences.Count && _sequences[count] <= sequence)
					count++;

				if (count == 0 && _frameworkModifications.Count == 0 && !_hasLocalMapping)
				{
					mapping = null;
					return false;
				}

				if (count == 0 && _keepInheritedMappingLive && !_hasLocalMapping)
				{
					// A descendant's capture must not inherit the live delegate registered for direct updates.
					var chained = hasCapturedChain ? capturedChain
						: _customizations.Count == 0 ? _owner.Chained : Chained;
					var revision = Volatile.Read(ref _revision);
					// Resolve the input even on a hit: an overridden GetProperty may change without bumping a version.
					var inherited = GetChainedPropertyAsOf(chained, _key, sequence);
					var registered = _registeredMappings.Count != 0 ? _registeredMappings[0] : null;
					var cached = _historicalComposition;
					if (cached is not null && cached.Revision == revision &&
						ReferenceEquals(cached.Inherited, inherited) && ReferenceEquals(cached.Registered, registered))
					{
						mapping = cached.Mapping;
						return true;
					}

					mapping = inherited;
					var modificationCount = _frameworkModifications.Count;
					for (var i = 0; i < modificationCount; i++)
						mapping = _frameworkModifications[i](mapping);
					if (registered is not null)
						mapping = new CapturedFrameworkMapping(this, mapping).Wrap(registered);
					_historicalComposition = new(revision, inherited, registered, mapping);
					return true;
				}

				mapping = (count < _registeredMappings.Count ? _registeredMappings[count] : null)
					?? GetMappingAt(count);
				return true;
			}

			sealed record HistoricalComposition(int Revision, Action<IElementHandler, IElement>? Inherited,
				Action<IElementHandler, IElement>? Registered, Action<IElementHandler, IElement>? Mapping);

			sealed class CapturedFrameworkMapping(MappingCustomization owner, Action<IElementHandler, IElement>? mapping)
			{
				public MappingCustomization Owner => owner;
				public Action<IElementHandler, IElement>? Mapping => mapping;

				public Action<IElementHandler, IElement> Wrap(Action<IElementHandler, IElement> registered) => (handler, view) =>
				{
					var previous = t_capturedFrameworkMapping;
					t_capturedFrameworkMapping = this;
					try
					{
						registered(handler, view);
					}
					finally
					{
						t_capturedFrameworkMapping = previous;
					}
				};
			}

			Action<IElementHandler, IElement>? GetMappingAt(int index)
			{
				var mappings = GetCompositions().Mappings;
				return index < mappings.Length ? mappings[index] : null;
			}

			Compositions GetCompositions()
			{
				var compositions = _compositions;
				var revision = Volatile.Read(ref _revision);
				var live = _keepInheritedMappingLive && _customizations.Count == 0;
				var version = live ? _owner.ChainVersion : GetChainVersion(Chained);
				if (compositions is not null && compositions.Version == version && compositions.Revision == revision)
					return compositions;

				// Read the counts once: another thread may record a customization while this one composes, and
				// the revision then makes the next caller compose again.
				var modificationCount = _frameworkModifications.Count;
				var customizationCount = _customizations.Count;
				var mappings = new Action<IElementHandler, IElement>?[customizationCount + 1];
				// Conditional framework mappings can keep the inherited fallback live until the child
				// is explicitly customized. Other remaps and app customizations keep captured semantics.
				var mapping = _hasLocalMapping ? _localMapping
					: live ? _owner.GetChainedPropertyDirect(_key)
					: GetChainedPropertyAsOf(Chained, _key, _chainedMappingSequence);
				for (var i = 0; i < modificationCount; i++)
				{
					mapping = _frameworkModifications[i](mapping);
				}

				mappings[0] = mapping;
				for (var i = 0; i < customizationCount; i++)
				{
					mapping = _customizations[i](mapping);
					mappings[i + 1] = mapping;
				}

				compositions = new Compositions(mappings, version, revision);
				_compositions = compositions;
				return compositions;
			}

			sealed class Compositions
			{
				public Compositions(Action<IElementHandler, IElement>?[] mappings, long version, int revision)
				{
					Mappings = mappings;
					Version = version;
					Revision = revision;
				}

				/// <summary>
				/// The framework mapping followed by the mapping after each recorded customization.
				/// </summary>
				public Action<IElementHandler, IElement>?[] Mappings { get; }

				public long Version { get; }

				public int Revision { get; }
			}
		}

		/// <summary>
		/// An inherited mapping of a sealed mapper handed to a caller, bound to the state it was read in.
		/// </summary>
		sealed class InheritedCapture
		{
			readonly PropertyMapper _owner;
			readonly string _key;

			public InheritedCapture(PropertyMapper owner, string key, long sequence, IPropertyMapper[]? chained)
			{
				_owner = owner;
				_key = key;
				Sequence = sequence;
				Chained = chained;
				Mapping = Invoke;
			}

			public long Sequence { get; }

			public IPropertyMapper[]? Chained { get; }

			public Action<IElementHandler, IElement> Mapping { get; }

			void Invoke(IElementHandler handler, IElement view) =>
				_owner.GetInheritedPropertyAsOf(_key, Sequence, Chained)?.Invoke(handler, view);
		}

		/// <summary>
		/// The result of merging a mapper with its chain: the keys to enumerate, their mappings in the very
		/// same order, and the key-to-mapping lookup used by single-key updates. Published as one reference
		/// so readers can never observe a mix of two different merges.
		/// </summary>
		sealed class MergedMappers
		{
			public readonly List<string> Keys;

			public readonly List<Action<IElementHandler, IElement>> Mappers;

			/// <summary>
			/// Lazily grown by <see cref="TryUpdatePropertyCore"/> for keys outside <see cref="Keys"/>.
			/// </summary>
			public readonly Dictionary<string, Action<IElementHandler, IElement>?> CachedMappers;

			/// <summary>
			/// The <see cref="ChainVersion"/> this view was merged at.
			/// </summary>
			public readonly long Version;

			public MergedMappers(
				List<string> keys,
				List<Action<IElementHandler, IElement>> mappers,
				Dictionary<string, Action<IElementHandler, IElement>?> cachedMappers,
				long version)
			{
				Keys = keys;
				Mappers = mappers;
				CachedMappers = cachedMappers;
				Version = version;
			}
		}
	}

	/// <summary>
	/// Tracks the bulk <see cref="PropertyMapper.UpdateProperties"/> passes currently in progress on the
	/// calling thread: which handler each one is mapping, and which key of that pass is being mapped right
	/// now. Mapper implementations that redirect one property key's update into another (see
	/// VisualElement's BackgroundColor/BackgroundImageSource/SemanticProperties redirects) use this to tell
	/// their own natural, provably-redundant turn within a bulk pass apart from every other invocation -
	/// an explicit single-key <see cref="PropertyMapper.UpdateProperty"/> call (e.g.
	/// <c>Handler.UpdateValue(name)</c>), a re-entrant call raised by a mapper running later in the same
	/// pass, or a call made when no bulk pass is running at all.
	/// </summary>
	/// <remarks>
	/// Passes are tracked in a per-thread stack of reusable frames rather than in a table keyed by handler.
	/// A bulk pass is a strictly synchronous, lexically scoped construct (<c>BeginPass</c>/<c>EndPass</c>
	/// in a <c>try</c>/<c>finally</c>), so a thread-local stack models it exactly: nested passes - whether
	/// on the same handler or on another one - naturally restore their enclosing pass when they end,
	/// concurrent passes on different threads cannot interfere with (or race against) each other, and no
	/// per-pass allocation is needed once a thread's frames have been created.
	/// </remarks>
	internal static class PropertyMapperPassScope
	{
		[ThreadStatic]
		static PropertyMapperPass[]? t_passes;

		[ThreadStatic]
		static int t_depth;

		/// <summary>
		/// Marks the start of a new bulk mapping pass for <paramref name="handler"/> over
		/// <paramref name="keys"/> (the keys of the mapping snapshot being enumerated, in enumeration
		/// order), and returns the frame describing it. The caller must set
		/// <see cref="PropertyMapperPass.CurrentKeyIndex"/> before invoking each key's mapping, and must
		/// pair this with a call to <see cref="EndPass"/> in a <c>finally</c> block so the pass is always
		/// popped - and the enclosing pass, if any, restored - even if a mapping throws.
		/// </summary>
		public static PropertyMapperPass BeginPass(IElementHandler? handler, List<string>? keys)
		{
			var passes = t_passes;
			var depth = t_depth;

			if (passes is null)
			{
				t_passes = passes = new PropertyMapperPass[4];
			}
			else if (depth == passes.Length)
			{
				Array.Resize(ref passes, depth * 2);
				t_passes = passes;
			}

			// Frames are reused across passes on this thread, so a steady-state pass allocates nothing.
			var pass = passes[depth] ??= new PropertyMapperPass();

			pass.Depth = depth;
			pass.Handler = handler;
			pass.Keys = keys;
			pass.CurrentKeyIndex = -1;
			pass.Cancelled = false;

			t_depth = depth + 1;

			return pass;
		}

		/// <summary>
		/// Marks the end of <paramref name="pass"/>, restoring whichever pass enclosed it as the current
		/// one. Clears the frame's references so a finished pass never keeps a handler alive and can never
		/// be matched again.
		/// </summary>
		public static void EndPass(PropertyMapperPass pass)
		{
			pass.Handler = null;
			pass.Keys = null;
			pass.CurrentKeyIndex = -1;

			t_depth = pass.Depth;
		}

		/// <summary>Stops active passes when an opted-in handler leaves its attachment.</summary>
		public static void CancelPassesFor(IElementHandler handler)
		{
			var passes = t_passes;
			if (passes is null)
				return;

			for (int i = t_depth - 1; i >= 0; i--)
			{
				if (ReferenceEquals(passes[i].Handler, handler))
					passes[i].Cancelled = true;
			}
		}

		/// <summary>
		/// The innermost bulk mapping pass currently running on this thread, or <see langword="null"/> if
		/// none is.
		/// </summary>
		public static PropertyMapperPass? Current
		{
			get
			{
				var depth = t_depth;
				return depth > 0 ? t_passes![depth - 1] : null;
			}
		}

		internal static bool IsMapping(IElementHandler handler)
		{
			for (int i = t_depth - 1; i >= 0; i--)
			{
				if (ReferenceEquals(t_passes![i].Handler, handler))
					return true;
			}

			return false;
		}

		/// <summary>
		/// Returns <see langword="true"/> when the caller is running as <paramref name="redirectKey"/>'s
		/// own natural step of a bulk mapping pass for <paramref name="handler"/>, and
		/// <paramref name="canonicalKey"/> has already been mapped earlier in that very same pass - i.e.
		/// when re-dispatching <paramref name="redirectKey"/> into <paramref name="canonicalKey"/> is
		/// provably redundant.
		/// </summary>
		/// <remarks>
		/// This deliberately says nothing about <em>which</em> mapping is registered for
		/// <paramref name="canonicalKey"/>: a derived handler is free to own/override it (ButtonHandler,
		/// PageHandler, ...). All that matters is that the pass already ran whatever mapping that key
		/// resolves to, because that is exactly what re-dispatching would invoke again.
		/// Returns <see langword="false"/> for every other shape of invocation - a standalone
		/// <c>UpdateValue</c>, a re-entrant notification raised by a later mapper in the same pass (the
		/// current step is then that other key, not <paramref name="redirectKey"/>), a pass belonging to a
		/// different handler, or a mapper ordering in which <paramref name="canonicalKey"/> does not
		/// precede <paramref name="redirectKey"/> (or is absent entirely).
		/// </remarks>
		public static bool IsRedundantBulkPassRedirect(IElementHandler? handler, string redirectKey, string canonicalKey)
		{
			if (handler is null)
			{
				return false;
			}

			var pass = Current;
			if (pass is null || pass.Cancelled || !ReferenceEquals(pass.Handler, handler))
			{
				return false;
			}

			var keys = pass.Keys;
			var currentKeyIndex = pass.CurrentKeyIndex;

			// Only the pass's own enumeration step for `redirectKey` is skippable. Anything else reaching
			// this mapping (a re-entrant `UpdateValue` raised while some other key is being mapped, for
			// instance) is a genuine request that must be honored.
			if (keys is null || currentKeyIndex < 0 || currentKeyIndex >= keys.Count ||
				!string.Equals(keys[currentKeyIndex], redirectKey, StringComparison.Ordinal))
			{
				return false;
			}

			// `canonicalKey` must have already had its turn in this same pass. Scanning is bounded by the
			// current step and only ever happens on a redirect key's own turn (a handful of times per
			// pass), so it stays well below the cost of the platform work a redundant redirect would do.
			for (int i = 0; i < currentKeyIndex; i++)
			{
				if (string.Equals(keys[i], canonicalKey, StringComparison.Ordinal))
				{
					return true;
				}
			}

			return false;
		}
	}

	/// <summary>
	/// A single, in-progress bulk <see cref="PropertyMapper.UpdateProperties"/> pass. Instances are pooled
	/// and reused per thread by <see cref="PropertyMapperPassScope"/>; they are only meaningful between the
	/// <c>BeginPass</c> that hands one out and the matching <c>EndPass</c>.
	/// </summary>
	internal sealed class PropertyMapperPass
	{
		/// <summary>This pass's index in its thread's pass stack; restored as the depth when it ends.</summary>
		public int Depth;

		/// <summary>The handler whose properties this pass is mapping.</summary>
		public IElementHandler? Handler;

		/// <summary>The keys being enumerated by this pass, in enumeration order.</summary>
		public List<string>? Keys;

		/// <summary>The index in <see cref="Keys"/> of the key currently being mapped, or -1 if none.</summary>
		public int CurrentKeyIndex;

		public bool Cancelled;

		public bool IsMappingKey(IElementHandler handler, string key) =>
			ReferenceEquals(Handler, handler) && Keys is { } keys &&
			(uint)CurrentKeyIndex < (uint)keys.Count && keys[CurrentKeyIndex] == key;
	}

	public interface IPropertyMapper
	{
		Action<IElementHandler, IElement>? GetProperty(string key);

		IEnumerable<string> GetKeys();

		void UpdateProperties(IElementHandler elementHandler, IElement virtualView);

		void UpdateProperty(IElementHandler elementHandler, IElement virtualView, string property);
	}

	public interface IPropertyMapper<out TVirtualView, out TViewHandler> : IPropertyMapper
		where TVirtualView : IElement
		where TViewHandler : IElementHandler
	{
		void Add(string key, Action<TViewHandler, TVirtualView> action);
	}

	public class PropertyMapper<TVirtualView, TViewHandler> : PropertyMapper, IPropertyMapper<TVirtualView, TViewHandler>
		where TVirtualView : IElement
		where TViewHandler : IElementHandler
	{
#if IOS || MACCATALYST
		// Subclasses of nonsealed base types can implement IImageButton even if the base type does not.
		static readonly bool s_mayMapImageButton =
			!typeof(TVirtualView).IsSealed || typeof(IImageButton).IsAssignableFrom(typeof(TVirtualView));

		private protected override bool MayMapImageButton => s_mayMapImageButton;
#endif

		private protected override Func<string, Action<IElementHandler, IElement>?> CreateBaseGetProperty() => base.GetProperty;

		public PropertyMapper()
		{
		}

		public PropertyMapper(params IPropertyMapper[] chained)
			: base(chained)
		{
		}

		internal PropertyMapper<TVirtualView, TViewHandler> WithFrameworkMappingsSealed()
		{
			SealFrameworkMappings();
			return this;
		}

		public Action<TViewHandler, TVirtualView> this[string key]
		{
			get
			{
				var mapping = GetProperty(key) ?? throw new IndexOutOfRangeException($"Unable to find mapping for '{nameof(key)}'.");

				// Inherited and already-captured mappings carry their own lookup state.
				if (!_mapper.ContainsKey(key) || IsCapturedMapping(mapping))
					return new Action<TViewHandler, TVirtualView>((h, v) => mapping(h, v));

				// Resolve a local mapping on invocation, as it was after the app customizations recorded so far. A
				// replacement that wraps the returned mapping then still includes framework remaps that run lazily
				// later, as they would have when the remaps ran at startup.
				var sequence = MappingCustomizationSequence.Current;
#if IOS || MACCATALYST
				if (key == nameof(IButtonStroke.CornerRadius) || (key == nameof(IView.Background) && MayMapImageButton))
				{
					var scoped = WrapPlatformMapping(key, (h, v) => GetPropertyAsOf(key, sequence)?.Invoke(h, v));
					return (h, v) => scoped(h, v);
				}
#endif
				return new Action<TViewHandler, TVirtualView>((h, v) => GetPropertyAsOf(key, sequence)?.Invoke(h, v));
			}
			set => Add(key, value);
		}

		public void Add(string key, Action<TViewHandler, TVirtualView> action)
		{
			Action<IElementHandler, IElement> mapping = (h, v) =>
			{
				if (v is TVirtualView vv)
				{
					action?.Invoke((TViewHandler)h, vv);
				}
				else
				{
					UpdateChainedProperty(key, h, v);
				}
			};
#if IOS || MACCATALYST
			// Base-typed mappers can also register aliases for ImageButton.
			if (key != nameof(IButtonStroke.CornerRadius) && s_mayMapImageButton)
				SetPropertyCore(key, (h, v) => InvokeMappingComposition(mapping, h, v));
			else
#endif
			SetPropertyCore(key, mapping);
		}
	}

	public class PropertyMapper<TVirtualView> : PropertyMapper<TVirtualView, IElementHandler>
		where TVirtualView : IElement
	{
		public PropertyMapper()
		{
		}

		public PropertyMapper(params PropertyMapper[] chained)
			: base(chained)
		{
		}
	}
}