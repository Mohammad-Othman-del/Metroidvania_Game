using UnityEngine;

namespace Metroidvania.Enemies.Squads
{
    /// <summary>
    /// A thin line along a squad turret's barrel during its warning, so the player can see it is aiming ahead of them (at where
    /// their dash would land). Only for turrets in a squad: alone they aim at the player as before. Runs on every machine
    /// (the host says whether the turret is aiming for a squad). Added by <see cref="SquadAgent"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    [RequireComponent(typeof(TurretBase))]
    public class AimLine : MonoBehaviour
    {
        const float Width = 0.035f;
        const float MaxLength = 16f;
        static readonly Color LineColor = new(1f, 0.55f, 0.1f, 0.55f); // the warning's orange, see-through: part of the warning
        static Material material;

        TurretBase turret;
        SquadAgent agent;
        LineRenderer line;
        int walls;

        void Awake()
        {
            turret = GetComponent<TurretBase>();
            agent = GetComponent<SquadAgent>();
            walls = LayerMask.GetMask("Default", "Ground");
            var go = new GameObject("AimLine");
            go.transform.SetParent(transform, false);
            line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.startWidth = line.endWidth = Width;
            line.startColor = line.endColor = LineColor;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = Material();
            line.enabled = false;
        }

        void LateUpdate()
        {
            bool on = turret.CurrentState == EnemyBase.State.Telegraph && agent != null && agent.ShowsSquadAim;
            line.enabled = on;
            if (!on)
                return;
            Vector3 from = turret.MuzzlePosition;
            float radians = turret.BarrelAngle * Mathf.Deg2Rad;
            var direction = new Vector3(Mathf.Cos(radians), Mathf.Sin(radians), 0f);
            float length = Physics.Raycast(from, direction, out RaycastHit hit, MaxLength, walls, QueryTriggerInteraction.Ignore) ? hit.distance : MaxLength;
            line.SetPosition(0, from);
            line.SetPosition(1, from + direction * length);
        }

        /// <summary>See-through with the line's own colour; if a build left that shader out, the URP unlit one (solid orange).</summary>
        static Material Material()
        {
            if (material != null)
                return material;
            Shader shader = Shader.Find("Sprites/Default");
            bool seeThrough = shader != null;
            if (!seeThrough)
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            material = new Material(shader) { name = "M_SquadAimLine" };
            if (!seeThrough)
                material.SetColor("_BaseColor", new Color(LineColor.r, LineColor.g, LineColor.b, 1f));
            return material;
        }
    }
}
