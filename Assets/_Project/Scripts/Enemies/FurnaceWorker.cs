using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Furnace Worker: a Line Worker whose blow spills molten metal. Its attack leaves a <see cref="MoltenPuddle"/> in
    /// front of it, which burns players who stand in it. If the attack is cancelled (launched, shocked), nothing spills.
    /// Online the host's puddle burns; clients see a show-only copy, sent the same way as a turret's shot.
    /// </summary>
    public class FurnaceWorker : Walker
    {
        [Header("Molten puddle")]
        [SerializeField] MoltenPuddle puddlePrefab;
        [Tooltip("How far in front of it the metal lands.")]
        [SerializeField, Min(0f)] float spillDistance = 1.2f;

        protected override void Think()
        {
            bool attacking = state == State.Attack;
            base.Think();
            if (attacking && state == State.Recover) // the blow went through
                Spill();
        }

        void Spill()
        {
            if (!FindFloor(transform.position + Vector3.right * (facing * spillDistance), out Vector3 floor))
                return; // over a ledge
            SpawnPuddle(floor, showOnly: false);
            RaiseShotFired(floor, 0f);
        }

        public override void ShowShot(Vector2 from, float angle) => SpawnPuddle(from, showOnly: true);

        void SpawnPuddle(Vector2 position, bool showOnly)
        {
            if (puddlePrefab == null)
            {
                Debug.LogWarning($"[FurnaceWorker] {name} has no puddle prefab assigned.", this);
                return;
            }
            Instantiate(puddlePrefab, position, Quaternion.identity).Spill(data.AttackDamage, showOnly);
        }
    }
}
