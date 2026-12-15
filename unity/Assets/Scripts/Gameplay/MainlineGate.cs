using PetTower.Data;

namespace PetTower.Gameplay
{
    /// <summary>主线准入只读判断，改阵不预扣体力，空队不能直接开战。</summary>
    public static class MainlineGate
    {
        public enum Destination { Locked, Team, Stamina, Battle }

        public static Destination Resolve(PlayerData player, StageDef stage, bool editTeam)
        {
            if (stage == null || !BalanceDatabase.Instance.MainlineStageIds.Contains(stage.Id) || !player.IsUnlocked(stage))
                return Destination.Locked;
            if (editTeam || player.Team.Count == 0) return Destination.Team;
            return player.HasStamina(StaminaService.StageStaminaCost(stage))
                ? Destination.Battle : Destination.Stamina;
        }
    }
}
