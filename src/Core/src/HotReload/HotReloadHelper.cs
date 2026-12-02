#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;

namespace Microsoft.Maui.HotReload
{
	public static class MauiHotReloadHelper
	{
		static long handlerCacheGeneration;
		internal static long HandlerCacheGeneration => Interlocked.Read(ref handlerCacheGeneration);

		static IMauiHandlersCollection? HandlerService;
		//static IMauiHandlersServiceProvider? HandlerServiceProvider;
		public static void RegisterHandlers(IMauiHandlersCollection handlerService)
		{
			if (!RuntimeFeature.IsHotReloadEnabled)
				return;

			lock (handlerReplacementLock)
			{
				if (ReferenceEquals(HandlerService, handlerService))
					return;

				// Replacements already applied to a previous collection still need to be applied to this one.
				replacedHandlers.Clear();
				HandlerService = handlerService;

				if (!pendingHandlerReplacements.IsEmpty)
				{
					// Applying a replacement adds a descriptor, so enumerate a snapshot of the collection.
					foreach (var descriptor in handlerService.ToArray())
					{
						if (handlerService.TryGetService(descriptor.ServiceType, out var currentDescriptor)
							&& ReferenceEquals(descriptor, currentDescriptor)
							&& GetRegisteredHandlerType(descriptor) is Type handlerType)
						{
							TryApplyPendingHandlerReplacement(handlerService, descriptor.ServiceType, handlerType);
						}
					}
				}
			}
		}
		public static void AddActiveView(IHotReloadableView view)
		{
			if (RuntimeFeature.IsHotReloadEnabled)
				ActiveViews.Add(view);
		}
		public static void Reset()
		{
			if (!RuntimeFeature.IsHotReloadEnabled)
				return;

			Interlocked.Increment(ref handlerCacheGeneration);
			replacedViews.Clear();
			activatedHandlerTypes = new();

			lock (handlerReplacementLock)
			{
				replacedHandlers.Clear();
				pendingHandlerReplacements.Clear();
			}
		}
		public static bool IsEnabled { get; set; } = Debugger.IsAttached;

		internal static bool IsSupported
			=> RuntimeFeature.IsHotReloadEnabled && System.Reflection.Metadata.MetadataUpdater.IsSupported;

		public static void Register(IHotReloadableView view, params object[] parameters)
		{
			// Check separately to avoid trim warnings
			if (!IsSupported)
				return;

			if (!IsEnabled)
				return;

			currentViews[view] = parameters;
		}

		public static void UnRegister(IHotReloadableView view)
		{
			// Check separately to avoid trim warnings
			if (!IsSupported)
				return;

			currentViews.Remove(view);
		}
		public static bool IsReplacedView(IHotReloadableView view, IView newView)
		{
			// Check separately to avoid trim warnings
			if (!IsSupported)
				return false;

			if (!IsEnabled)
				return false;

			if (view == null || newView == null)
				return false;

			if (!replacedViews.TryGetValue(view.GetType().FullName!, out var newViewType))
				return false;
			return newView.GetType() == newViewType;
		}
		public static IView GetReplacedView(IHotReloadableView view)
		{
			// Check separately to avoid trim warnings
			if (!IsSupported)
				return view;

			if (!IsEnabled)
				return view;

			var viewType = view.GetType();
			if (!replacedViews.TryGetValue(viewType.FullName!, out var newViewType) || viewType == newViewType)
				return view;

			currentViews.TryGetValue(view, out var parameters);
			try
			{
				//TODO: Add in a way to use IoC and DI
				var newView = (IView)(parameters?.Length > 0 ? Activator.CreateInstance(newViewType, args: parameters) : Activator.CreateInstance(newViewType))!;
				TransferState(view, newView);
				return newView;
			}
			catch (MissingMethodException)
			{
				Debug.WriteLine("You are using trying to HotReload a view that requires Parameters. Please call `HotReloadHelper.Register(this, params);` in the constructor;");
				//TODO: Notify that we couldnt hot reload.
				return view;
			}
			catch (Exception ex)
			{
				Debug.WriteLine($"Error Hotreloading type: {newViewType}");
				Debug.WriteLine(ex);
				//TODO: Notify that we couldnt hot reload.
				return view;
			}

		}

		static void TransferState(IHotReloadableView oldView, IView newView)
		{
			oldView.TransferState(newView);
		}

		static internal readonly WeakList<IHotReloadableView> ActiveViews = new WeakList<IHotReloadableView>();
		static Dictionary<string, Type> replacedViews = new(StringComparer.Ordinal);
		static Dictionary<IHotReloadableView, object[]> currentViews = new Dictionary<IHotReloadableView, object[]>();
		static Dictionary<string, List<KeyValuePair<Type, Type>>> replacedHandlers = new(StringComparer.Ordinal);
		static ConcurrentDictionary<string, Type> pendingHandlerReplacements = new(StringComparer.Ordinal);
		static ConditionalWeakTable<ServiceDescriptor, ActivatedHandlerType> activatedHandlerTypes = new();
		static readonly object handlerReplacementLock = new();

		/// <summary>
		/// Records the handler type activated from <paramref name="descriptor"/>, which a factory registration only reveals
		/// on activation, and applies a pending Hot Reload replacement of that type when <paramref name="collection"/> is
		/// the collection registered through <see cref="RegisterHandlers"/>.
		/// </summary>
		/// <returns><see langword="true"/> if a replacement was registered in <paramref name="collection"/>, so the caller
		/// must resolve the view type again instead of returning the handler it activated.</returns>
		[UnconditionalSuppressMessage("Trimming", "IL2026",
			Justification = "Pending replacements are only populated by the trim-incompatible Hot Reload path.")]
		[UnconditionalSuppressMessage("AOT", "IL3050",
			Justification = "Pending replacements are only populated by the AOT-incompatible Hot Reload path.")]
		internal static bool RegisterHandlerType(object collection, ServiceDescriptor descriptor, Type handlerType)
		{
			if (!RuntimeFeature.IsHotReloadEnabled)
				return false;

			activatedHandlerTypes.GetValue(descriptor, static _ => new()).Type = handlerType;
			return ReferenceEquals(collection, HandlerService)
				&& ApplyPendingHandlerReplacement(descriptor.ServiceType, handlerType);
		}

		/// <summary>
		/// Applies a pending Hot Reload replacement of <paramref name="handlerType"/> to <paramref name="viewType"/> when
		/// registering a new collection, or when resolving an <see cref="Handlers.ElementHandlerAttribute"/> without a
		/// collection descriptor that <see cref="RegisterHandlerReplacement"/> can find.
		/// Only the collection registered through <see cref="RegisterHandlers"/> receives replacements, so resolving
		/// through another app's factory leaves both apps' registrations unchanged. The factory reinstalls an attribute
		/// handler's replacement if its registration was removed.
		/// </summary>
		/// <returns><see langword="true"/> if a replacement was registered in <paramref name="collection"/>, so resolving the view again uses it.</returns>
		[UnconditionalSuppressMessage("Trimming", "IL2026",
			Justification = "Pending replacements are only populated by the trim-incompatible Hot Reload path.")]
		[UnconditionalSuppressMessage("AOT", "IL3050",
			Justification = "Pending replacements are only populated by the AOT-incompatible Hot Reload path.")]
		internal static bool TryApplyPendingHandlerReplacement(object collection, Type viewType, Type handlerType) =>
			RuntimeFeature.IsHotReloadEnabled && !pendingHandlerReplacements.IsEmpty
				&& ReferenceEquals(collection, HandlerService)
				&& ApplyPendingHandlerReplacement(viewType, handlerType, reinstall: true);

		[RequiresUnreferencedCode("Hot Reload is not trim compatible")]
		[RequiresDynamicCode("Hot Reload is not AOT compatible")]
		static bool ApplyPendingHandlerReplacement(Type viewType, Type handlerType, bool reinstall = false)
		{
			if (pendingHandlerReplacements.IsEmpty || HandlerService is null || handlerType.FullName is not string handlerTypeName)
				return false;

			lock (handlerReplacementLock)
			{
				if (!pendingHandlerReplacements.TryGetValue(handlerTypeName, out var newHandlerType))
					return false;

				var handler = new KeyValuePair<Type, Type>(viewType, handlerType);
				if (!replacedHandlers.TryGetValue(handlerTypeName, out var views))
				{
					views = new List<KeyValuePair<Type, Type>>();
					replacedHandlers[handlerTypeName] = views;
				}

				if (!views.Contains(handler))
					views.Add(handler);
				else if (!reinstall)
					return false;

				RegisterHandler(handler, newHandlerType);
				return true;
			}
		}

		[RequiresUnreferencedCode("Hot Reload is not trim compatible")]
		[RequiresDynamicCode("Hot Reload is not AOT compatible")]
		public static void RegisterReplacedView(string oldViewType, Type newViewType)
		{
			// Check separately to avoid trim warnings
			if (!IsSupported)
				return;

			if (!IsEnabled)
				return;

			Interlocked.Increment(ref handlerCacheGeneration);

			Action<MethodInfo> executeStaticMethod = (method) =>
			{
				try
				{
					method?.Invoke(null, null);
				}
				catch (Exception ex)
				{
					Debug.WriteLine($"Error calling {method.Name} on type: {newViewType}");
					Debug.WriteLine(ex);
					//TODO: Notify that we couldnt execute OnHotReload for the Method;
				}
			};

			var onHotReloadMethods = newViewType.GetOnHotReloadMethods();
			onHotReloadMethods.ForEach(x => executeStaticMethod(x));

			if (typeof(IHotReloadableView).IsAssignableFrom(newViewType))
				replacedViews[oldViewType] = newViewType;

			if (typeof(IViewHandler).IsAssignableFrom(newViewType))
				RegisterHandlerReplacement(oldViewType, newViewType);
		}

		[RequiresUnreferencedCode("Hot Reload is not trim compatible")]
		[RequiresDynamicCode("Hot Reload is not AOT compatible")]
		internal static void RegisterHandlerReplacement(string oldHandlerType, Type newHandlerType)
		{
			if (!RuntimeFeature.IsHotReloadEnabled)
				return;

			_ = HandlerService ?? throw new ArgumentNullException(nameof(HandlerService));

			List<KeyValuePair<Type, Type>> views;
			lock (handlerReplacementLock)
			{
				pendingHandlerReplacements[oldHandlerType] = newHandlerType;
				if (replacedHandlers.TryGetValue(oldHandlerType, out var registeredViews))
				{
					views = registeredViews.ToList();
				}
				else
				{
					// Match by name, like the replacement request itself. Looking the name up in the loaded
					// assemblies can find a different Type when an assembly is loaded more than once.
					views = HandlerService
						.Select(x => new KeyValuePair<Type, Type?>(x.ServiceType, GetRegisteredHandlerType(x)))
						.Where(x => x.Value?.FullName == oldHandlerType)
						.Select(x => new KeyValuePair<Type, Type>(x.Key, x.Value!))
						.Distinct()
						.ToList();

					if (views.Count > 0)
						replacedHandlers[oldHandlerType] = views.ToList();
				}

				foreach (var view in views)
					RegisterHandler(view, newHandlerType);
			}
		}

		static Type? GetRegisteredHandlerType(ServiceDescriptor descriptor) =>
			descriptor.ImplementationType
				?? (activatedHandlerTypes.TryGetValue(descriptor, out var activatedHandlerType) ? activatedHandlerType.Type : null);

		sealed class ActivatedHandlerType
		{
			public Type? Type { get; set; }
		}

		[RequiresUnreferencedCode("Hot Reload is not trim compatible")]
		[RequiresDynamicCode("Hot Reload is not AOT compatible")]
		static void RegisterHandler(KeyValuePair<Type, Type> pair, Type newHandler)
		{
			_ = HandlerService ?? throw new ArgumentNullException(nameof(HandlerService));
			var view = pair.Key;
			var newType = newHandler;
			if (pair.Value.IsGenericType)
				newType = pair.Value.GetGenericTypeDefinition().MakeGenericType(newHandler);
			HandlerService.AddHandler(view, newType);
		}

		public static void TriggerReload()
		{
			if (!RuntimeFeature.IsHotReloadEnabled)
				return;

			List<IHotReloadableView>? roots = null;
			while (roots == null)
			{
				try
				{
					roots = ActiveViews.Where(x => x != null && x.Parent == null).ToList();
				}
				catch
				{
					//Sometimes we get list changed exception.
				}
			}

			foreach (var view in roots)
			{
				view!.Reload();
			}
		}
		#region Metadata Update Handler
		[RequiresUnreferencedCode("Hot Reload is not trim compatible")]
		[RequiresDynamicCode("Hot Reload is not AOT compatible")]
		public static void UpdateApplication(Type[] types)
		{
			if (!RuntimeFeature.IsHotReloadEnabled)
				return;

			Interlocked.Increment(ref handlerCacheGeneration);
			IsEnabled = true;
			foreach (var t in types)
				RegisterReplacedView(t.FullName ?? "", t);
		}
		public static void ClearCache(Type[] types)
		{
			if (!RuntimeFeature.IsHotReloadEnabled)
				return;

			Interlocked.Increment(ref handlerCacheGeneration);
			TriggerReload();
		}
		#endregion
	}
}
