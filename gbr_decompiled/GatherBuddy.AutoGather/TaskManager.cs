using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Services;
using ElliLib.Log;

namespace GatherBuddy.AutoGather;

public class TaskManager : IDisposable
{
	private record TaskItem(Func<bool?> Action, int TimeLimitMS, bool AbortOnTimeout, string? Name);

	private readonly IFramework _framework;

	private readonly Dictionary<string, long> _throttlers = new Dictionary<string, long>();

	private readonly List<TaskItem> _tasks = new List<TaskItem>();

	private readonly List<TaskItem> _immediateTasks = new List<TaskItem>();

	private TaskItem? _currentTask;

	private long _abortAt;

	public int MaxTasks { get; private set; }

	public int TimeLimitMS { get; set; } = 10000;

	public bool AbortOnTimeout { get; set; }

	public bool TimeoutSilently { get; set; }

	public bool ShowDebug { get; set; } = true;

	public string? CurrentTaskName => _currentTask?.Name;

	public List<string> TaskStack => _immediateTasks.Select((TaskItem x) => x.Name).Union(_tasks.Select((TaskItem x) => x.Name)).ToList();

	public int NumQueuedTasks => _tasks.Count + _immediateTasks.Count + ((!(_currentTask == null)) ? 1 : 0);

	public bool IsBusy
	{
		get
		{
			if (!(_currentTask != null) && _tasks.Count <= 0)
			{
				return _immediateTasks.Count > 0;
			}
			return true;
		}
	}

	public TaskManager(IFramework framework)
	{
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Expected O, but got Unknown
		_framework = framework;
		_framework.Update += new OnUpdateDelegate(Tick);
	}

	public void Dispose()
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Expected O, but got Unknown
		_framework.Update -= new OnUpdateDelegate(Tick);
		Abort();
	}

	public void Abort()
	{
		_tasks.Clear();
		_immediateTasks.Clear();
		_currentTask = null;
		MaxTasks = 0;
		_throttlers.Clear();
	}

	public void SetStepMode(bool enabled)
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Expected O, but got Unknown
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Expected O, but got Unknown
		_framework.Update -= new OnUpdateDelegate(Tick);
		if (!enabled)
		{
			_framework.Update += new OnUpdateDelegate(Tick);
		}
	}

	public void Step()
	{
		Tick(null);
	}

	public void Enqueue(Func<bool?> task, string? name = null)
	{
		_tasks.Add(new TaskItem(task, TimeLimitMS, AbortOnTimeout, name));
		MaxTasks++;
	}

	public void Enqueue(Func<bool?> task, int timeLimitMs, string? name = null)
	{
		_tasks.Add(new TaskItem(task, timeLimitMs, AbortOnTimeout, name));
		MaxTasks++;
	}

	public void Enqueue(Func<bool?> task, bool abortOnTimeout, string? name = null)
	{
		_tasks.Add(new TaskItem(task, TimeLimitMS, abortOnTimeout, name));
		MaxTasks++;
	}

	public void Enqueue(Func<bool?> task, int timeLimitMs, bool abortOnTimeout, string? name = null)
	{
		_tasks.Add(new TaskItem(task, timeLimitMs, abortOnTimeout, name));
		MaxTasks++;
	}

	public void Enqueue(Action task, string? name = null)
	{
		_tasks.Add(new TaskItem(delegate
		{
			task();
			return true;
		}, TimeLimitMS, AbortOnTimeout, name));
		MaxTasks++;
	}

	public void Enqueue(Action task, int timeLimitMs, string? name = null)
	{
		_tasks.Add(new TaskItem(delegate
		{
			task();
			return true;
		}, timeLimitMs, AbortOnTimeout, name));
		MaxTasks++;
	}

	public void Enqueue(Action task, bool abortOnTimeout, string? name = null)
	{
		_tasks.Add(new TaskItem(delegate
		{
			task();
			return true;
		}, TimeLimitMS, abortOnTimeout, name));
		MaxTasks++;
	}

	public void Enqueue(Action task, int timeLimitMs, bool abortOnTimeout, string? name = null)
	{
		_tasks.Add(new TaskItem(delegate
		{
			task();
			return true;
		}, timeLimitMs, abortOnTimeout, name));
		MaxTasks++;
	}

	public void EnqueueImmediate(Func<bool?> task, string? name = null)
	{
		_immediateTasks.Add(new TaskItem(task, TimeLimitMS, AbortOnTimeout, name));
		MaxTasks++;
	}

	public void EnqueueImmediate(Func<bool?> task, int timeLimitMs, string? name = null)
	{
		_immediateTasks.Add(new TaskItem(task, timeLimitMs, AbortOnTimeout, name));
		MaxTasks++;
	}

	public void EnqueueImmediate(Func<bool?> task, bool abortOnTimeout, string? name = null)
	{
		_immediateTasks.Add(new TaskItem(task, TimeLimitMS, abortOnTimeout, name));
		MaxTasks++;
	}

	public void EnqueueImmediate(Func<bool?> task, int timeLimitMs, bool abortOnTimeout, string? name = null)
	{
		_immediateTasks.Add(new TaskItem(task, timeLimitMs, abortOnTimeout, name));
		MaxTasks++;
	}

	public void EnqueueImmediate(Action task, string? name = null)
	{
		_immediateTasks.Add(new TaskItem(delegate
		{
			task();
			return true;
		}, TimeLimitMS, AbortOnTimeout, name));
		MaxTasks++;
	}

	public void EnqueueImmediate(Action task, int timeLimitMs, string? name = null)
	{
		_immediateTasks.Add(new TaskItem(delegate
		{
			task();
			return true;
		}, timeLimitMs, AbortOnTimeout, name));
		MaxTasks++;
	}

	public void EnqueueImmediate(Action task, bool abortOnTimeout, string? name = null)
	{
		_immediateTasks.Add(new TaskItem(delegate
		{
			task();
			return true;
		}, TimeLimitMS, abortOnTimeout, name));
		MaxTasks++;
	}

	public void EnqueueImmediate(Action task, int timeLimitMs, bool abortOnTimeout, string? name = null)
	{
		_immediateTasks.Add(new TaskItem(delegate
		{
			task();
			return true;
		}, timeLimitMs, abortOnTimeout, name));
		MaxTasks++;
	}

	public void Insert(Func<bool?> task, string? name = null)
	{
		_tasks.Insert(0, new TaskItem(task, TimeLimitMS, AbortOnTimeout, name));
		MaxTasks++;
	}

	public void Insert(Func<bool?> task, int timeLimitMs, string? name = null)
	{
		_tasks.Insert(0, new TaskItem(task, timeLimitMs, AbortOnTimeout, name));
		MaxTasks++;
	}

	public void Insert(Func<bool?> task, bool abortOnTimeout, string? name = null)
	{
		_tasks.Insert(0, new TaskItem(task, TimeLimitMS, abortOnTimeout, name));
		MaxTasks++;
	}

	public void Insert(Func<bool?> task, int timeLimitMs, bool abortOnTimeout, string? name = null)
	{
		_tasks.Insert(0, new TaskItem(task, timeLimitMs, abortOnTimeout, name));
		MaxTasks++;
	}

	public void Insert(Action task, string? name = null)
	{
		_tasks.Insert(0, new TaskItem(delegate
		{
			task();
			return true;
		}, TimeLimitMS, AbortOnTimeout, name));
		MaxTasks++;
	}

	public void Insert(Action task, int timeLimitMs, string? name = null)
	{
		_tasks.Insert(0, new TaskItem(delegate
		{
			task();
			return true;
		}, timeLimitMs, AbortOnTimeout, name));
		MaxTasks++;
	}

	public void Insert(Action task, bool abortOnTimeout, string? name = null)
	{
		_tasks.Insert(0, new TaskItem(delegate
		{
			task();
			return true;
		}, TimeLimitMS, abortOnTimeout, name));
		MaxTasks++;
	}

	public void Insert(Action task, int timeLimitMs, bool abortOnTimeout, string? name = null)
	{
		_tasks.Insert(0, new TaskItem(delegate
		{
			task();
			return true;
		}, timeLimitMs, abortOnTimeout, name));
		MaxTasks++;
	}

	public void DelayNext(int delayMS)
	{
		DelayNext("GatherBuddyGenericDelay", delayMS);
	}

	public void DelayNext(string uniqueName, int delayMS)
	{
		Enqueue(() => Throttle(uniqueName, delayMS), $"Throttle({uniqueName}, {delayMS})");
		Enqueue(() => CheckThrottle(uniqueName), "CheckThrottle(" + uniqueName + ")");
		MaxTasks += 2;
	}

	public void DelayNextImmediate(int delayMS)
	{
		DelayNextImmediate("GatherBuddyGenericDelay", delayMS);
	}

	public void DelayNextImmediate(string uniqueName, int delayMS)
	{
		EnqueueImmediate(() => Throttle(uniqueName, delayMS), $"Throttle({uniqueName}, {delayMS})");
		EnqueueImmediate(() => CheckThrottle(uniqueName), "CheckThrottle(" + uniqueName + ")");
		MaxTasks += 2;
	}

	public void InsertDelayNext(int delayMS)
	{
		InsertDelayNext("GatherBuddyGenericDelay", delayMS);
	}

	public void InsertDelayNext(string uniqueName, int delayMS)
	{
		Insert(() => CheckThrottle(uniqueName), "CheckThrottle(" + uniqueName + ")");
		Insert(() => Throttle(uniqueName, delayMS), $"Throttle({uniqueName}, {delayMS})");
		MaxTasks += 2;
	}

	private bool Throttle(string name, int delayMS)
	{
		_throttlers[name] = Environment.TickCount64 + delayMS;
		return true;
	}

	private bool CheckThrottle(string name)
	{
		if (!_throttlers.TryGetValue(name, out var value))
		{
			return true;
		}
		if (Environment.TickCount64 >= value)
		{
			_throttlers.Remove(name);
			return true;
		}
		return false;
	}

	private void Tick(IFramework _)
	{
		bool isEnabled;
		if (_currentTask == null)
		{
			if (_immediateTasks.Count > 0)
			{
				_currentTask = _immediateTasks[0];
				_immediateTasks.RemoveAt(0);
				if (ShowDebug)
				{
					Logger log = GatherBuddy.Log;
					Logger logger = log;
					Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(39, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder.AppendLiteral("[TaskManager] Starting immediate task: ");
						builder.AppendFormatted(_currentTask.Name ?? "unnamed");
					}
					logger.Debug(builder);
				}
				_abortAt = Environment.TickCount64 + _currentTask.TimeLimitMS;
			}
			else if (_tasks.Count > 0)
			{
				_currentTask = _tasks[0];
				_tasks.RemoveAt(0);
				if (ShowDebug)
				{
					Logger log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(29, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("[TaskManager] Starting task: ");
						builder2.AppendFormatted(_currentTask.Name ?? "unnamed");
					}
					logger2.Debug(builder2);
				}
				_abortAt = Environment.TickCount64 + _currentTask.TimeLimitMS;
			}
			else
			{
				MaxTasks = 0;
			}
			return;
		}
		try
		{
			bool? flag = _currentTask.Action();
			Logger log;
			if (flag == true)
			{
				if (ShowDebug)
				{
					log = GatherBuddy.Log;
					Logger logger3 = log;
					Logger.DebugInterpolatedStringHandler builder3 = new Logger.DebugInterpolatedStringHandler(30, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder3.AppendLiteral("[TaskManager] Task completed: ");
						builder3.AppendFormatted(_currentTask.Name ?? "unnamed");
					}
					logger3.Debug(builder3);
				}
				_currentTask = null;
				return;
			}
			bool? flag2 = flag;
			isEnabled = false;
			if (flag2 == isEnabled)
			{
				if (Environment.TickCount64 <= _abortAt)
				{
					return;
				}
				if (_currentTask.AbortOnTimeout)
				{
					string text = $"[TaskManager] Clearing {_tasks.Count} remaining tasks due to timeout";
					if (TimeoutSilently)
					{
						GatherBuddy.Log.Verbose(text);
					}
					else
					{
						GatherBuddy.Log.Warning(text);
					}
					_tasks.Clear();
					_immediateTasks.Clear();
				}
				throw new TimeoutException("Task '" + (_currentTask.Name ?? "unnamed") + "' took too long to execute");
			}
			log = GatherBuddy.Log;
			Logger logger4 = log;
			Logger.WarningInterpolatedStringHandler builder4 = new Logger.WarningInterpolatedStringHandler(46, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder4.AppendLiteral("[TaskManager] Aborting - task '");
				builder4.AppendFormatted(_currentTask.Name ?? "unnamed");
				builder4.AppendLiteral("' returned null");
			}
			logger4.Warning(builder4);
			Abort();
		}
		catch (TimeoutException ex)
		{
			if (TimeoutSilently)
			{
				Logger log = GatherBuddy.Log;
				Logger logger5 = log;
				Logger.VerboseInterpolatedStringHandler builder5 = new Logger.VerboseInterpolatedStringHandler(14, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder5.AppendLiteral("[TaskManager] ");
					builder5.AppendFormatted(ex.Message);
				}
				logger5.Verbose(builder5);
			}
			else
			{
				Logger log = GatherBuddy.Log;
				Logger logger6 = log;
				Logger.WarningInterpolatedStringHandler builder6 = new Logger.WarningInterpolatedStringHandler(14, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder6.AppendLiteral("[TaskManager] ");
					builder6.AppendFormatted(ex.Message);
				}
				logger6.Warning(builder6);
			}
			_currentTask = null;
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			Logger logger7 = log;
			Logger.ErrorInterpolatedStringHandler builder7 = new Logger.ErrorInterpolatedStringHandler(36, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder7.AppendLiteral("[TaskManager] Exception in task '");
				builder7.AppendFormatted(_currentTask?.Name ?? "unnamed");
				builder7.AppendLiteral("': ");
				builder7.AppendFormatted(t);
			}
			logger7.Error(builder7);
			_currentTask = null;
		}
	}
}
