using System;
using System.Diagnostics.CodeAnalysis;

namespace Microsoft.Maui.Handlers;

[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
internal class ElementHandlerAttribute : Attribute
{
	// Not annotated: DynamicallyAccessedMemberTypes.All on an element type also keeps its nested handler
	// attributes, and reflection access to an annotated field is reported (IL2110) at that caller.
	readonly Type? _handlerType;

	public ElementHandlerAttribute()
	{
	}

	public ElementHandlerAttribute([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type handlerType)
	{
		_handlerType = handlerType;
	}

	[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
	public Type? HandlerType => GetHandlerType();

	/// <summary>
	/// Gets the handler type for the annotated element. A conditional attribute returns <see langword="null"/> when
	/// it declares no handler in the current configuration; resolution then continues as if it were absent.
	/// </summary>
	[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
	[UnconditionalSuppressMessage("Trimming", "IL2078:DynamicallyAccessedMembers", Justification = "_handlerType is only assigned from the constructor parameter annotated with PublicConstructors.")]
	public virtual Type? GetHandlerType()
		=> _handlerType ?? throw new InvalidOperationException($"{GetType().FullName} must provide a handler type or override {nameof(GetHandlerType)}.");

	internal virtual IElementHandler? CreateHandler() => null;
}

internal sealed class ElementHandlerAttribute<
	[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler> : ElementHandlerAttribute
	where THandler : IElementHandler, new()
{
	[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
	public override Type GetHandlerType() => typeof(THandler);

	internal override IElementHandler CreateHandler() => new THandler();
}
