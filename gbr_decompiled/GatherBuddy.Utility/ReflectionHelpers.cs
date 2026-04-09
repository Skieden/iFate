using System;
using System.Collections;
using System.Reflection;
using Dalamud.Plugin;
using ElliLib.Log;

namespace GatherBuddy.Utility;

public static class ReflectionHelpers
{
	private const BindingFlags AllFlags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

	public static object? GetFoP(this object obj, string name)
	{
		Type type = obj.GetType();
		while (type != null)
		{
			FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
			if (field != null)
			{
				return field.GetValue(obj);
			}
			PropertyInfo property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
			if (property != null)
			{
				return property.GetValue(obj);
			}
			type = type.BaseType;
		}
		return null;
	}

	public static T? GetFoP<T>(this object obj, string name)
	{
		return (T)obj.GetFoP(name);
	}

	public static bool TryGetDalamudPlugin(string internalName, out IDalamudPlugin? instance)
	{
		//IL_00e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e9: Expected O, but got Unknown
		try
		{
			object pluginManager = GetPluginManager();
			if (pluginManager == null)
			{
				instance = null;
				return false;
			}
			IList list = (IList)(pluginManager.GetType().GetProperty("InstalledPlugins")?.GetValue(pluginManager));
			if (list == null)
			{
				instance = null;
				return false;
			}
			foreach (object item in list)
			{
				if ((string)item.GetType().GetProperty("InternalName")?.GetValue(item) == internalName)
				{
					Type type = ((item.GetType().Name == "LocalDevPlugin") ? item.GetType().BaseType : item.GetType());
					if (type == null)
					{
						instance = null;
						return false;
					}
					IDalamudPlugin val = (IDalamudPlugin)(type.GetField("instance", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(item));
					if (val != null)
					{
						instance = val;
						return true;
					}
				}
			}
			instance = null;
			return false;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(23, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Failed to get plugin ");
				builder.AppendFormatted(internalName);
				builder.AppendLiteral(": ");
				builder.AppendFormatted(ex.Message);
			}
			log.Debug(builder);
			instance = null;
			return false;
		}
	}

	private static object? GetPluginManager()
	{
		try
		{
			Assembly assembly = ((object)Dalamud.PluginInterface).GetType().Assembly;
			Type type = assembly.GetType("Dalamud.Service`1", throwOnError: true);
			Type type2 = assembly.GetType("Dalamud.Plugin.Internal.PluginManager", throwOnError: true);
			if (type == null || type2 == null)
			{
				return null;
			}
			return type.MakeGenericType(type2).GetMethod("Get")?.Invoke(null, BindingFlags.Default, null, Array.Empty<object>(), null);
		}
		catch
		{
			return null;
		}
	}
}
