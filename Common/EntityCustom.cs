using System;
using System.Diagnostics;
using System.Reflection;
using CommonAPI;

namespace DSPMolecularHub
{
	internal static class EntityCustom
	{
		private const string KeyCustomId = "customId";

		private const string KeyCustomType = "customType";

		private static readonly FieldInfo CustomIdField = typeof(EntityData).GetField("customId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

		private static readonly FieldInfo CustomTypeField = typeof(EntityData).GetField("customType", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

		public static bool ReflectionAvailable
		{
			get
			{
				if (CustomIdField != null)
				{
					return CustomTypeField != null;
				}
				return false;
			}
		}

		public static int GetCustomId(EntityData entity)
		{
			if (CustomIdField != null)
			{
				return (int)CustomIdField.GetValue(entity);
			}
			try
			{
				return entity.GetProperty<int>("customId");
			}
			catch
			{
				return 0;
			}
		}

		public static int GetCustomType(EntityData entity)
		{
			if (CustomTypeField != null)
			{
				return (int)CustomTypeField.GetValue(entity);
			}
			try
			{
				return entity.GetProperty<int>("customType");
			}
			catch
			{
				return 0;
			}
		}
	}
}
