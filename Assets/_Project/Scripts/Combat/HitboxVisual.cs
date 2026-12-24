using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// Placeholder "slash": shows a box matching the hitbox while it is active, so attacks can be
    /// read before animations exist. Remove it once real attack animations and VFX are in.
    /// Player attacks are colour-coded: quick lights white, heavier wind-ups orange to red (finishers),
    /// launcher yellow, air lights cyan, air slam purple.
    /// </summary>
    [RequireComponent(typeof(Hitbox))]
    public class HitboxVisual : MonoBehaviour
    {
        [Tooltip("Renderer on a child unit cube; it is moved and scaled to fit the hitbox.")]
        [SerializeField] Renderer slash;
        [Tooltip("Depth of the visible box, thin so it reads as a swipe.")]
        [SerializeField, Min(0.01f)] float depth = 0.3f;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        Hitbox hitbox;
        MaterialPropertyBlock block;
        AttackDefinition shownAttack;

        void Awake()
        {
            hitbox = GetComponent<Hitbox>();
            block = new MaterialPropertyBlock();
            if (slash != null)
                slash.enabled = false;
        }

        static Color ColorFor(AttackDefinition attack)
        {
            switch (attack.kind)
            {
                case AttackKind.Launcher: return new Color(1f, 0.9f, 0.2f);
                case AttackKind.AirHold: return new Color(0.4f, 0.95f, 1f);
                case AttackKind.AirSlam: return new Color(0.75f, 0.35f, 1f);
            }
            // Longer wind-up = heavier: white → orange → red.
            float weight = Mathf.InverseLerp(0.06f, 0.35f, attack.startup);
            return weight < 0.5f
                ? Color.Lerp(Color.white, new Color(1f, 0.6f, 0.15f), weight * 2f)
                : Color.Lerp(new Color(1f, 0.6f, 0.15f), new Color(1f, 0.15f, 0.1f), (weight - 0.5f) * 2f);
        }

        void LateUpdate()
        {
            if (slash == null)
                return;

            bool on = hitbox.IsActive;
            if (slash.enabled != on)
                slash.enabled = on;
            if (!on)
                return;

            Transform t = slash.transform;
            t.localPosition = hitbox.Center;
            t.localScale = new Vector3(hitbox.Size.x, hitbox.Size.y, depth);

            if (hitbox.CurrentAttack != shownAttack)
            {
                shownAttack = hitbox.CurrentAttack;
                if (shownAttack != null)
                {
                    block.SetColor(BaseColorId, ColorFor(shownAttack));
                    slash.SetPropertyBlock(block);
                }
                else
                    slash.SetPropertyBlock(null); // enemies: the material's own colour
            }
        }
    }
}
