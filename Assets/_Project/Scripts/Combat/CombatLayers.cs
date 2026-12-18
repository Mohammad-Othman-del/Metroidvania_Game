using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// Hurtboxes live on their own layer. Hitboxes look only at that layer, and the movement
    /// code never sees it, so hurtboxes can't block or snag anything.
    /// </summary>
    public static class CombatLayers
    {
        public const int Hurtbox = 9;
        public const string HurtboxName = "Hurtbox";
        public const int HurtboxMask = 1 << Hurtbox;

        /// <summary>Enemy bodies. Not in the players' solid layers, so enemies never physically block players.</summary>
        public const int Enemy = 10;
        public const string EnemyName = "Enemy";
    }
}
