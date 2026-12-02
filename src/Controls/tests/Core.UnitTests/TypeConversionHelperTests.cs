using System;
using System.Reflection;
using System.Reflection.Metadata;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class TypeConversionHelperTests
	{
		[Fact]
		public void ImplicitCastOperatorLookupIsCached()
		{
			Assert.SkipWhen(MetadataUpdater.IsSupported, "The cache is bypassed when metadata updates are supported.");

			var first = TypeConversionHelper.GetImplicitCastOperator(typeof(Color), typeof(Brush));
			var second = TypeConversionHelper.GetImplicitCastOperator(typeof(Color), typeof(Brush));

			Assert.NotNull(first);
			Assert.Same(first, second);
			Assert.Equal(typeof(Brush).GetMethod("op_Implicit", new[] { typeof(Color) }), first.Method);
		}

		[Fact]
		public void MissingImplicitCastOperatorIsCached()
		{
			Assert.SkipWhen(MetadataUpdater.IsSupported, "The cache is bypassed when metadata updates are supported.");

			Assert.Null(TypeConversionHelper.GetImplicitCastOperator(typeof(NoImplicitOperator), typeof(Brush)));

			Assert.True(TypeConversionHelper.s_implicitCastOperators.TryGetValue((typeof(NoImplicitOperator), typeof(Brush)), out var cached));
			Assert.Null(cached);
			Assert.False(TypeConversionHelper.TryConvert(new NoImplicitOperator(), typeof(Brush), out _));
		}

		[Fact]
		public void ExceptionThrownByImplicitCastOperatorIsWrapped()
		{
			var ex = Assert.Throws<TargetInvocationException>(() => TypeConversionHelper.TryConvert(new ThrowingImplicitOperator(), typeof(Brush), out _));

			Assert.IsType<InvalidOperationException>(ex.InnerException);
		}

		class NoImplicitOperator
		{
		}

		class ThrowingImplicitOperator
		{
			public static implicit operator Brush(ThrowingImplicitOperator value) => throw new InvalidOperationException();
		}
	}
}
