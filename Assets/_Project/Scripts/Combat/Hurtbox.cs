using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// "Hit me here." A trigger collider on the Hurtbox layer that forwards hits to the
    /// <see cref="IDamageable"/> it belongs to (usually <see cref="Health"/> on a parent).
    /// Shape it separately from the movement collider, e.g. slightly smaller for fairer hits.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    [DisallowMultipleComponent]
    public class Hurtbox : MonoBehaviour
    {
        [Tooltip("What receives the damage. Leave empty to use the nearest IDamageable in the parents.")]
        [SerializeField] MonoBehaviour target;

        IDamageable owner;

        public IDamageable Owner => owner;
        public Team Team => owner != null ? owner.Team : Team.Neutral;

        /// <summary>The GameObject that owns this hurtbox (used to stop attackers hitting themselves).</summary>
        public GameObject OwnerObject => owner is Component c ? c.gameObject : gameObject;

        void Awake()
        {
            owner = target as IDamageable ?? GetComponentInParent<IDamageable>();
            if (owner == null)
                Debug.LogError($"Hurtbox on '{name}' has no IDamageable (e.g. Health) on it or its parents.", this);

            GetComponent<Collider>().isTrigger = true;
            if (gameObject.layer != CombatLayers.Hurtbox)
                Debug.LogWarning($"Hurtbox on '{name}' is not on the '{CombatLayers.HurtboxName}' layer, so hitboxes won't find it.", this);
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            var col = GetComponent<Collider>();
            if (col == null)
                return;
            Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.8f);
            Gizmos.DrawWireCube(col.bounds.center, col.bounds.size);
        }
#endif
    }
}
