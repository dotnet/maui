using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Threading;

namespace Microsoft.Maui.Controls.Xaml;

sealed class RuntimeXamlReflectionCache
{
	static RuntimeXamlReflectionCache s_current = new();

	internal static RuntimeXamlReflectionCache Current => Volatile.Read(ref s_current);

	internal readonly ConcurrentDictionary<(Type ParentType, string Name), bool> DataTypeInheritance = new();
	internal readonly ConcurrentDictionary<Type, (MethodInfo Method, Type ParameterType)> CollectionAddMethods = new();

	internal static void Clear() => Interlocked.Exchange(ref s_current, new());
}
