using System.Windows.Input;
using Microsoft.Maui.Controls;

namespace Benchmarks.Droid;

public partial class TaskItemView : Border
{
	public static readonly BindableProperty TaskCompletedCommandProperty =
		BindableProperty.Create(nameof(TaskCompletedCommand), typeof(ICommand), typeof(TaskItemView));

	public TaskItemView() => InitializeComponent();

	public ICommand? TaskCompletedCommand
	{
		get => (ICommand?)GetValue(TaskCompletedCommandProperty);
		set => SetValue(TaskCompletedCommandProperty, value);
	}

	void CheckBox_CheckedChanged(object? sender, CheckedChangedEventArgs e)
	{
		if ((sender as CheckBox)?.BindingContext is not CreateTask task || task.IsCompleted == e.Value)
			return;

		task.IsCompleted = e.Value;
		TaskCompletedCommand?.Execute(task);
	}
}
