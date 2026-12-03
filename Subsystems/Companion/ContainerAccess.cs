using Wonderland.Core.Data;

namespace Wonderland.Subsystems.Companion
{
    /// <summary>
    /// May this player use this container? The two tests vanilla makes before it lets someone at a chest, answered
    /// from data because a dedicated server instantiates no Container near a player:
    /// privacy (the prefab's m_privacy: Public = anyone, Private = only the piece's creator - the ZDO's "creator"
    /// against the player's s_playerID - Group = nobody; Container.CheckAccess, decompile line 121996) and, when the
    /// prefab checks one, the guard stone (WardAccess). Shared by OpenContainer and crafting from chests, so a
    /// chest Alice will not open for a player is also one it will not take materials from.
    /// </summary>
    internal static class ContainerAccess
    {
        /// <param name="wards">A ward set read once for the whole request (WardAccess.Around), or null to look the wards up for this chest alone.</param>
        public static bool Allows(ZDO zdo, Container template, long playerId, WardAccess.WardSet? wards = null)
        {
            switch (template.m_privacy)
            {
                case Container.PrivacySetting.Public:
                    break;
                case Container.PrivacySetting.Private:
                    if (playerId == 0L || zdo.GetLong(ZDOVars.s_creator, 0L) != playerId)
                    {
                        return false;
                    }
                    break;
                default:
                    return false;
            }
            if (!template.m_checkGuardStone)
            {
                return true;
            }
            return wards != null ? wards.Allows(zdo.GetPosition(), playerId) : WardAccess.Allows(zdo.GetPosition(), playerId);
        }
    }
}
