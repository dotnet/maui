#nullable enable
using System;
using System.Diagnostics.CodeAnalysis;

namespace Microsoft.Maui.Controls.Xaml
{
	/// <summary>Identifies the type created from an assembly's Generic.xaml resource dictionary.</summary>
	/// <remarks>The XAML source generator adds this attribute. Resource lookups fall back to Generic.xaml after the application resources.</remarks>
	[AttributeUsage(AttributeTargets.Assembly, Inherited = false, AllowMultiple = false)]
	public sealed class GenericResourcesAttribute : Attribute
	{
		/// <summary>Creates a new <see cref="GenericResourcesAttribute"/>.</summary>
		/// <param name="type">The <see cref="ResourceDictionary"/> type created from Generic.xaml.</param>
		public GenericResourcesAttribute([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type type)
		{
			Type = type;
		}

		/// <summary>Gets the <see cref="ResourceDictionary"/> type created from Generic.xaml.</summary>
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
		public Type Type { get; }
	}
}
