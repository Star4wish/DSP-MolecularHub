using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	internal static class HubIcon
	{
		private const int Size = 80;

		public static void Apply(ItemProto item)
		{
			if (item != null)
			{
				Sprite sprite = TryLoadFromDisk() ?? BuildFromVanillaIcon();
				if (sprite == null)
				{
					Plugin.Log.LogWarning("图标生成失败，沿用原版制造台 Mk.IV 图标。");
				}
				else
				{
					SetIconSprite(item, sprite);
				}
			}
		}

		private static Sprite TryLoadFromDisk()
		{
			try
			{
				string text = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "Resources", "molecularhub-hub.png");
				if (!File.Exists(text))
				{
					return null;
				}
				byte[] data = File.ReadAllBytes(text);
				Texture2D texture2D = new Texture2D(80, 80, TextureFormat.RGBA32, mipChain: false);
				if (!texture2D.LoadImage(data))
				{
					return null;
				}
				texture2D.Apply();
				Plugin.Log.LogDebug("使用插件目录下的自定义图标：" + text);
				return Sprite.Create(texture2D, new Rect(0f, 0f, texture2D.width, texture2D.height), new Vector2(0.5f, 0.5f));
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("读取自定义图标失败：" + ex.Message);
				return null;
			}
		}

		private static Sprite BuildFromVanillaIcon()
		{
			Sprite sprite = LDB.items.Select(2318)?.iconSprite;
			if (sprite == null || sprite.texture == null)
			{
				Plugin.Log.LogWarning("拿不到原版制造台 Mk.IV 的图标贴图。");
				return null;
			}
			Texture2D texture = sprite.texture;
			Texture2D texture2D = new Texture2D(80, 80, TextureFormat.RGBA32, mipChain: false);
			Color[] array = new Color[6400];
			for (int i = 0; i < 80; i++)
			{
				for (int j = 0; j < 80; j++)
				{
					float num = sprite.rect.x + ((float)j + 0.5f) / 80f * sprite.rect.width;
					float num2 = sprite.rect.y + ((float)i + 0.5f) / 80f * sprite.rect.height;
					Color s = ((num >= 0f && num < (float)texture.width && num2 >= 0f && num2 < (float)texture.height) ? texture.GetPixel((int)num, (int)num2) : new Color(0f, 0f, 0f, 0f));
					array[i * 80 + j] = Recolor(s, j, i);
				}
			}
			texture2D.SetPixels(array);
			texture2D.Apply();
			texture2D.name = "molecularhub-hub-icon";
			return Sprite.Create(texture2D, new Rect(0f, 0f, 80f, 80f), new Vector2(0.5f, 0.5f));
		}

		private static Color Recolor(Color s, int x, int y)
		{
			if (s.a <= 0.01f)
			{
				return new Color(0f, 0f, 0f, 0f);
			}
			float num = Mathf.Clamp01(s.r * 0.299f + s.g * 0.587f + s.b * 0.114f);
			Color a = HubConst.TintTeal * 0.35f;
			Color tintTeal = HubConst.TintTeal;
			Color tintGold = HubConst.TintGold;
			Color a2 = ((!(num < 0.5f)) ? Color.Lerp(tintTeal, tintGold, (num - 0.5f) / 0.5f) : Color.Lerp(a, tintTeal, num / 0.5f));
			float num2 = Mathf.Clamp01(((float)y - 52.800003f) / 27.2f);
			a2 = Color.Lerp(a2, tintGold, num2 * 0.25f);
			a2.a = s.a;
			a2.r = Mathf.Clamp01(a2.r);
			a2.g = Mathf.Clamp01(a2.g);
			a2.b = Mathf.Clamp01(a2.b);
			return a2;
		}

		private static void SetIconSprite(ItemProto item, Sprite sprite)
		{
			FieldInfo field = typeof(ItemProto).GetField("_iconSprite", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (field != null)
			{
				field.SetValue(item, sprite);
				Plugin.Log.LogDebug("已写入青金色图标。");
			}
			else
			{
				Plugin.Log.LogWarning("ItemProto._iconSprite 反射失败，图标保持原版。");
			}
		}
	}
}
