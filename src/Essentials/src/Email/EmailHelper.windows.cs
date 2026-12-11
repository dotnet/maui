#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Microsoft.Maui.ApplicationModel.Communication
{
	static class EmailHelper
	{
		public static Task<bool> ShowComposeNewEmailAsync(PlatformEmailMessage message) =>
			Task.Run(() => SendMail(message) == 0);

		static int SendMail(PlatformEmailMessage message)
		{
			var flags = SendMailFlags.MAPI_LOGON_UI | SendMailFlags.MAPI_DIALOG_MODELESS | SendMailFlags.MAPI_DIALOG;

			var recipients = GetRecipients(message);
			var attachments = GetAttachments(message);
			using var nativeRecipients = new UnmanagedArray<MapiRecipDesc>(recipients);
			using var nativeAttachments = new UnmanagedArray<MapiFileDesc>(attachments);

			var msg = new MapiMessage
			{
				subject = message.Subject,
				noteText = message.Body,
				recipCount = recipients?.Length ?? 0,
				recips = nativeRecipients.DangerousGetHandle(),
				fileCount = attachments?.Length ?? 0,
				files = nativeAttachments.DangerousGetHandle(),
			};

			// SAFETY: Both owned buffers contain the declared number of fully marshalled MAPI
			// descriptors and remain alive until the synchronous native call returns.
			unsafe
			{
				return MAPISendMail(IntPtr.Zero, IntPtr.Zero, ref msg, flags, 0);
			}
		}

		// For fixed-layout MAPI descriptors with scalar and runtime-marshalled string fields.
		// Native callers may borrow, but must not replace or free, the descriptors or their fields.
		internal sealed class UnmanagedArray<TStruct> : SafeHandleZeroOrMinusOneIsInvalid
			where TStruct : struct
		{
			readonly int size = Marshal.SizeOf<TStruct>();
			int initializedCount;

			internal UnmanagedArray(TStruct[]? array) : base(ownsHandle: true)
			{
				if (array is null || array.Length == 0)
					return;

				var byteCount = GetByteCount(array.Length);
				// SAFETY: The checked size covers every slot. Zeroed fields make destruction safe
				// even if marshalling throws after initializing only part of a descriptor.
				unsafe
				{
					var buffer = NativeMemory.AllocZeroed((nuint)byteCount);
					// AllocZeroed throws on failure; keep the non-null invariant explicit before writing.
					if (buffer is null)
						throw new OutOfMemoryException();
					SetHandle((IntPtr)buffer);
				}
				try
				{
					foreach (var item in array)
					{
						var index = initializedCount++;
						// SAFETY: Checked allocation reserves a full native slot for each element.
						// Include this zeroed slot in cleanup before marshalling any of its fields.
						unsafe
						{
							Marshal.StructureToPtr(item, IntPtr.Add(handle, index * size), false);
						}
					}
				}
				catch
				{
					Dispose();
					throw;
				}
			}

			internal static int GetByteCount(int count) => checked(count * Marshal.SizeOf<TStruct>());

			protected override bool ReleaseHandle()
			{
				// SAFETY: These slots were zeroed and fully or partially initialized with TStruct.
				// Callers must not change their layout or release their marshalled fields.
				// The allocation belongs exclusively to this SafeHandle and is released once.
				unsafe
				{
					for (var i = 0; i < initializedCount; i++)
					{
						Marshal.DestroyStructure<TStruct>(IntPtr.Add(handle, i * size));
					}
					NativeMemory.Free((void*)handle);
				}
				return true;
			}
		}

		static MapiRecipDesc[]? GetRecipients(PlatformEmailMessage message)
		{
			var recipCount = checked(message.To.Count + message.CC.Count + message.Bcc.Count);

			if (recipCount == 0)
				return null;

			var recipients = new MapiRecipDesc[recipCount];

			var idx = 0;
			foreach (var to in message.To)
				recipients[idx++] = Create(to, RecipientClass.MAPI_TO);
			foreach (var cc in message.CC)
				recipients[idx++] = Create(cc, RecipientClass.MAPI_CC);
			foreach (var bcc in message.Bcc)
				recipients[idx++] = Create(bcc, RecipientClass.MAPI_BCC);

			return recipients;

			static MapiRecipDesc Create(PlatformEmailRecipient recipient, RecipientClass type)
			{
				return new MapiRecipDesc
				{
					name = recipient.Address,
					recipClass = type
				};
			}
		}

		static MapiFileDesc[]? GetAttachments(PlatformEmailMessage message)
		{
			var attachCount = message.Attachments.Count;

			if (attachCount == 0)
				return null;

			var attachments = new MapiFileDesc[attachCount];

			var idx = 0;
			foreach (var file in message.Attachments)
				attachments[idx++] = Create(file);

			return attachments;

			static MapiFileDesc Create(string filename)
			{
				return new MapiFileDesc
				{
					name = Path.GetFileName(filename),
					path = filename,
					position = -1
				};
			}
		}

		[DllImport("MAPI32.DLL")]
		static extern unsafe int MAPISendMail(IntPtr sess, IntPtr hwnd, ref MapiMessage message, SendMailFlags flg, int rsv);

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
		struct MapiMessage
		{
			private int reserved;
			public string? subject;
			public string? noteText;
			public string? messageType;
			public string? dateReceived;
			public string? conversationID;
			public int flags;
			public IntPtr originator;
			public int recipCount;
			public IntPtr recips;
			public int fileCount;
			public IntPtr files;
		}

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
		struct MapiFileDesc
		{
			private int reserved;
			public int flags;
			public int position;
			public string? path;
			public string? name;
			public IntPtr type;
		}

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
		struct MapiRecipDesc
		{
			private int reserved;
			public RecipientClass recipClass;
			public string? name;
			public string? address;
			public int eIDSize;
			public IntPtr entryID;
		}

		enum RecipientClass
		{
			MAPI_ORIG = 0,
			MAPI_TO,
			MAPI_CC,
			MAPI_BCC
		};

		[Flags]
		enum SendMailFlags
		{
			MAPI_LOGON_UI = 0x00000001,
			MAPI_DIALOG_MODELESS = 0x00000004,
			MAPI_DIALOG = 0x00000008,
		}
	}

	class PlatformEmailMessage
	{
		public string? Body { get; set; }

		public string? Subject { get; set; }

		public List<PlatformEmailRecipient> To { get; } = new();

		public List<PlatformEmailRecipient> CC { get; } = new();

		public List<PlatformEmailRecipient> Bcc { get; } = new();

		public List<string> Attachments { get; } = new();
	}

	class PlatformEmailRecipient
	{
		public PlatformEmailRecipient(string address)
		{
			Address = address;
		}

		public string Address { get; set; }
	}
}