using System;
using Metroidvania.Enemies;
using UnityEngine;

/// <summary>
/// Shows the Rivet Gunner: everything in WorkerAnimator, plus aiming, his one shot and his old job.
/// Put it on the model, and put the model directly under the Rivet Gunner prefab (next to "Visual", not inside it), at the height of the floor.
///
/// Two things you have to pass, both already arrive on every machine: SetAim from ShowAim(angle), and Shot from ShowShot(from, angle).
/// Everything else he takes from the EnemyBase: Notice raises the gun, Chase aims and walks forward or backward, Telegraph is the warning, Attack is the shot, Recover loads the next rivet.
/// </summary>
public class RivetGunnerAnimator : WorkerAnimator
{
    [Header("The shot")]
    [Tooltip("Optional: M_RivetGunner_Barrel_Alert. The barrel wears it during the warning. Leave it empty if you do the orange yourself.")]
    [SerializeField] Material barrelAlert;
    [Tooltip("Show MuzzleFlash_Mesh for a moment when the rivet leaves. Off: it stays hidden and you use your own effect.")]
    [SerializeField] bool showFlash = true;
    [Tooltip("EnemyData: Telegraph Time. The wind-up is fitted to it.")]
    [SerializeField, Min(0.4f)] float warningTime = 0.8f;
    [Tooltip("How far up and down he can aim, in degrees.")]
    [SerializeField, Range(0f, 30f)] float maxAim = 30f;

    /// <summary>The rivet leaves the barrel, now: position of the muzzle and the angle in degrees (0 = right, 90 = up). It never spawns anything itself.</summary>
    public event Action<Vector3, float> RivetLeaves;

    /// <summary>The tip of the barrel. Spawn the rivets here; its forward axis points out.</summary>
    public Transform Muzzle { get; private set; }
    /// <summary>Where the barrel really points now, in degrees, like EnemyBase.AimAngle.</summary>
    public float ShownAngle { get { return Facing > 0 ? tilt : 180f - tilt; } }
    /// <summary>The aim is locked: the last 0.3 s of the warning. He does not follow the player any more, so your code should not either.</summary>
    public bool IsLocked { get { return Clip == "Shot_Windup" && ClipTime >= LockFrom || Clip == "Shot"; } }

    /// <summary>Where the gun should point, in degrees (0 = right, 90 = up, 180 = left): the same number as EnemyBase.AimAngle. Call it every frame on every machine, from ShowAim.</summary>
    public void SetAim(float angle) { aimGiven = true; aim = angle; }
    /// <summary>A rivet leaves now. Call it on every machine, from ShowShot. On the host the Attack state shows the shot by itself, so there it is not needed.</summary>
    public void Shot() { if (Mood == EnemyBase.State.Dead || Mood == EnemyBase.State.Airborne || Mood == EnemyBase.State.Stunned || (Clip == "Shot" || Clip == "Shot_Reload") && sinceShot < 0.5f) return; FaceNow(); Fire(); }
    /// <summary>He lifts the gun, slides the barrel back once and checks the hose. Only while he stands and waits.</summary>
    public void CheckGun() { if (Clip == "Idle") Play("Idle_CheckGun"); }

    // ------------------------------------------------------------------ his own states

    const float LockFrom = 0.5f, ClipWarning = 0.8f, Raise = 0.13f, ForwardFrom = 0.02f, BackFrom = 0.37f;
    float aim, tilt, tiltSpeed, sinceShot = 9f, flash = 9f, keepOut; bool aimGiven, alertOn, raising;
    protected override string BodyMesh { get { return "RivetGunner_Mesh"; } }
    protected override string Job { get { return "Idle_Rivet"; } }
    static readonly string[] Bored = { "Idle_LookAround", "Idle_CheckGun" };
    protected override string[] Fidgets { get { return Bored; } }
    protected override bool IsNeutral(string c) { return base.IsNeutral(c) || c == "Aim_Idle" || c == "Aim_Walk_Forward" || c == "Aim_Walk_Back"; }

    protected override float BlendInto(string clip)
    {
        switch (clip) { case "Shot_Windup": return 0.14f; case "Shot": return 0.06f; case "Shot_Reload": return 0.10f; case "Aim_Idle": case "Aim_Walk_Forward": case "Aim_Walk_Back": return Aims(Clip) ? 0.24f : 0.40f; case "Notice": return 0.18f; case "Idle_Rivet_Loop": return 0.20f; case "Idle_CheckGun": return 0.30f; }
        return -1f;
    }

    protected override void EnterNotice() { bool works = Clip == "Idle_Rivet_Loop" || Clip == "Idle_Rivet_Start"; FaceNow(); Play(works ? "Idle_Rivet_Interrupted" : "Notice"); }
    protected override bool CalmDown() { if (!Aims(Clip)) return false; FaceNow(); Play("Aim_Lower"); return true; }
    static bool Aims(string c) { return c == "Aim_Idle" || c == "Aim_Walk_Forward" || c == "Aim_Walk_Back" || c == "Shot_Reload" || c == "Notice" || c == "Idle_Rivet_Interrupted" || c == "Shot_Windup"; }

    protected override void EnterAttack(EnemyBase.State from, EnemyBase.State to)
    {
        FaceNow();
        if (to == EnemyBase.State.Telegraph) { Play("Shot_Windup"); Rate = ClipWarning / warningTime; }
        else if (to == EnemyBase.State.Attack) { if (sinceShot > 0.3f) Fire(); }
        else if (Clip != "Shot" && Clip != "Shot_Reload") Play("Shot_Reload");
    }

    void Fire() { sinceShot = 0f; flash = 0f; Play("Shot", "Shot_Reload"); told = false; }
    bool told = true;

    protected override bool OwnClipOver()
    {
        if (Clip == "Shot_Windup") { if (Mood == EnemyBase.State.Telegraph) return true; Play("Aim_Lower"); return true; }        // holds the pose until the shot
        if (Clip.StartsWith("Turn_") && raising) { raising = false; if (Alert) { Play("Notice", null, Raise); return true; } }
        if (Alert && Mood != EnemyBase.State.Stunned && (Clip.StartsWith("Hit_") || Clip == "Stun_End" || Clip == "Breakout" || Clip == "Land" || Clip == "Jump_Land" || Clip == "Slam_GetUp" || Clip == "Land_GetUp" || Clip.StartsWith("Turn_"))) { if (Mathf.Abs(SpeedAhead) < FastFrom) { Play("Notice", null, Raise); return true; } }
        return false;
    }

    protected override bool Wide(string c) { return c.StartsWith("Shot") || c == "Aim_Idle"; }
    protected override void Turn() { raising = Alert; base.Turn(); }

    /// <summary>After a player he keeps the gun up: standing, stepping forward, or backing off while he still faces them.</summary>
    protected override bool NeutralAlert(bool fresh)
    {
        float v = SpeedAhead; string c = Clip;
        if (v > FastFrom) { if (c != "Walk_Fast") Walk("Walk_Fast", c == "Walk_Patrol" || c == "Aim_Walk_Forward" ? Part : 0.1f); return true; }
        if (c == "Walk_Fast" && v > FastFrom * 0.85f) return true;
        if (c != "Aim_Idle" && c != "Aim_Walk_Forward" && c != "Aim_Walk_Back" && !fresh) { Play("Notice", null, Raise); return true; }        // the gun is still down
        float edge = c == "Aim_Idle" || fresh ? 0.3f : 0.18f; string want = v > edge ? "Aim_Walk_Forward" : v < -edge ? "Aim_Walk_Back" : "Aim_Idle";
        if (want != c || fresh) { if (want == "Aim_Walk_Forward") Walk(want, ForwardFrom); else if (want == "Aim_Walk_Back") Walk(want, BackFrom); else Play(want); }
        if (want != "Aim_Idle") Rate = Mathf.Clamp(Mathf.Abs(v) / (want == "Aim_Walk_Back" ? 1.4f : 1.2f), 0.5f, 1.6f);
        return true;
    }

    // ------------------------------------------------------------------ aiming: the clips are made for a level shot, this tilts them

    Transform spine_, chest, head, arm, armR, belt; float weight; Renderer mesh, flashMesh; Material[] calmLook, alertLook;

    protected override void Prepared()
    {
        spine_ = Bone("Spine"); chest = Bone("Chest"); head = Bone("Head"); arm = Bone("UpperArm_L"); armR = Bone("UpperArm_R"); belt = Bone("Belt_01"); Muzzle = Bone("Muzzle");
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith("MuzzleFlash")) { flashMesh = r; r.enabled = false; }
        if (Renderers.Count > 0) { mesh = Renderers[0]; calmLook = mesh.sharedMaterials; alertLook = (Material[])calmLook.Clone(); for (int i = 0; i < alertLook.Length; i++) if (alertLook[i] != null && alertLook[i].name.StartsWith("M_RivetGunner_Barrel") && barrelAlert != null) alertLook[i] = barrelAlert; }
    }

    protected override void OnEnable() { base.OnEnable(); tilt = tiltSpeed = 0f; }

    /// <summary>How much of the aim is in this clip now: all of it while he aims and shoots, none while the gun is down.</summary>
    float Share()
    {
        float t = ClipTime;
        switch (Clip)
        {
            case "Aim_Idle": case "Aim_Walk_Forward": case "Aim_Walk_Back": case "Shot": return 1f;
            case "Notice": case "Idle_Rivet_Interrupted": return Smooth((t - 0.28f) / 0.25f);
            case "Aim_Lower": return 1f - Smooth(t / 0.25f);
            case "Shot_Windup": return t < 0.3f ? 1f - Smooth(t / 0.16f) : Smooth((t - 0.32f) / 0.16f);
            case "Shot_Reload": return t < 0.5f ? 1f - Smooth(t / 0.22f) : Smooth((t - 0.70f) / 0.25f);
        }
        return 0f;
    }

    protected override void Extra(float dt)
    {
        if (enemy != null && !aimGiven && enemy.enabled) aim = enemy.AimAngle; sinceShot += dt; bool dead = Mood == EnemyBase.State.Dead;
        float want = Facing > 0 ? Turned(0f, aim) : -Turned(180f, aim); want = Mathf.Clamp(want, -maxAim, maxAim); if (Mathf.Abs(Turned(Facing > 0 ? 0f : 180f, aim)) > 90f) want = 0f;       // the player is behind him: he aims level until he has turned
        if (!IsLocked) { for (int i = 0; i < 4; i++) { float h = dt / 4f; tiltSpeed += (196f * (want - tilt) - 26f * tiltSpeed) * h; tilt += tiltSpeed * h; } } else { tiltSpeed = 0f; tilt = Mathf.MoveTowards(tilt, want, 40f * dt * (Clip == "Shot_Windup" ? 1f : 0f)); }
        weight = Mathf.MoveTowards(weight, dead ? 0f : Share(), dt * (dead ? 4f : 9f)); float a = tilt * weight * Facing; if (Mathf.Abs(a) > 0.01f)
        {
            Tilt(spine_, a * 0.20f); Tilt(chest, a * 0.25f); Tilt(arm, a * 0.55f); Tilt(armR, a * -0.2f); Tilt(head, a * 0.25f); Tilt(belt, -a);
        }
        float under = dead || Mood == EnemyBase.State.Airborne ? 0f : FloorAt(Muzzle.position) + 0.05f - Muzzle.position.y; keepOut = Follow(keepOut, Mathf.Clamp(keepOut + under * 70f, 0f, 40f), under > 0f ? 30f : 8f, dt); if (dead) keepOut = 0f; if (keepOut > 0.05f) Tilt(arm, keepOut * Facing);        // uphill the barrel stays out of the ground
        if (!told) { told = true; RivetLeaves?.Invoke(Muzzle.position, ShownAngle); }
    }

    static float Turned(float from, float to) { return Mathf.Repeat(to - from + 180f, 360f) - 180f; }

    /// <summary>Orange only for the warning, on the barrel. The flash is there for a moment when the rivet leaves.</summary>
    protected override void Looks(float dt)
    {
        bool on = Mood == EnemyBase.State.Telegraph && !HasExploded; if (on != alertOn) { alertOn = on; if (mesh != null && barrelAlert != null) mesh.sharedMaterials = on ? alertLook : calmLook; }
        flash += dt; bool f = showFlash && flash < 0.07f && !HasExploded; if (flashMesh != null && flashMesh.enabled != f) flashMesh.enabled = f;
    }
}
