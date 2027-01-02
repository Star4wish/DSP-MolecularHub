using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using DSPCore;

namespace DSPMolecularHub
{
	/// <summary>
	/// DSPCore 双版本兼容层：同时适配 R2 版（AssemblyVersion 0.0.0.0）与 0.3.0+（AssemblyVersion 0.3.0.0）。
	/// 通过 Lazy 缓存的反射绑定选择当前加载 DSPCore 的 CreateRecipe 重载，避免编译期绑定到单一版本签名。
	/// </summary>
	internal static class DspCoreCompat
	{
		/// <summary>解析后的配方创建绑定：新版 5 参数重载或 R2 版 4 参数重载，二选一。</summary>
		private sealed class RecipeBinding
		{
			internal RecipeBinding(MethodInfo createRecipe, MethodInfo convertRecipeType)
			{
				CreateRecipeMethod = createRecipe;
				RecipeTypeConverter = convertRecipeType;
			}

			/// <summary>新版 DSPCore 的 5 参数 CreateRecipe；R2 分支为 null。</summary>
			internal MethodInfo CreateRecipeMethod { get; }

			/// <summary>新版 DSPCore.RecipeType 的 public static op_Implicit(ERecipeType)；R2 分支为 null。</summary>
			internal MethodInfo RecipeTypeConverter { get; }
		}

		private const string NewerRecipeTypeFullName = "DSPCore.RecipeType";

		// ExecutionAndPublication：多线程首次调用只解析一次，解析失败同样被缓存并原样抛出。
		private static readonly Lazy<RecipeBinding> RecipeBindingLazy = new Lazy<RecipeBinding>(
			ResolveRecipeBinding,
			LazyThreadSafetyMode.ExecutionAndPublication);

		/// <summary>
		/// 跨 DSPCore 版本创建配方构建器：新版走 5 参数 CreateRecipe（显式传入 RecipeType 与秒数），
		/// R2 版走 4 参数 CreateRecipe（参数顺序为 id、inputs、outputs、recipeType）并补写 TimeSpend。
		/// </summary>
		internal static RecipeProtoBuilder CreateRecipe(
			ProtoPhaseContext ctx,
			ProtoStableId id,
			ERecipeType recipeType,
			double seconds,
			ItemAmount[] inputs,
			ItemAmount[] outputs)
		{
			if (ctx == null)
			{
				throw new ArgumentNullException(nameof(ctx));
			}

			RecipeBinding binding = RecipeBindingLazy.Value;
			try
			{
				if (binding.RecipeTypeConverter != null)
				{
					// MethodInfo.Invoke 不会套用 C# 隐式转换：先调用 DSPCore.RecipeType.op_Implicit(ERecipeType)。
					object convertedType = binding.RecipeTypeConverter.Invoke(null, new object[] { recipeType });
					return (RecipeProtoBuilder)binding.CreateRecipeMethod.Invoke(
						ctx,
						new object[] { id, convertedType, seconds, inputs, outputs });
				}

				// R2 版 4 参数重载不接受秒数：建好构建器后显式写入配方耗时（ticks = 秒 × 60，至少 1 tick）。
				RecipeProtoBuilder builder = (RecipeProtoBuilder)binding.CreateRecipeMethod.Invoke(
					ctx,
					new object[] { id, inputs, outputs, recipeType });
				return builder.TimeSpend(Math.Max(1, (int)Math.Round(seconds * 60.0)));
			}
			catch (TargetInvocationException ex) when (ex.InnerException != null)
			{
				// 解包反射目标异常，保留 DSPCore 内部抛出的真实异常类型与堆栈。
				ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
				throw;
			}
		}

		/// <summary>在 typeof(ProtoPhaseContext) 上解析当前加载版本可用的 CreateRecipe 重载与类型转换器。</summary>
		private static RecipeBinding ResolveRecipeBinding()
		{
			MethodInfo newerCreateRecipe = null;
			MethodInfo r2CreateRecipe = null;
			foreach (MethodInfo method in typeof(ProtoPhaseContext).GetMethods(BindingFlags.Public | BindingFlags.Instance))
			{
				if (method.Name != "CreateRecipe")
				{
					continue;
				}

				ParameterInfo[] parameters = method.GetParameters();
				if (parameters.Length == 5
					&& parameters[0].ParameterType == typeof(ProtoStableId)
					&& parameters[1].ParameterType.FullName == NewerRecipeTypeFullName
					&& parameters[2].ParameterType == typeof(double)
					&& parameters[3].ParameterType == typeof(ItemAmount[])
					&& parameters[4].ParameterType == typeof(ItemAmount[]))
				{
					newerCreateRecipe = method;
				}
				else if (parameters.Length == 4
					&& parameters[0].ParameterType == typeof(ProtoStableId)
					&& parameters[1].ParameterType == typeof(ItemAmount[])
					&& parameters[2].ParameterType == typeof(ItemAmount[])
					&& parameters[3].ParameterType == typeof(ERecipeType))
				{
					r2CreateRecipe = method;
				}
			}

			if (newerCreateRecipe != null)
			{
				Type newerRecipeType = newerCreateRecipe.GetParameters()[1].ParameterType;
				MethodInfo converter = newerRecipeType.GetMethod(
					"op_Implicit",
					BindingFlags.Public | BindingFlags.Static,
					null,
					new[] { typeof(ERecipeType) },
					null);
				if (converter == null || converter.ReturnType != newerRecipeType)
				{
					throw new InvalidOperationException(
						"当前加载的 DSPCore 程序集 " + typeof(ProtoPhaseContext).Assembly.FullName +
						" 提供 5 参数 CreateRecipe，但 " + newerRecipeType.FullName + " 缺少 public static op_Implicit(ERecipeType)。");
				}
				return new RecipeBinding(newerCreateRecipe, converter);
			}

			if (r2CreateRecipe != null)
			{
				return new RecipeBinding(r2CreateRecipe, null);
			}

			throw new InvalidOperationException(
				"当前加载的 DSPCore 程序集 " + typeof(ProtoPhaseContext).Assembly.FullName +
				" 未提供受支持的 ProtoPhaseContext.CreateRecipe 重载（需要 0.3.0 版 5 参数或 R2 版 4 参数签名）。");
		}
	}
}
