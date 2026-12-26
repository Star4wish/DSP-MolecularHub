// H-H3：IcarusII 注入只用于开发自检/探针，Release 构建不带这段反射补丁。
#if DEBUG
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;

namespace DSPMolecularHub
{
	/// <summary>
	/// P6：把枢纽内部状态注入 IcarusII 的 game_get_entity 返回体。
	/// IcarusII 的 EntityTool 是 internal sealed class，编译期无法引用，故全部走反射：
	/// 反射拿到 private static BuildData，再闭合一个泛型 postfix（__result 的静态类型闭合成 JsonValue），
	/// 命中枢纽实体时 Set("molecularHub", 枢纽状态 JSON)。
	/// 硬要求：不装 IcarusII 时插件必须正常加载，只打一行跳过日志。
	/// </summary>
	internal static class IcarusInject
	{
		private const string HarmonyId = "org.xcm.dsp.molecularhub.icarus";
		private const string HarmonyIdFallback = "org.xcm.dsp.molecularhub.icarus.args";
		private const string EntityToolFullName = "IcarusII.Game.Tools.EntityTool";
		private const string JsonValueFullName = "IcarusII.Common.Json.JsonValue";
		private const string InjectFieldName = "molecularHub";

		private static bool installed;
		private static bool skipLogged;
		private static bool subscribed;
		private static int injectCount;
		private static int failureCount;

		private static Type jsonValueType;
		private static MethodInfo buildDataType;
		private static MethodInfo jsonParseMethod;
		private static MethodInfo jsonSetMethod;

		internal static bool Installed => installed;

		/// <summary>由 Plugin.Awake 末尾调用；任何异常都不允许外泄。</summary>
		public static void Install()
		{
			if (installed)
			{
				return;
			}
			try
			{
				if (TryInstall())
				{
					return;
				}
			}
			catch (Exception ex)
			{
				LogSkip("[icarus] 注入初始化异常（不影响插件运行）：" + ex.Message, true);
				return;
			}
			LogSkip("[icarus] 未安装 IcarusII，跳过注入（若其稍后加载会自动补装）", false);
			SubscribeAssemblyLoad();
		}

		private static void LogSkip(string message, bool warning)
		{
			if (skipLogged)
			{
				return;
			}
			skipLogged = true;
			if (warning)
			{
				Plugin.Log.LogWarning(message);
			}
			else
			{
				Plugin.Log.LogDebug(message);
			}
		}

		private static bool TryInstall()
		{
			Assembly assembly = FindIcarusAssembly();
			if (assembly == null)
			{
				return false;
			}
			Type toolType = assembly.GetType(EntityToolFullName, false);
			Type valueType = assembly.GetType(JsonValueFullName, false);
			if (toolType == null || valueType == null)
			{
				return false;
			}
			MethodInfo buildData = toolType.GetMethod("BuildData", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			if (buildData == null)
			{
				return false;
			}
			MethodInfo parse = valueType.GetMethod("Parse", BindingFlags.Public | BindingFlags.Static, null, new Type[1] { typeof(string) }, null);
			MethodInfo set = valueType.GetMethod("Set", BindingFlags.Public | BindingFlags.Instance, null, new Type[2] { typeof(string), valueType }, null);
			if (parse == null || set == null)
			{
				return false;
			}
			if (!TryPatch(assembly, buildData, valueType, true) && !TryPatch(assembly, buildData, valueType, false))
			{
				return false;
			}
			jsonValueType = valueType;
			buildDataType = buildData;
			jsonParseMethod = parse;
			jsonSetMethod = set;
			installed = true;
			Plugin.Log.LogDebug("[icarus] BuildData postfix 已安装（IcarusII " + assembly.GetName().Version + " → " + valueType.FullName + "）");
			return true;
		}

		/// <summary>优先按原方法参数名装（BuildDataPostfixNamed）；参数名对不上时退回 __args 版本。</summary>
		private static bool TryPatch(Assembly assembly, MethodInfo buildData, Type valueType, bool named)
		{
			try
			{
				string templateName = (named ? "BuildDataPostfixNamed" : "BuildDataPostfixArgs");
				MethodInfo template = typeof(IcarusInject).GetMethod(templateName, BindingFlags.Static | BindingFlags.NonPublic);
				if (template == null)
				{
					return false;
				}
				MethodInfo postfix = template.MakeGenericMethod(valueType);
				// H-H3：统一使用 Plugin.Harmony 主实例（IcarusInject.Install 在主 Harmony 创建之后调用）。
				Harmony harmony = Plugin.Harmony;
				if (harmony == null)
				{
					return false;
				}
				harmony.Patch(buildData, postfix: new HarmonyMethod(postfix));
				return true;
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[icarus] " + (named ? "按参数名" : "按 __args") + " 装 postfix 失败：" + ex.Message);
				return false;
			}
		}

		private static Assembly FindIcarusAssembly()
		{
			Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
			for (int i = 0; i < assemblies.Length; i++)
			{
				Assembly assembly = assemblies[i];
				if (assembly == null || assembly.IsDynamic)
				{
					continue;
				}
				string name;
				try
				{
					name = assembly.GetName().Name;
				}
				catch
				{
					continue;
				}
				if (name == null || name.IndexOf("IcarusII", StringComparison.OrdinalIgnoreCase) < 0)
				{
					continue;
				}
				try
				{
					if (assembly.GetType(EntityToolFullName, false) != null)
					{
						return assembly;
					}
				}
				catch
				{
				}
			}
			return null;
		}

		private static void SubscribeAssemblyLoad()
		{
			if (subscribed)
			{
				return;
			}
			subscribed = true;
			try
			{
				AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[icarus] 监听程序集加载失败：" + ex.Message);
			}
		}

		private static void OnAssemblyLoad(object sender, AssemblyLoadEventArgs args)
		{
			if (installed)
			{
				return;
			}
			try
			{
				Assembly assembly = ((args != null) ? args.LoadedAssembly : null);
				if (assembly == null || assembly.IsDynamic)
				{
					return;
				}
				string name = assembly.GetName().Name;
				if (name == null || name.IndexOf("IcarusII", StringComparison.OrdinalIgnoreCase) < 0)
				{
					return;
				}
				if (TryInstall())
				{
					skipLogged = true;
				}
			}
			catch (Exception ex)
			{
				if (failureCount < 3)
				{
					failureCount++;
					Plugin.Log.LogWarning("[icarus] 程序集加载回调里注入失败：" + ex.Message);
				}
			}
		}

		/// <summary>泛型 postfix（优先）：原方法参数名逐个注入，__result 闭合成 JsonValue。</summary>
		private static void BuildDataPostfixNamed<T>(T __result, PlanetData planet, int entityId, int expectProtoId, HashSet<string> fields)
		{
			Inject(__result, planet, entityId);
		}

		/// <summary>泛型 postfix（兜底）：参数名对不上时用 __args 取原始参数。</summary>
		private static void BuildDataPostfixArgs<T>(T __result, object[] __args)
		{
			if (__args == null || __args.Length < 2)
			{
				return;
			}
			Inject(__result, (__args[0] as PlanetData), Convert.ToInt32(__args[1]));
		}

		private static void Inject<T>(T __result, PlanetData planet, int entityId)
		{
			try
			{
				if ((object)__result == null || planet == null || entityId <= 0)
				{
					return;
				}
				PlanetFactory factory = planet.factory;
				if (factory == null)
				{
					return;
				}
				HubComponent hub = HubRegistry.FindByEntity(factory, entityId);
				if (hub == null)
				{
					return;
				}
				object payload = BuildHubPayload(hub);
				if (payload == null)
				{
					return;
				}
				jsonSetMethod.Invoke(__result, new object[2] { InjectFieldName, payload });
				injectCount++;
				if (injectCount <= 20)
				{
					Plugin.Log.LogDebug("[icarus] BuildData 注入：entity=" + entityId + " storageId=" + GetStorageId(factory, entityId) + " 第 " + injectCount + " 次");
				}
			}
			catch (Exception ex)
			{
				if (failureCount < 5)
				{
					failureCount++;
					Plugin.Log.LogWarning("[icarus] BuildData 注入失败（第 " + failureCount + " 次）：" + ex.Message);
				}
			}
		}

		/// <summary>复用 hub-debug.json 的枢纽条目序列化，再交给 JsonValue.Parse 变成返回体里的对象。</summary>
		private static object BuildHubPayload(HubComponent hub)
		{
			StringBuilder sb = new StringBuilder(4096);
			try
			{
				hub.AppendDebugJson(sb);
			}
			catch (Exception ex)
			{
				sb.Length = 0;
				sb.Append("{\"entityId\":").Append(hub.entityId).Append(",\"error\":\"").Append(HubDebug.Escape(ex.Message)).Append("\"}");
			}
			try
			{
				return jsonParseMethod.Invoke(null, new object[1] { sb.ToString() });
			}
			catch (Exception ex2)
			{
				if (failureCount < 5)
				{
					failureCount++;
					Plugin.Log.LogWarning("[icarus] molecularHub JSON 解析失败，改用最小字段：" + ex2.Message);
				}
			}
			try
			{
				return jsonParseMethod.Invoke(null, new object[1] { "{\"entityId\":" + hub.entityId + "}" });
			}
			catch
			{
				return null;
			}
		}

		private static int GetStorageId(PlanetFactory factory, int entityId)
		{
			try
			{
				if (factory != null && factory.entityPool != null && entityId > 0 && entityId < factory.entityPool.Length)
				{
					return factory.entityPool[entityId].storageId;
				}
			}
			catch
			{
			}
			return -1;
		}

		/// <summary>自检用：反射调用 EntityTool.BuildData(planet, entityId, 0, null)，取返回体 JSON 文本。
		/// 未安装 IcarusII 时返回 false（error="未安装 IcarusII"），绝不抛异常。</summary>
		internal static bool TryProbe(PlanetData planet, int entityId, out string json, out string error)
		{
			json = null;
			error = null;
			if (!installed || buildDataType == null)
			{
				error = "未安装 IcarusII";
				return false;
			}
			try
			{
				object result = buildDataType.Invoke(null, new object[4] { planet, entityId, 0, null });
				if (result == null)
				{
					error = "BuildData 返回 null";
					return false;
				}
				json = result.ToString();
				return true;
			}
			catch (Exception ex)
			{
				Exception inner = ((ex is TargetInvocationException && ex.InnerException != null) ? ex.InnerException : ex);
				error = inner.GetType().Name + ": " + inner.Message;
				return false;
			}
		}
	}
}
#endif
