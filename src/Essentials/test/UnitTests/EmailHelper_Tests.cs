using System;
using System.Runtime.InteropServices;
using Microsoft.Maui.ApplicationModel.Communication;
using Xunit;

namespace Tests
{
	public class EmailHelper_Tests
	{
		[Fact]
		public void UnmanagedArrayRejectsOverflowBeforeAllocation()
		{
			var size = Marshal.SizeOf<Descriptor>();
			var maxCount = int.MaxValue / size;

			Assert.Equal(maxCount * size, EmailHelper.UnmanagedArray<Descriptor>.GetByteCount(maxCount));
			Assert.Throws<OverflowException>(() => EmailHelper.UnmanagedArray<Descriptor>.GetByteCount(maxCount + 1));
			Assert.Throws<OverflowException>(() => EmailHelper.UnmanagedArray<Descriptor>.GetByteCount(int.MaxValue));
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void EmptyUnmanagedArrayHasNullPointer(bool useNull)
		{
			using var buffer = new EmailHelper.UnmanagedArray<Descriptor>(useNull ? null : Array.Empty<Descriptor>());

			Assert.True(buffer.IsInvalid);
			Assert.Equal(IntPtr.Zero, buffer.DangerousGetHandle());
		}

		[Fact]
		public void UnmanagedArrayMarshalsConsecutiveDescriptorsAndDisposes()
		{
			var descriptors = new[]
			{
				new Descriptor { Name = "first", Value = 12 },
				new Descriptor { Name = "second", Value = 34 },
			};
			var buffer = new EmailHelper.UnmanagedArray<Descriptor>(descriptors);
			using (buffer)
			{
				for (var i = 0; i < descriptors.Length; i++)
				{
					// SAFETY: The owner is live and each index addresses one initialized descriptor.
					unsafe
					{
						var actual = Marshal.PtrToStructure<Descriptor>(IntPtr.Add(buffer.DangerousGetHandle(), i * Marshal.SizeOf<Descriptor>()));
						Assert.Equal(descriptors[i].Name, actual.Name);
						Assert.Equal(descriptors[i].Value, actual.Value);
					}
				}
			}

			Assert.True(buffer.IsClosed);
			buffer.Dispose();
		}

		[Fact]
		public void UnmanagedArrayPropagatesPartialMarshallingFailure()
		{
			var descriptors = new[]
			{
				new ArrayDescriptor { Name = "complete", Values = new[] { 1, 2 } },
				new ArrayDescriptor { Name = "partial", Values = new[] { 3 } },
			};

			Assert.Throws<ArgumentException>(() => new EmailHelper.UnmanagedArray<ArrayDescriptor>(descriptors));
		}

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
		struct Descriptor
		{
			public string Name;
			public int Value;
		}

		[StructLayout(LayoutKind.Sequential)]
		struct ArrayDescriptor
		{
			public string Name;
			[MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)]
			public int[] Values;
		}
	}
}
