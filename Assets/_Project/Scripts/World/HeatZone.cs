using System.Collections.Generic;
using Metroidvania.Combat;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// Extreme heat (Furnace Works' molten zones, GDD section 4). A player who steps in without protection takes a hit
    /// and is put back at the side they came in from, so the zone can't be crossed by tanking the damage. Forge's Heat
    /// Shield, while active, lets him walk through. Enemies are built for the heat and are not affected.
    /// Online the host decides who gets burned (it knows when a remote Forge's shield is up); the return is sent to that
    /// player's own machine.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    [DisallowMultipleComponent]
    public class HeatZone : MonoBehaviour
    {
        const int PlayerLayer = 8;
        const float ReturnCooldown = 0.4f; // the return takes a moment online: don't send it again every frame
        const float ForgetAfter = 0.6f;    // left the zone this long ago: the next entry counts as new

        [SerializeField, Min(1)] int damage = 1;
        [SerializeField, Min(0f)] float knockback = 6f;
        [Tooltip("How far outside the zone a burned player is put back, in metres.")]
        [SerializeField, Min(0.2f)] float returnMargin = 1f;
        [SerializeField] AudioClip burnClip;

        sealed class Visitor
        {
            public float Side;         // -1 came in from the left, +1 from the right
            public float LastSeen;
            public float LastReturn = -10f;
        }

        readonly Collider[] overlaps = new Collider[8];
        readonly Dictionary<PlayerController, Visitor> visitors = new();
        readonly List<PlayerController> toForget = new();
        BoxCollider area;

        void Awake()
        {
            area = GetComponent<BoxCollider>();
            area.isTrigger = true;
        }

        void Update()
        {
            if (!DamageSystem.IsAuthority)
                return; // the host decides

            Bounds b = area.bounds;
            int count = Physics.OverlapBoxNonAlloc(b.center, b.extents, overlaps, Quaternion.identity, 1 << PlayerLayer,
                QueryTriggerInteraction.Ignore);
            float now = Time.time;
            for (int i = 0; i < count; i++)
            {
                PlayerController player = overlaps[i].GetComponentInParent<PlayerController>();
                if (player == null || player.IsDead)
                    continue;
                if (!visitors.TryGetValue(player, out Visitor visitor))
                {
                    visitor = new Visitor { Side = player.transform.position.x < b.center.x ? -1f : 1f };
                    visitors[player] = visitor;
                }
                visitor.LastSeen = now;

                if (player.TryGetComponent(out Abilities.HeatShieldAbility shield) && shield.IsActive)
                    continue; // Forge's Heat Shield: walks through
                if (now - visitor.LastReturn < ReturnCooldown)
                    continue;
                Burn(player, visitor, b);
                visitor.LastReturn = now;
            }

            // Players who left a while ago: their next entry picks a new side.
            toForget.Clear();
            foreach (var pair in visitors)
                if (pair.Key == null || now - pair.Value.LastSeen > ForgetAfter)
                    toForget.Add(pair.Key);
            foreach (PlayerController player in toForget)
                visitors.Remove(player);
        }

        void Burn(PlayerController player, Visitor visitor, Bounds b)
        {
            Hurtbox hurtbox = player.GetComponentInChildren<Hurtbox>();
            if (hurtbox != null)
                DamageSystem.Apply(hurtbox, new DamageInfo(damage, new Vector2(visitor.Side, 0f), knockback, Team.Neutral, gameObject));

            Vector3 back = new(b.center.x + visitor.Side * (b.extents.x + returnMargin), b.min.y + 0.05f, 0f);
            player.RequestReturnTo(back);

            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null && burnClip != null)
                feedback.PlaySfx(burnClip, 0.8f, 0.7f);
        }
    }
}
