using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.UI
{
    /// <summary>首页、编队与胜利续关共用的主线入口。这里只检查，不扣体力；开战仍由 BattleView 统一扣款。</summary>
    public static class MainlineEntry
    {
        public static string CostLabel(int cost) => cost > 0 ? $"体力 {cost}" : "免体力";

        public static void Open(IAppRouter router, StageDef stage, bool editTeam)
        {
            // 点击时重新校验，不复用结算卡创建时的体力或解锁快照。
            var dest = MainlineGate.Resolve(PlayerData.Instance, stage, editTeam);
            if (dest == MainlineGate.Destination.Locked)
            {
                UiKit.ShowToast("关卡未解锁");
                return;
            }
            if (dest == MainlineGate.Destination.Stamina)
            {
                router.OpenOverlay(OverlayKind.Stamina, StaminaService.StageStaminaCost(stage).ToString());
                return;
            }

            var ctx = new BattleLaunchContext { Mode = "mainline", StageId = stage.Id };
            if (dest == MainlineGate.Destination.Team)
            {
                PlayerData.Instance.SetHomeStage(stage.Id);
                AssetLoader.PrewarmForStageEntry(stage);
                router.OpenTeam(stage.Id, ctx);
                return;
            }
            router.OpenBattle(ctx);
        }
    }
}
