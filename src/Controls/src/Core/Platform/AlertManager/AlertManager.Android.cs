#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Android.App;
using Android.Content;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using AndroidX.AppCompat.Widget;
using Google.Android.Material.Dialog;
using Microsoft.Maui.Controls.Diagnostics;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Platform;
using static Android.Views.ViewGroup;
using AButton = Android.Widget.Button;
using AppCompatActivity = AndroidX.AppCompat.App.AppCompatActivity;
using AppCompatAlertDialog = AndroidX.AppCompat.App.AlertDialog;
using AProgressBar = Android.Widget.ProgressBar;
using AView = Android.Views.View;
using AWindow = Android.Views.Window;

namespace Microsoft.Maui.Controls.Platform
{
	internal partial class AlertManager
	{
		private partial IAlertManagerSubscription CreateSubscription(IMauiContext mauiContext)
		{
			Context context = mauiContext.Context;
			Activity activity = context.GetActivity();

			return new AlertRequestHelper(activity, mauiContext);
		}

		internal sealed partial class AlertRequestHelper
		{
			int _busyCount;

			internal AlertRequestHelper(Activity context, IMauiContext mauiContext)
			{
				Activity = context;
				MauiContext = mauiContext;
			}

			public Activity Activity { get; }

			public IMauiContext MauiContext { get; }

			// TODO: Remove this obsolete method in a future release.
			public partial void OnPageBusy(Page sender, bool enabled)
			{
				// Verify that the page making the request is part of this activity 
				if (!PageIsInThisContext(sender) && enabled)
				{
					return;
				}

				_busyCount = Math.Max(0, enabled ? _busyCount + 1 : _busyCount - 1);

				UpdateProgressBarVisibility(_busyCount > 0);
			}

			public partial void OnActionSheetRequested(Page sender, ActionSheetArguments arguments)
			{
				// Wait for handler to be ready before showing dialog
				if (WaitForHandlerIfNeeded(sender, () => OnActionSheetRequested(sender, arguments)))
				{
					return;
				}

				// Verify that the page making the request is part of this activity 
				if (!PageIsInThisContext(sender))
				{
					return;
				}

				var builder = new DialogBuilder(Activity);

				builder.SetTitle(arguments.Title);
				string[] items = arguments.Buttons.ToArray();
				builder.SetItems(items, (o, args) => arguments.Result.TrySetResult(items[args.Which]));

				if (arguments.Cancel != null)
					builder.SetPositiveButton(arguments.Cancel, (o, args) => arguments.Result.TrySetResult(arguments.Cancel));

				if (arguments.Destruction != null)
					builder.SetNegativeButton(arguments.Destruction, (o, args) => arguments.Result.TrySetResult(arguments.Destruction));

				var dialog = builder.Create();
				builder.Dispose();

				if (dialog == null)
					return;

				// To match current functionality of handler we set cancelable on outside
				// and return null
				if (dialog.Window != null)
				{
					if (arguments.FlowDirection == FlowDirection.MatchParent && sender is IView view)
						dialog.Window.DecorView.UpdateFlowDirection(view);
					else if (arguments.FlowDirection == FlowDirection.LeftToRight)
						dialog.Window.DecorView.LayoutDirection = LayoutDirection.Ltr;
					else if (arguments.FlowDirection == FlowDirection.RightToLeft)
						dialog.Window.DecorView.LayoutDirection = LayoutDirection.Rtl;
				}

				dialog.SetCanceledOnTouchOutside(true);
				dialog.SetCancelEvent((o, e) => arguments.SetResult(null));
				dialog.Show();

				var listView = dialog.GetListView();
				RegisterDialog(
					sender,
					dialog,
					listView,
					dialog.GetButton((int)DialogButtonType.Positive),
					dialog.GetButton((int)DialogButtonType.Negative));

				if (listView != null)
				{
					listView.TextDirection = GetTextDirection(sender, arguments.FlowDirection);
					LayoutDirection layoutDirection = GetLayoutDirection(sender, arguments.FlowDirection);

					if (dialog.GetButton((int)DialogButtonType.Negative)?.Parent is AView parentView)
					{
						if (arguments.Cancel != null)
							parentView.LayoutDirection = layoutDirection;
						if (arguments.Destruction != null)
							parentView.LayoutDirection = layoutDirection;
					}
				}
			}

			public partial void OnAlertRequested(Page sender, AlertArguments arguments)
			{
				// Wait for handler to be ready before showing dialog
				if (WaitForHandlerIfNeeded(sender, () => OnAlertRequested(sender, arguments)))
				{
					return;
				}

				// Verify that the page making the request is part of this activity 
				if (!PageIsInThisContext(sender))
				{
					return;
				}

				int messageID = 16908299;
				var alert = new DialogBuilder(Activity).Create();

				if (alert == null)
					return;

				if (alert.Window != null)
				{
					if (arguments.FlowDirection == FlowDirection.MatchParent && sender is IView view)
						alert.Window.DecorView.UpdateFlowDirection(view);
					else if (arguments.FlowDirection == FlowDirection.LeftToRight)
						alert.Window.DecorView.LayoutDirection = LayoutDirection.Ltr;
					else if (arguments.FlowDirection == FlowDirection.RightToLeft)
						alert.Window.DecorView.LayoutDirection = LayoutDirection.Rtl;
				}

				alert.SetTitle(arguments.Title);
				alert.SetMessage(arguments.Message);
				if (arguments.Accept != null)
					alert.SetButton((int)DialogButtonType.Positive, arguments.Accept, (o, args) => arguments.SetResult(true));
				alert.SetButton((int)DialogButtonType.Negative, arguments.Cancel, (o, args) => arguments.SetResult(false));
				alert.SetCancelEvent((o, args) => { arguments.SetResult(false); });
				alert.Show();
				RegisterDialog(
					sender,
					alert,
					alert.GetButton((int)DialogButtonType.Positive),
					alert.GetButton((int)DialogButtonType.Negative));

				TextView textView = (TextView)alert.findViewByID(messageID);
				textView.TextDirection = GetTextDirection(sender, arguments.FlowDirection);


				if (alert.GetButton((int)DialogButtonType.Negative).Parent is AView parentView)
					parentView.LayoutDirection = GetLayoutDirection(sender, arguments.FlowDirection);
			}

			LayoutDirection GetLayoutDirection(IView sender, FlowDirection flowDirection)
			{
				if (flowDirection == FlowDirection.LeftToRight)
					return LayoutDirection.Ltr;
				else if (flowDirection == FlowDirection.RightToLeft)
					return LayoutDirection.Rtl;
				else
				{
					if (sender is IVisualElementController visualElementController)
					{
						if (visualElementController.EffectiveFlowDirection.IsRightToLeft())
							return LayoutDirection.Rtl;
						else if (visualElementController.EffectiveFlowDirection.IsLeftToRight())
							return LayoutDirection.Ltr;
					}
				}

				return LayoutDirection.Ltr;
			}

			TextDirection GetTextDirection(IView sender, FlowDirection flowDirection)
			{
				if (flowDirection == FlowDirection.LeftToRight)
					return TextDirection.Ltr;
				else if (flowDirection == FlowDirection.RightToLeft)
					return TextDirection.Rtl;
				else
				{
					if (sender is IVisualElementController visualElementController)
					{
						if (visualElementController.EffectiveFlowDirection.IsRightToLeft())
							return TextDirection.Rtl;
						else if (visualElementController.EffectiveFlowDirection.IsLeftToRight())
							return TextDirection.Ltr;
					}
				}

				return TextDirection.Ltr;
			}

			public partial void OnPromptRequested(Page sender, PromptArguments arguments)
			{
				// Wait for handler to be ready before showing dialog
				if (WaitForHandlerIfNeeded(sender, () => OnPromptRequested(sender, arguments)))
				{
					return;
				}

				// Verify that the page making the request is part of this activity 
				if (!PageIsInThisContext(sender))
				{
					return;
				}

				var alertDialog = new DialogBuilder(Activity).Create();

				if (alertDialog == null)
					return;

				alertDialog.SetTitle(arguments.Title);
				alertDialog.SetMessage(arguments.Message);

				var frameLayout = new FrameLayout(Activity);
				var editText = new AppCompatEditText(Activity) { Hint = arguments.Placeholder, Text = arguments.InitialValue };
				var layoutParams = new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
				{
					LeftMargin = (int)(22 * Activity.Resources.DisplayMetrics.Density),
					RightMargin = (int)(22 * Activity.Resources.DisplayMetrics.Density)
				};

				editText.LayoutParameters = layoutParams;
				editText.InputType = arguments.Keyboard.ToInputType();
				if (arguments.Keyboard == Keyboard.Numeric)
					editText.KeyListener = LocalizedDigitsKeyListener.Create(editText.InputType);

				if (arguments.MaxLength > -1)
					editText.SetFilters(new IInputFilter[] { new InputFilterLengthFilter(arguments.MaxLength) });

				frameLayout.AddView(editText);
				alertDialog.SetView(frameLayout);

				alertDialog.SetButton((int)DialogButtonType.Positive, arguments.Accept, (o, args) => arguments.SetResult(editText.Text));
				alertDialog.SetButton((int)DialogButtonType.Negative, arguments.Cancel, (o, args) => arguments.SetResult(null));
				alertDialog.SetCancelEvent((o, args) => { arguments.SetResult(null); });

				editText.EditorAction += (o, args) =>
				{
					args.Handled = args.IsCompletedAction(ImeAction.Done);

					if (args.Handled)
					{
						alertDialog.GetButton((int)DialogButtonType.Positive).PerformClick();
					}
				};

				alertDialog.Window.SetSoftInputMode(SoftInput.StateVisible);
				alertDialog.Show();
				RegisterDialog(
					sender,
					alertDialog,
					editText,
					alertDialog.GetButton((int)DialogButtonType.Positive),
					alertDialog.GetButton((int)DialogButtonType.Negative));
				editText.RequestFocus();
			}

			static void RegisterDialog(
				Page sender,
				FlexibleAlertDialog dialog,
				params AView[] nativeElements)
			{
				var registrations = new NativeElementRegistrationSet();
				if (dialog.Window?.DecorView is AView dialogView)
				{
					registrations.Register(
						sender,
						dialogView,
						NativeElementRoles.Dialog,
						NativeElementDiscriminators.RealizedView);
				}

				foreach (var nativeElement in nativeElements)
				{
					if (nativeElement is null)
						continue;

					registrations.Register(
						sender,
						nativeElement,
						nativeElement is AButton
							? NativeElementRoles.DialogAction
							: NativeElementRoles.Dialog,
						NativeElementDiscriminators.RealizedView);
				}

				EventHandler dismissed = null;
				dismissed = (_, _) =>
				{
					dialog.RemoveDismissEvent(dismissed);
					registrations.Dispose();
				};
				dialog.SetDismissEvent(dismissed);
			}

			bool WaitForHandlerIfNeeded(IView sender, System.Action action)
			{
				if (sender.Handler is null && sender is VisualElement ve)
				{
					void OnHandlerReady(object s, EventArgs e)
					{
						ve.HandlerChanged -= OnHandlerReady;
						action();
					}

					ve.HandlerChanged += OnHandlerReady;
					return true;
				}
				return false;
			}

			void UpdateProgressBarVisibility(bool isBusy)
			{
				int progressLayoutId = 16908999;

				AView root = Activity?.Window?.DecorView?.RootView;

				if (root?.FindViewById(Activity.Resources.GetIdentifier("content", "id", "android")) is not ViewGroup content)
				{
					return;
				}

				if (isBusy)
				{
					var progressLayout = new FrameLayout(Activity.ApplicationContext)
					{
						Id = progressLayoutId,
						LayoutParameters = new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
					};

					var progressBar = new AProgressBar(Activity.ApplicationContext)
					{
						Indeterminate = true,
						LayoutParameters = new FrameLayout.LayoutParams(LayoutParams.WrapContent, LayoutParams.WrapContent)
						{
							Gravity = GravityFlags.Center
						}
					};

					progressLayout.AddView(progressBar);

					content.AddView(progressLayout);
				}
				else
				{
					var viewToRemove = content.FindViewById(progressLayoutId);
					content.RemoveView(viewToRemove);
				}
			}

			bool PageIsInThisContext(IView page)
			{
				if (page.Handler == null)
				{
					return false;
				}

				var platformView = page.ToPlatform();

				if (platformView.Context == null)
				{
					return false;
				}

				return platformView.Context.GetActivity()?.Equals(Activity) ?? false;
			}

			// This is a proxy dialog builder class to support both pre-appcompat and appcompat dialogs for Alert,
			// ActionSheet, Prompt, etc. 
			internal sealed class DialogBuilder
			{
				AppCompatAlertDialog.Builder _appcompatBuilder;
				AlertDialog.Builder _legacyBuilder;

				bool _useAppCompat;

				public DialogBuilder(Activity activity)
				{
					if (activity is AppCompatActivity)
					{
						if (RuntimeFeature.IsMaterial3Enabled)
						{
							_appcompatBuilder = new MaterialAlertDialogBuilder(MauiMaterialContextThemeWrapper.Create(activity));
						}
						else
						{
							_appcompatBuilder = new AppCompatAlertDialog.Builder(activity);
						}

						_useAppCompat = true;
					}
					else
					{
						_legacyBuilder = new AlertDialog.Builder(activity);
					}
				}

				public void SetTitle(string title)
				{
					if (_useAppCompat)
					{
						_appcompatBuilder?.SetTitle(title);
					}
					else
					{
						_legacyBuilder?.SetTitle(title);
					}
				}

				public void SetItems(string[] items, EventHandler<DialogClickEventArgs> handler)
				{
					if (_useAppCompat)
					{
						_appcompatBuilder?.SetItems(items, handler);
					}
					else
					{
						_legacyBuilder?.SetItems(items, handler);
					}
				}

				public void SetPositiveButton(string text, EventHandler<DialogClickEventArgs> handler)
				{
					if (_useAppCompat)
					{
						_appcompatBuilder?.SetPositiveButton(text, handler);
					}
					else
					{
						_legacyBuilder?.SetPositiveButton(text, handler);
					}
				}

				public void SetNegativeButton(string text, EventHandler<DialogClickEventArgs> handler)
				{
					if (_useAppCompat)
					{
						_appcompatBuilder?.SetNegativeButton(text, handler);
					}
					else
					{
						_legacyBuilder?.SetNegativeButton(text, handler);
					}
				}

				public FlexibleAlertDialog Create()
				{
					if (_useAppCompat && _appcompatBuilder != null)
					{
						return new FlexibleAlertDialog(_appcompatBuilder.Create());
					}

					if (_legacyBuilder != null)
						return new FlexibleAlertDialog(_legacyBuilder.Create());

					return null;
				}

				public void Dispose()
				{
					if (_useAppCompat)
					{
						_appcompatBuilder?.Dispose();
					}
					else
					{
						_legacyBuilder?.Dispose();
					}
				}
			}

			internal sealed class FlexibleAlertDialog
			{
				readonly AppCompatAlertDialog _appcompatAlertDialog;
				readonly AlertDialog _legacyAlertDialog;
				bool _useAppCompat;

				public FlexibleAlertDialog(AlertDialog alertDialog)
				{
					_legacyAlertDialog = alertDialog;
				}

				public FlexibleAlertDialog(AppCompatAlertDialog alertDialog)
				{
					_appcompatAlertDialog = alertDialog;
					_useAppCompat = true;
				}

				public void SetTitle(string title)
				{
					if (_useAppCompat)
					{
						_appcompatAlertDialog.SetTitle(title);
					}
					else
					{
						_legacyAlertDialog.SetTitle(title);
					}
				}

				public void SetMessage(string message)
				{
					if (_useAppCompat)
					{
						_appcompatAlertDialog.SetMessage(message);
					}
					else
					{
						_legacyAlertDialog.SetMessage(message);
					}
				}

				public void SetButton(int whichButton, string text, EventHandler<DialogClickEventArgs> handler)
				{
					if (_useAppCompat)
					{
						_appcompatAlertDialog.SetButton(whichButton, text, handler);
					}
					else
					{
						_legacyAlertDialog.SetButton(whichButton, text, handler);
					}
				}

				public AButton GetButton(int whichButton)
				{
					if (_useAppCompat)
					{
						return _appcompatAlertDialog.GetButton(whichButton);
					}
					else
					{
						return _legacyAlertDialog.GetButton(whichButton);
					}
				}

				public AView GetListView()
				{
					if (_useAppCompat)
					{
						return _appcompatAlertDialog.ListView;
					}
					else
					{
						return _legacyAlertDialog.ListView;
					}
				}

				public void SetCancelEvent(EventHandler cancel)
				{
					if (_useAppCompat)
					{
						_appcompatAlertDialog.CancelEvent += cancel;
					}
					else
					{
						_legacyAlertDialog.CancelEvent += cancel;
					}
				}

				public void SetDismissEvent(EventHandler dismissed)
				{
					if (_useAppCompat)
					{
						_appcompatAlertDialog.DismissEvent += dismissed;
					}
					else
					{
						_legacyAlertDialog.DismissEvent += dismissed;
					}
				}

				public void RemoveDismissEvent(EventHandler dismissed)
				{
					if (_useAppCompat)
					{
						_appcompatAlertDialog.DismissEvent -= dismissed;
					}
					else
					{
						_legacyAlertDialog.DismissEvent -= dismissed;
					}
				}

				public void SetCanceledOnTouchOutside(bool canceledOnTouchOutSide)
				{
					if (_useAppCompat)
					{
						_appcompatAlertDialog.SetCanceledOnTouchOutside(canceledOnTouchOutSide);
					}
					else
					{
						_legacyAlertDialog.SetCanceledOnTouchOutside(canceledOnTouchOutSide);
					}
				}

				public void SetView(AView view)
				{
					if (_useAppCompat)
					{
						_appcompatAlertDialog.SetView(view);
					}
					else
					{
						_legacyAlertDialog.SetView(view);
					}
				}

				public AView findViewByID(int id)
				{
					if (_useAppCompat)
					{
						return _appcompatAlertDialog.FindViewById(id);
					}
					else
					{
						return _legacyAlertDialog.FindViewById(id);
					}
				}

				public AWindow Window => _useAppCompat ? _appcompatAlertDialog?.Window : _legacyAlertDialog?.Window;

				public void Show()
				{
					Window.InheritSecureFlag(_useAppCompat ? _appcompatAlertDialog.Context : _legacyAlertDialog.Context);
					if (_useAppCompat)
					{
						_appcompatAlertDialog.Show();
					}
					else
					{
						_legacyAlertDialog.Show();
					}
				}
			}
		}
	}
}