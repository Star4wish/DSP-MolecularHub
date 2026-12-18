using System;
using System.IO;
using DSPCore;

namespace DSPMolecularHub
{
	/// <summary>
	/// DSPCore 实体组件适配：HubComponent 本身是 CoreFactoryComponent。
	/// DSPCore 在原版 CreateEntityLogicComponents 之后自动挂载；实体移除前缀回调 OnRemoved()；
	/// 保存时 DSPCore.EntityLifecycle 调用 Export，读档时先 Import(reader) 再 OnAdded(prebuildId)。
	/// </summary>
	internal sealed partial class HubComponent
	{
		private bool hasImportedState;

		private int[] importedRecipes;

		private int[] importedSlotPoolIds;

		private int[] importedFeedLevels;

		public override void Export(BinaryWriter writer)
		{
			HubStateCodec.Write(writer, ExportRecipes(), ExportSlotPoolIds(), ExportSlotFeedLevels());
		}

		public override void Import(BinaryReader reader)
		{
			HubStateCodec.Payload payload = HubStateCodec.Read(reader);
			importedRecipes = payload.Recipes;
			importedSlotPoolIds = payload.SlotPoolIds;
			importedFeedLevels = payload.FeedLevels;
			hasImportedState = true;
		}

		public override void IntoOtherSave()
		{
			// 新组件/新游戏/无本模组数据：清空可能遗留的待恢复快照。
			ClearImportedState();
		}

		public override void OnAdded(int prebuildId)
		{
			HubRegistry.HandleComponentAdded(this);
		}

		public override void OnRemoved()
		{
			HubRegistry.HandleComponentRemoved(this);
		}

		/// <summary>由 HubRegistry 在注册后调用：按原顺序初始化原生仓储/槽位，再套用 DSPCore Import 的快照。</summary>
		internal void CompleteInitialization()
		{
			PlanetFactory planet = Factory;
			if (planet == null)
			{
				Plugin.Log.LogError("DSPCore 枢纽组件缺少 PlanetFactory（entity=" + EntityId + "），跳过初始化。");
				return;
			}
			entityId = EntityId;
			Init(planet);
			if (hasImportedState)
			{
				// 顺序沿用旧 ApplySaved：槽池重连 → 配方导入（内部重建分配）→ 喂入等级快照。
				int[] recipes = importedRecipes;
				int[] slotPoolIds = importedSlotPoolIds;
				int[] feedLevels = importedFeedLevels;
				ClearImportedState();
				AdoptSlotPoolIds(slotPoolIds);
				ImportRecipes(recipes);
				AdoptSlotFeedLevels(feedLevels);
			}
			// DSPCore 原生蓝图参数块在 BuildFinally 的 CreateEntityLogicComponents 内部先应用；
			// 当时组件尚未挂载，因此这里在新枢纽完成初始化后消费暂存的 8 槽配方。
			HubCopyPaste.Consume(planet, entityId, this);
		}

		internal void ClearImportedState()
		{
			hasImportedState = false;
			importedRecipes = null;
			importedSlotPoolIds = null;
			importedFeedLevels = null;
		}
	}
}
