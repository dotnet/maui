using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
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

		[Theory]
		[InlineData(true, true)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(false, false)]
		public async Task ImplicitCastOperatorLookupDoesNotRootCollectibleTypes(bool collectibleSource, bool hasOperator)
		{
			Assert.SkipWhen(MetadataUpdater.IsSupported, "The cache is bypassed when metadata updates are supported.");

			var collectibleType = ConvertUsingCollectibleType(collectibleSource, hasOperator);

			Assert.False(await collectibleType.WaitForCollect(), "The implicit operator lookup rooted a collectible type.");
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference ConvertUsingCollectibleType(bool collectibleSource, bool hasOperator)
		{
			var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("CollectibleConversionTypes"), AssemblyBuilderAccess.RunAndCollect);
			var collectibleType = assembly.DefineDynamicModule("Main").DefineType("CollectibleArgument", TypeAttributes.Public).CreateType();
			var constructedType = typeof(ImplicitOperator<>).MakeGenericType(collectibleType);
			Assert.True(constructedType.IsCollectible);

			if (collectibleSource)
			{
				var value = Activator.CreateInstance(constructedType);
				var target = hasOperator ? typeof(Brush) : typeof(Thickness);
				Assert.Equal(hasOperator, TypeConversionHelper.TryConvert(value, target, out var result));
				if (hasOperator)
					Assert.Equal(Colors.Red, Assert.IsType<SolidColorBrush>(result).Color);
			}
			else
			{
				object value = hasOperator ? 42 : new NoImplicitOperator();
				Assert.Equal(hasOperator, TypeConversionHelper.TryConvert(value, constructedType, out var result));
				if (hasOperator)
					Assert.IsType(constructedType, result);
			}

			return new WeakReference(collectibleType);
		}

		class ImplicitOperator<T>
		{
			public static implicit operator Brush(ImplicitOperator<T> value) => new SolidColorBrush(Colors.Red);
			public static implicit operator ImplicitOperator<T>(int value) => new();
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
