using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using ElliLib.Log;

namespace GatherBuddy.Plugin;

internal static class EzIPC
{
	private static readonly List<Action> DisposalActions = new List<Action>();

	public static EzIPCDisposalToken[] Init(object instance, string prefix, SafeWrapper safeWrapper = SafeWrapper.None)
	{
		Type type = instance.GetType();
		InitType(instance, type, prefix, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		return Array.Empty<EzIPCDisposalToken>();
	}

	public static EzIPCDisposalToken[] Init(Type staticType, string prefix, SafeWrapper safeWrapper = SafeWrapper.None)
	{
		InitType(null, staticType, prefix, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		return Array.Empty<EzIPCDisposalToken>();
	}

	public static void Dispose()
	{
		foreach (Action disposalAction in DisposalActions)
		{
			try
			{
				disposalAction();
			}
			catch (Exception ex)
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(28, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Error during IPC disposal: ");
					builder.AppendFormatted(ex.Message);
					builder.AppendLiteral("\n");
					builder.AppendFormatted(ex.StackTrace);
				}
				log.Error(builder);
			}
		}
		DisposalActions.Clear();
	}

	private static void InitType(object? instance, Type type, string prefix, BindingFlags flags)
	{
		InitProviders(instance, type, prefix, flags);
		InitSubscribers(instance, type, prefix, flags);
		InitEvents(instance, type, prefix, flags);
	}

	private static void InitProviders(object? instance, Type type, string prefix, BindingFlags flags)
	{
		MethodInfo[] methods = type.GetMethods(flags);
		foreach (MethodInfo methodInfo in methods)
		{
			EzIPCAttribute customAttribute = methodInfo.GetCustomAttribute<EzIPCAttribute>();
			if (customAttribute == null)
			{
				continue;
			}
			string text = customAttribute.IPCName ?? methodInfo.Name;
			string text2 = (customAttribute.ApplyPrefix ? (prefix + "." + text) : text);
			try
			{
				ParameterInfo[] parameters = methodInfo.GetParameters();
				Type returnType = methodInfo.ReturnType;
				if (returnType == typeof(void))
				{
					RegisterActionProvider(text2, methodInfo, instance, parameters.Length);
				}
				else
				{
					RegisterFuncProvider(text2, methodInfo, instance, parameters, returnType);
				}
			}
			catch (Exception ex)
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(34, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Failed to register IPC provider ");
					builder.AppendFormatted(text2);
					builder.AppendLiteral(": ");
					builder.AppendFormatted(ex.Message);
				}
				log.Error(builder);
			}
		}
	}

	private static void InitSubscribers(object? instance, Type type, string prefix, BindingFlags flags)
	{
		FieldInfo[] fields = type.GetFields(flags);
		foreach (FieldInfo fieldInfo in fields)
		{
			EzIPCAttribute customAttribute = fieldInfo.GetCustomAttribute<EzIPCAttribute>();
			if (customAttribute == null)
			{
				continue;
			}
			string text = customAttribute.IPCName ?? fieldInfo.Name;
			string text2 = (customAttribute.ApplyPrefix ? (prefix + "." + text) : text);
			try
			{
				Type fieldType = fieldInfo.FieldType;
				if (fieldType.IsGenericType || !(fieldType != typeof(Action)))
				{
					object obj = CreateSubscriber(text2, fieldType);
					if (obj != null)
					{
						fieldInfo.SetValue(instance, obj);
					}
				}
			}
			catch (Exception ex)
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(38, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Failed to initialize IPC subscriber ");
					builder.AppendFormatted(text2);
					builder.AppendLiteral(": ");
					builder.AppendFormatted(ex.Message);
				}
				log.Error(builder);
			}
		}
	}

	private static void InitEvents(object? instance, Type type, string prefix, BindingFlags flags)
	{
		FieldInfo[] fields = type.GetFields(flags);
		foreach (FieldInfo fieldInfo in fields)
		{
			EzIPCEventAttribute customAttribute = fieldInfo.GetCustomAttribute<EzIPCEventAttribute>();
			if (customAttribute == null)
			{
				continue;
			}
			string text = customAttribute.IPCName ?? fieldInfo.Name;
			string text2 = (customAttribute.ApplyPrefix ? (prefix + "." + text) : text);
			bool isEnabled;
			try
			{
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(32, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Initializing IPC event ");
					builder.AppendFormatted(text2);
					builder.AppendLiteral(" (type: ");
					builder.AppendFormatted(fieldInfo.FieldType.Name);
					builder.AppendLiteral(")");
				}
				logger.Debug(builder);
				Type fieldType = fieldInfo.FieldType;
				object obj = CreateEventProvider(text2, fieldType);
				if (obj != null)
				{
					fieldInfo.SetValue(instance, obj);
					log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(35, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("Successfully initialized IPC event ");
						builder2.AppendFormatted(text2);
					}
					logger2.Debug(builder2);
				}
				else
				{
					log = GatherBuddy.Log;
					Logger logger3 = log;
					Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(72, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder3.AppendLiteral("Failed to create event provider for ");
						builder3.AppendFormatted(text2);
						builder3.AppendLiteral(" - CreateEventProvider returned null");
					}
					logger3.Error(builder3);
				}
			}
			catch (Exception ex)
			{
				Logger log = GatherBuddy.Log;
				Logger logger4 = log;
				Logger.ErrorInterpolatedStringHandler builder4 = new Logger.ErrorInterpolatedStringHandler(34, 3, log, out isEnabled);
				if (isEnabled)
				{
					builder4.AppendLiteral("Failed to initialize IPC event ");
					builder4.AppendFormatted(text2);
					builder4.AppendLiteral(": ");
					builder4.AppendFormatted(ex.Message);
					builder4.AppendLiteral("\n");
					builder4.AppendFormatted(ex.StackTrace);
				}
				logger4.Error(builder4);
			}
		}
	}

	private static void RegisterActionProvider(string name, MethodInfo method, object? instance, int paramCount)
	{
		switch (paramCount)
		{
		case 0:
		{
			ICallGateProvider<object> provider2 = Dalamud.PluginInterface.GetIpcProvider<object>(name);
			Action action = (Action)Delegate.CreateDelegate(typeof(Action), instance, method);
			provider2.RegisterAction(action);
			DisposalActions.Add(delegate
			{
				ICallGateProvider<object> obj2 = provider2;
				if (obj2 != null)
				{
					((ICallGateProvider)obj2).UnregisterAction();
				}
			});
			break;
		}
		case 1:
		{
			Type parameterType = method.GetParameters()[0].ParameterType;
			Type type = typeof(ICallGateProvider<, >).MakeGenericType(parameterType, typeof(object));
			MethodInfo methodInfo = typeof(IDalamudPluginInterface).GetMethods().First((MethodInfo m) => m.Name == "GetIpcProvider" && m.GetGenericArguments().Length == 2).MakeGenericMethod(parameterType, typeof(object));
			object provider = methodInfo.Invoke(Dalamud.PluginInterface, new object[1] { name });
			Delegate obj = Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(parameterType), instance, method);
			type.GetMethod("RegisterAction").Invoke(provider, new object[1] { obj });
			DisposalActions.Add(delegate
			{
				object obj2 = provider;
				ICallGateProvider val = (ICallGateProvider)((obj2 is ICallGateProvider) ? obj2 : null);
				if (val != null)
				{
					val.UnregisterAction();
				}
			});
			break;
		}
		}
	}

	private static void RegisterFuncProvider(string name, MethodInfo method, object? instance, ParameterInfo[] parameters, Type returnType)
	{
		Type[] array = parameters.Select((ParameterInfo p) => p.ParameterType).ToArray();
		Type[] allTypes = array.Concat(new Type[1] { returnType }).ToArray();
		Type type;
		Type type2;
		if (array.Length == 0)
		{
			type = typeof(ICallGateProvider<>).MakeGenericType(returnType);
			type2 = typeof(Func<>).MakeGenericType(returnType);
		}
		else
		{
			if (array.Length != 1)
			{
				return;
			}
			type = typeof(ICallGateProvider<, >).MakeGenericType(allTypes);
			type2 = typeof(Func<, >).MakeGenericType(allTypes);
		}
		MethodInfo methodInfo = typeof(IDalamudPluginInterface).GetMethods().First((MethodInfo m) => m.Name == "GetIpcProvider" && m.GetGenericArguments().Length == allTypes.Length).MakeGenericMethod(allTypes);
		object provider = methodInfo.Invoke(Dalamud.PluginInterface, new object[1] { name });
		Delegate obj = Delegate.CreateDelegate(type2, instance, method);
		type.GetMethod("RegisterFunc").Invoke(provider, new object[1] { obj });
		DisposalActions.Add(delegate
		{
			object obj2 = provider;
			ICallGateProvider val = (ICallGateProvider)((obj2 is ICallGateProvider) ? obj2 : null);
			if (val != null)
			{
				val.UnregisterFunc();
			}
		});
	}

	private static object? CreateSubscriber(string name, Type delegateType)
	{
		if (delegateType == typeof(Action))
		{
			ICallGateSubscriber<object> provider = Dalamud.PluginInterface.GetIpcSubscriber<object>(name);
			return (Action)delegate
			{
				provider.InvokeAction();
			};
		}
		if (!delegateType.IsGenericType)
		{
			return null;
		}
		Type genericTypeDefinition = delegateType.GetGenericTypeDefinition();
		Type[] genericArguments = delegateType.GetGenericArguments();
		if (genericTypeDefinition == typeof(Action<>))
		{
			Type type = genericArguments[0];
			Type type2 = typeof(ICallGateSubscriber<, >).MakeGenericType(type, typeof(object));
			object firstArgument = typeof(IDalamudPluginInterface).GetMethods().First((MethodInfo m) => m.Name == "GetIpcSubscriber" && m.GetGenericArguments().Length == 2).MakeGenericMethod(type, typeof(object))
				.Invoke(Dalamud.PluginInterface, new object[1] { name });
			MethodInfo method = type2.GetMethod("InvokeAction");
			return Delegate.CreateDelegate(delegateType, firstArgument, method);
		}
		if (genericTypeDefinition == typeof(Action<, >))
		{
			Type[] types = genericArguments.Concat(new Type[1] { typeof(object) }).ToArray();
			Type type3 = typeof(ICallGateSubscriber<, , >).MakeGenericType(types);
			object firstArgument2 = typeof(IDalamudPluginInterface).GetMethods().First((MethodInfo m) => m.Name == "GetIpcSubscriber" && m.GetGenericArguments().Length == types.Length).MakeGenericMethod(types)
				.Invoke(Dalamud.PluginInterface, new object[1] { name });
			MethodInfo method2 = type3.GetMethod("InvokeAction");
			return Delegate.CreateDelegate(delegateType, firstArgument2, method2);
		}
		if (genericTypeDefinition == typeof(Func<>))
		{
			Type type4 = genericArguments[0];
			Type type5 = typeof(ICallGateSubscriber<>).MakeGenericType(type4);
			object firstArgument3 = typeof(IDalamudPluginInterface).GetMethods().First((MethodInfo m) => m.Name == "GetIpcSubscriber" && m.GetGenericArguments().Length == 1).MakeGenericMethod(type4)
				.Invoke(Dalamud.PluginInterface, new object[1] { name });
			MethodInfo method3 = type5.GetMethod("InvokeFunc");
			return Delegate.CreateDelegate(delegateType, firstArgument3, method3);
		}
		if (genericTypeDefinition == typeof(Func<, >))
		{
			Type type6 = genericArguments[0];
			Type type7 = genericArguments[1];
			Type type8 = typeof(ICallGateSubscriber<, >).MakeGenericType(type6, type7);
			object firstArgument4 = typeof(IDalamudPluginInterface).GetMethods().First((MethodInfo m) => m.Name == "GetIpcSubscriber" && m.GetGenericArguments().Length == 2).MakeGenericMethod(type6, type7)
				.Invoke(Dalamud.PluginInterface, new object[1] { name });
			MethodInfo method4 = type8.GetMethod("InvokeFunc");
			return Delegate.CreateDelegate(delegateType, firstArgument4, method4);
		}
		if (genericTypeDefinition == typeof(Func<, , >))
		{
			Type type9 = genericArguments[0];
			Type type10 = genericArguments[1];
			Type type11 = genericArguments[2];
			Type type12 = typeof(ICallGateSubscriber<, , >).MakeGenericType(type9, type10, type11);
			object firstArgument5 = typeof(IDalamudPluginInterface).GetMethods().First((MethodInfo m) => m.Name == "GetIpcSubscriber" && m.GetGenericArguments().Length == 3).MakeGenericMethod(type9, type10, type11)
				.Invoke(Dalamud.PluginInterface, new object[1] { name });
			MethodInfo method5 = type12.GetMethod("InvokeFunc");
			return Delegate.CreateDelegate(delegateType, firstArgument5, method5);
		}
		if (genericTypeDefinition == typeof(Func<, , , >))
		{
			Type type13 = genericArguments[0];
			Type type14 = genericArguments[1];
			Type type15 = genericArguments[2];
			Type type16 = genericArguments[3];
			Type type17 = typeof(ICallGateSubscriber<, , , >).MakeGenericType(type13, type14, type15, type16);
			object firstArgument6 = typeof(IDalamudPluginInterface).GetMethods().First((MethodInfo m) => m.Name == "GetIpcSubscriber" && m.GetGenericArguments().Length == 4).MakeGenericMethod(type13, type14, type15, type16)
				.Invoke(Dalamud.PluginInterface, new object[1] { name });
			MethodInfo method6 = type17.GetMethod("InvokeFunc");
			return Delegate.CreateDelegate(delegateType, firstArgument6, method6);
		}
		if (genericTypeDefinition == typeof(Func<, , , , >))
		{
			Type type18 = genericArguments[0];
			Type type19 = genericArguments[1];
			Type type20 = genericArguments[2];
			Type type21 = genericArguments[3];
			Type type22 = genericArguments[4];
			Type type23 = typeof(ICallGateSubscriber<, , , , >).MakeGenericType(type18, type19, type20, type21, type22);
			object firstArgument7 = typeof(IDalamudPluginInterface).GetMethods().First((MethodInfo m) => m.Name == "GetIpcSubscriber" && m.GetGenericArguments().Length == 5).MakeGenericMethod(type18, type19, type20, type21, type22)
				.Invoke(Dalamud.PluginInterface, new object[1] { name });
			MethodInfo method7 = type23.GetMethod("InvokeFunc");
			return Delegate.CreateDelegate(delegateType, firstArgument7, method7);
		}
		return null;
	}

	private static object? CreateEventProvider(string name, Type delegateType)
	{
		if (delegateType == typeof(Action))
		{
			ICallGateProvider<object> provider = Dalamud.PluginInterface.GetIpcProvider<object>(name);
			return (Action)delegate
			{
				provider.SendMessage();
			};
		}
		if (!delegateType.IsGenericType)
		{
			return null;
		}
		Type genericTypeDefinition = delegateType.GetGenericTypeDefinition();
		Type[] genericArguments = delegateType.GetGenericArguments();
		if (genericTypeDefinition == typeof(Action<>))
		{
			Type type = genericArguments[0];
			Type type2 = typeof(ICallGateProvider<, >).MakeGenericType(type, typeof(object));
			object firstArgument = typeof(IDalamudPluginInterface).GetMethods().First((MethodInfo m) => m.Name == "GetIpcProvider" && m.GetGenericArguments().Length == 2).MakeGenericMethod(type, typeof(object))
				.Invoke(Dalamud.PluginInterface, new object[1] { name });
			MethodInfo method = type2.GetMethod("SendMessage");
			return Delegate.CreateDelegate(delegateType, firstArgument, method);
		}
		return null;
	}
}
