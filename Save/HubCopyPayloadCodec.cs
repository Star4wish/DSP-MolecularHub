using System;

namespace DSPMolecularHub
{
	/// <summary>
	/// 0.3.0 H-M1：DSPCore 蓝图参数块的 8 槽配方载荷编解码（纯托管，可离线单测）。
	/// 载荷 = [版本=1][recipe0..recipe7]；空枢纽也编码为 8 个 0，粘贴到目标枢纽时会清空其槽位。
	/// </summary>
	internal static class HubCopyPayloadCodec
	{
		internal const int PayloadVersion = 1;

		internal const int RecipeCount = 8;

		internal const int PayloadLength = RecipeCount + 1;

		internal const int MaxRecipeId = 1000000;

		internal static int[] Encode(int[] recipes)
		{
			if (recipes == null || recipes.Length < RecipeCount)
			{
				return null;
			}
			int[] payload = new int[PayloadLength];
			payload[0] = PayloadVersion;
			for (int i = 0; i < RecipeCount; i++)
			{
				int recipe = recipes[i];
				if (recipe < 0 || recipe > MaxRecipeId)
				{
					return null;
				}
				payload[i + 1] = recipe;
			}
			return payload;
		}

		internal static bool TryDecode(int[] data, out int[] recipes)
		{
			recipes = null;
			if (data == null || data.Length != PayloadLength || data[0] != PayloadVersion)
			{
				return false;
			}
			int[] array = new int[RecipeCount];
			for (int i = 0; i < RecipeCount; i++)
			{
				int recipe = data[i + 1];
				if (recipe < 0 || recipe > MaxRecipeId)
				{
					return false;
				}
				array[i] = recipe;
			}
			recipes = array;
			return true;
		}
	}
}
