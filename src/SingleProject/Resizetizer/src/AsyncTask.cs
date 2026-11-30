using System;
using System.Collections;
using System.Threading;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Microsoft.Maui.Resizetizer
{
	/// <summary>
	/// Don't use AsyncTask directly, use MauiAsyncTask instead and override ExecuteAsync().
	/// 
	/// Base class for tasks that need long-running cancellable asynchronous tasks 
	/// that don't block the UI thread in the IDE.
	/// </summary>
	public class AsyncTask : Task, ICancelableTask, IMultiThreadableTask
	{
		readonly CancellationTokenSource cts = new CancellationTokenSource();
		readonly Queue eventQueue = new Queue();
		readonly object eventlock = new object();
		readonly int uiThreadId;
		bool cancellationRequested;
		bool cancellationSignaled;
		bool completed;
		int disposed;

		/// <summary>
		/// Indicates if the task will yield the node during tool execution.
		/// </summary>
		public bool YieldDuringToolExecution { get; set; }

		/// <summary>
		/// The cancellation token to notify the cancellation requests
		/// </summary>
		public CancellationToken CancellationToken => cts.Token;

		/// <summary>
		/// The per-project environment provided by MSBuild. Use it to resolve relative paths and
		/// read environment variables instead of the process-wide working directory and environment.
		/// </summary>
		public TaskEnvironment TaskEnvironment { get; set; } = TaskEnvironment.Fallback;

		/// <summary>
		/// Gets the directory relative paths are resolved against: the project directory provided
		/// by <see cref="TaskEnvironment"/>.
		/// </summary>
		protected string WorkingDirectory => TaskEnvironment.ProjectDirectory;

		[Obsolete("Do not use the Log.LogXXXX from within your Async task as it will Lock the Visual Studio UI. Use the this.LogXXXX methods instead.")]
		private new TaskLoggingHelper Log => base.Log;

		/// <summary>
		/// Initializes the task.
		/// </summary>
		public AsyncTask()
		{
			YieldDuringToolExecution = false;
			uiThreadId = Thread.CurrentThread.ManagedThreadId;
		}

		public void Cancel()
		{
			lock (eventlock)
			{
				cancellationRequested = true;
				Monitor.Pulse(eventlock);
			}
		}

		protected void Complete(System.Threading.Tasks.Task task)
		{
			if (task.Exception != null)
			{
				var ex = task.Exception.GetBaseException();
				LogError(ex.Message + Environment.NewLine + ex.StackTrace);
			}
			Complete();
		}

		public void Complete()
		{
			lock (eventlock)
			{
				completed = true;
				Monitor.Pulse(eventlock);
			}
		}

		public void LogDebugTaskItems(string message, string[] items)
		{
			LogDebugMessage(message);

			if (items == null)
				return;

			foreach (var item in items)
				LogDebugMessage("	{0}", item);
		}

		public void LogDebugTaskItems(string message, ITaskItem[] items)
		{
			LogDebugMessage(message);

			if (items == null)
				return;

			foreach (var item in items)
				LogDebugMessage("	{0}", item.ItemSpec);
		}

		public void LogMessage(string message) => LogMessage(message, importance: MessageImportance.Normal);

		public void LogMessage(string message, params object[] messageArgs) => LogMessage(string.Format(message, messageArgs));

		public void LogDebugMessage(string message) => LogMessage(message, importance: MessageImportance.Low);

		public void LogDebugMessage(string message, params object[] messageArgs) => LogMessage(string.Format(message, messageArgs), importance: MessageImportance.Low);

		public void LogMessage(string message, MessageImportance importance = MessageImportance.Normal)
		{
			if (uiThreadId == Thread.CurrentThread.ManagedThreadId)
			{
#pragma warning disable 618
				Log.LogMessage(importance, message);
				return;
#pragma warning restore 618
			}

			var data = new BuildMessageEventArgs(
					message: message,
					helpKeyword: null,
					senderName: null,
					importance: importance
			);
			EnqueueMessage(data);
		}

		public void LogError(string message) => LogCodedError(code: null, subcategory: null, message: message, file: null, lineNumber: 0);

		public void LogError(string message, params object[] messageArgs) => LogCodedError(code: null, subcategory: null, message: string.Format(message, messageArgs));

		public void LogCodedError(string code, string subcategory, string message) => LogCodedError(code: code, subcategory: subcategory, message: message, file: null, lineNumber: 0);

		public void LogCodedError(string code, string subcategory, string message, params object[] messageArgs) => LogCodedError(code: code, subcategory: subcategory, message: string.Format(message, messageArgs), file: null, lineNumber: 0);

		public void LogCodedError(string code, string subcategory, string file, int lineNumber, string message, params object[] messageArgs) => LogCodedError(code: code, subcategory: subcategory, message: string.Format(message, messageArgs), file: file, lineNumber: lineNumber);

		public void LogCodedError(string code, string subcategory, string message, string file, int lineNumber)
		{
			if (uiThreadId == Thread.CurrentThread.ManagedThreadId)
			{
#pragma warning disable 618
				Log.LogError(
					subcategory: subcategory,
					errorCode: code,
					helpKeyword: null,
					file: file,
					lineNumber: lineNumber,
					columnNumber: 0,
					endLineNumber: 0,
					endColumnNumber: 0,
					message: message
				);
				return;
#pragma warning restore 618
			}

			var data = new BuildErrorEventArgs(
					subcategory: subcategory,
					code: code,
					file: file,
					lineNumber: lineNumber,
					columnNumber: 0,
					endLineNumber: 0,
					endColumnNumber: 0,
					message: message,
					helpKeyword: null,
					senderName: null
			);
			EnqueueMessage(data);
		}

		public void LogWarning(string message) => LogCodedWarning(code: null, message: message, file: null, lineNumber: 0);

		public void LogWarning(string message, params object[] messageArgs) => LogCodedWarning(code: null, message: string.Format(message, messageArgs));

		public void LogCodedWarning(string code, string message) => LogCodedWarning(code: code, message: message, file: null, lineNumber: 0);

		public void LogCodedWarning(string code, string message, params object[] messageArgs) => LogCodedWarning(code: code, message: string.Format(message, messageArgs), file: null, lineNumber: 0);

		public void LogCodedWarning(string code, string file, int lineNumber, string message, params object[] messageArgs) => LogCodedWarning(code: code, message: string.Format(message, messageArgs), file: file, lineNumber: lineNumber);

		public void LogCodedWarning(string code, string message, string file, int lineNumber)
		{
			if (uiThreadId == Thread.CurrentThread.ManagedThreadId)
			{
#pragma warning disable 618
				Log.LogWarning(
					subcategory: null,
					warningCode: code,
					helpKeyword: null,
					file: file,
					lineNumber: lineNumber,
					columnNumber: 0,
					endLineNumber: 0,
					endColumnNumber: 0,
					message: message
				);
				return;
#pragma warning restore 618
			}
			var data = new BuildWarningEventArgs(
					subcategory: null,
					code: code,
					file: file,
					lineNumber: lineNumber,
					columnNumber: 0,
					endLineNumber: 0,
					endColumnNumber: 0,
					message: message,
					helpKeyword: null,
					senderName: null
			);
			EnqueueMessage(data);
		}

		public void LogCustomBuildEvent(CustomBuildEventArgs e)
		{
			if (uiThreadId == Thread.CurrentThread.ManagedThreadId)
			{
#pragma warning disable 618
				BuildEngine.LogCustomEvent(e);
				return;
#pragma warning restore 618
			}
			EnqueueMessage(e);
		}

		public override bool Execute()
		{
			try
			{
				WaitForCompletion();
#pragma warning disable 618
				return !Log.HasLoggedErrors;
#pragma warning restore 618
			}
			finally
			{
				DisposeCancellationTokenSource();
			}
		}

		void EnqueueMessage(object item)
		{
			lock (eventlock)
			{
				eventQueue.Enqueue(item);
				Monitor.Pulse(eventlock);
			}
		}

		void LogInternal(object args)
		{
			switch (args)
			{
				case BuildMessageEventArgs message:
#pragma warning disable 618
					Log.LogMessage(message.Importance, message.Message);
#pragma warning restore 618
					break;
				case BuildErrorEventArgs error:
#pragma warning disable 618
					Log.LogError(
						subcategory: error.Subcategory,
						errorCode: error.Code,
						helpKeyword: null,
						file: error.File,
						lineNumber: error.LineNumber,
						columnNumber: error.ColumnNumber,
						endLineNumber: error.EndLineNumber,
						endColumnNumber: error.EndColumnNumber,
						message: error.Message);
#pragma warning restore 618
					break;
				case BuildWarningEventArgs warning:
#pragma warning disable 618
					Log.LogWarning(
						subcategory: warning.Subcategory,
						warningCode: warning.Code,
						helpKeyword: null,
						file: warning.File,
						lineNumber: warning.LineNumber,
						columnNumber: warning.ColumnNumber,
						endLineNumber: warning.EndLineNumber,
						endColumnNumber: warning.EndColumnNumber,
						message: warning.Message);
#pragma warning restore 618
					break;
				case CustomBuildEventArgs custom:
					BuildEngine.LogCustomEvent(custom);
					break;
			}
		}

		protected void Yield()
		{
			if (YieldDuringToolExecution && BuildEngine is IBuildEngine3)
				((IBuildEngine3)BuildEngine).Yield();
		}

		protected void Reacquire()
		{
			if (YieldDuringToolExecution && BuildEngine is IBuildEngine3)
				((IBuildEngine3)BuildEngine).Reacquire();
		}

		protected void DisposeCancellationTokenSource()
		{
			if (Interlocked.Exchange(ref disposed, 1) == 0)
				cts.Dispose();
		}

		protected void WaitForCompletion()
		{
			while (true)
			{
				object queuedEvent = null;
				var signalCancellation = false;
				var isCompleted = false;

				lock (eventlock)
				{
					while (eventQueue.Count == 0 && !cancellationRequested && !completed)
						Monitor.Wait(eventlock);

					if (cancellationRequested && !cancellationSignaled)
					{
						cancellationSignaled = true;
						signalCancellation = true;
					}

					if (eventQueue.Count > 0)
					{
						queuedEvent = eventQueue.Dequeue();
					}
					else
					{
						isCompleted = completed;
					}
				}

				if (signalCancellation)
				{
					cts.Cancel();
				}

				if (queuedEvent is not null)
				{
					LogInternal(queuedEvent);
					continue;
				}

				if (isCompleted)
					return;
			}
		}
	}
}