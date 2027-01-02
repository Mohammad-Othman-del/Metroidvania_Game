using System;
using Metroidvania.Enemies;
using UnityEngine;

/// <summary>
/// Shows the Line Worker: everything in WorkerAnimator, plus his guard, the heavy swing, the rush with three hits, and his old job with the big bolt.
/// Put it on the model, and put the model directly under the enemy prefab (next to "Visual", not inside it), at the height of the floor.
///
/// He follows the EnemyBase by himself: Notice, Chase (walking at the player, or the guard when he stands or steps), Telegraph (the wind-up), Attack (the swing, or the run of the rush), Recover.
/// Three things he cannot know: which attack is coming (SetAttack), when each hit of the rush starts (RushHit), and that a hit was blocked (Blocked).
/// On the partner's screen all of that arrives in one number: see Sent and Receive in WorkerAnimator.
/// </summary>
public class LineWorkerAnimator : WorkerAnimator
{
    public enum AttackKind { Swing, Rush }

    [Header("The attacks")]
    [Tooltip("Optional: M_LineWorker_Wrench_Alert. The wrench wears it during the warning of both attacks. Leave it empty if you do the orange yourself.")]
    [SerializeField] Material wrenchAlert;
    [Tooltip("How long your code warns before the swing. The wind-up is fitted to it.")]
    [SerializeField, Min(0.4f)] float swingWarning = SwingWarning;
    [Tooltip("How long your code warns before the rush. The wind-up is fitted to it.")]
    [SerializeField, Min(0.4f)] float rushWarning = RushWarning;

    // ------------------------------------------------------------------ the times of the clips, for your code

    public const float SwingWarning = 0.65f, RushWarning = 0.70f, SwingTime = 0.17f, SwingRecover = 0.85f, RushRecover = 1.10f;
    /// <summary>Seconds from the first hit of the rush to the start of the second and the third one, and to the start of Rush_Recover.</summary>
    public const float SecondHitAt = 26f / 60f, ThirdHitAt = 56f / 60f, RecoverAt = 90f / 60f;
    /// <summary>A hit is live between these two moments of its own clip (0 = the swing, 1 to 3 = the rush).</summary>
    public static float LiveFrom(int hit) { return hit == 1 ? 0.20f : hit == 2 ? 0.28f : hit == 3 ? 0.33f : 0f; }
    public static float LiveUntil(int hit) { return hit == 1 ? 0.34f : hit == 2 ? 0.42f : hit == 3 ? 0.48f : SwingTime; }

    /// <summary>A hit starts to be live, and stops. 0 = the swing, 1 to 3 = the rush. For sounds and effects only: your code decides damage by its own times.</summary>
    public event Action<int> HitStarts, HitEnds;
    /// <summary>The opening of the jaw. The hit follows this bone.</summary>
    public Transform WrenchTip { get; private set; }
    /// <summary>The hit that is live now, or -1.</summary>
    public int LiveHit { get { return live; } }

    // ------------------------------------------------------------------ calls

    /// <summary>Which attack the next warning is for. Call it before the state goes to Telegraph.</summary>
    public void SetAttack(AttackKind kind)
    {
        if (attack == kind) return; attack = kind;
        if (Mood == EnemyBase.State.Telegraph && Clip != null && Clip.Contains("_Windup") && ClipTime < 0.2f) { float t = ClipTime; Warn(Clip, t); }      // on the partner's screen the state was there first
    }
    /// <summary>The rush: hit 1, 2 or 3 starts now. Out of the run he first takes one planting step, on whichever foot comes next.</summary>
    public void RushHit(int number)
    {
        if (!CanFight) return; attack = AttackKind.Rush; hitNumber = Mathf.Clamp(number, 1, 3);
        if (hitNumber == 1) Play(RightFootNext ? "Rush_Hit_1" : "Rush_Hit_1_Mirror"); else Play(hitNumber == 2 ? "Rush_Hit_2" : "Rush_Hit_3");
    }
    /// <summary>The rush: the player got away. He skids to a halt and lifts the wrench again. Going from Attack to Recover before the first hit does the same.</summary>
    public void RushStop() { if (!CanFight || !Runs(Clip)) return; stops++; Skid(); }
    /// <summary>His hit landed on Forge's plates: the wrench bounces back. Works for every hit.</summary>
    public void Blocked() { if (!CanFight) return; blocks++; Bounce(); }
    /// <summary>He waits for his turn in a team: he keeps his guard up and steps forward and back, always facing the player. On the host he takes it from his SquadAgent.</summary>
    public void SetWaiting(bool on) { waiting = on; }
    /// <summary>His team has just been broken up. On the host he takes it from his SquadAgent.</summary>
    public void Hesitate() { if (Mood != EnemyBase.State.Chase && Mood != EnemyBase.State.Notice) return; hesitations++; FaceNow(); Play("Hesitate"); }
    /// <summary>He lifts the wrench, turns it over and tries the jaw. Only while he stands and waits.</summary>
    public void CheckWrench() { if (Clip == "Idle") Play("Idle_CheckWrench"); }

    // ------------------------------------------------------------------ over the network

    protected override int OwnBits { get { return (attack == AttackKind.Rush ? 1 : 0) | hitNumber << 1 | (blocks & 3) << 3 | (waiting ? 1 : 0) << 5 | (hesitations & 3) << 6 | (stops & 3) << 8; } }
    protected override void OwnReceive(int now, int was)
    {
        SetWaiting((now >> 5 & 1) != 0); SetAttack((now & 1) != 0 ? AttackKind.Rush : AttackKind.Swing);
        int h = now >> 1 & 3, h0 = was >> 1 & 3; if (h != h0) { if (h > 0) RushHit(h); else hitNumber = 0; }
        if ((now >> 3 & 3) != (was >> 3 & 3)) Blocked();
        if ((now >> 6 & 3) != (was >> 6 & 3)) Hesitate();
        if ((now >> 8 & 3) != (was >> 8 & 3)) RushStop();
    }

    // ------------------------------------------------------------------ his own states

    AttackKind attack; int hitNumber, blocks, hesitations, stops, live = -1; bool waiting, hesitated, alertOn; float held;
    bool CanFight { get { return Mood != EnemyBase.State.Dead && Mood != EnemyBase.State.Airborne && Mood != EnemyBase.State.Stunned && Clip != "Breakout" && Clip != null && !Clip.StartsWith("Hit_"); } }
    static bool Runs(string c) { return c == "Rush_Run" || c == "Rush_Start"; }
    static bool Guards(string c) { return c == "Guard_Idle" || c == "Guard_Walk_Forward" || c == "Guard_Walk_Back"; }
    /// <summary>Clips that end in the guard.</summary>
    static bool EndsInGuard(string c) { return Guards(c) || c == "Guard_Start" || c.StartsWith("Guard_Stop") || c == "Hesitate" || c == "Attack_Recover" || c == "Rush_Recover" || c.StartsWith("Rush_Stop") || c.StartsWith("Blocked"); }
    /// <summary>Out of a run or a fast walk: is the right foot the one that lands next?</summary>
    bool RightFootNext { get { if (Clip == "Rush_Start") return Mathf.Repeat(ClipTime * 60f + 23f, 36f) < 21f; if (Clip == "Rush_Run") { float p = Mathf.Repeat(ClipTime * 60f, 36f); return p > 3f && p < 21f; } return true; } }

    protected override string BodyMesh { get { return "LineWorker_Mesh"; } }
    protected override string Job { get { return "Idle_Tighten"; } }
    static readonly string[] Bored = { "Idle_LookAround", "Idle_CheckWrench" };
    protected override string[] Fidgets { get { return Bored; } }
    protected override bool IsNeutral(string c) { return base.IsNeutral(c) || Guards(c) || c.StartsWith("Guard_Stop") || c == "Guard_Start"; }
    protected override bool Wide(string c) { return c.StartsWith("Attack") || c.StartsWith("Rush_") || c.StartsWith("Blocked"); }

    protected override float BlendInto(string clip)
    {
        switch (clip)
        {
            case "Attack_Windup": case "Rush_Windup": return 0.15f; case "Attack": case "Attack_Recover": return 0.05f;
            case "Attack_Windup_Walk": case "Attack_Windup_Walk_Mirror": case "Rush_Windup_Walk": case "Rush_Windup_Walk_Mirror": case "Guard_Stop": case "Guard_Stop_Mirror": return 0.14f;
            case "Rush_Start": case "Rush_Hit_2": case "Rush_Hit_3": case "Rush_Recover": return 0.06f; case "Rush_Run": return 0.08f; case "Rush_Hit_1": case "Rush_Hit_1_Mirror": return 0.12f; case "Rush_Stop": case "Rush_Stop_Mirror": return 0.14f;
            case "Blocked": case "Blocked_Rush_1": case "Blocked_Rush_2": case "Blocked_Rush_3": return 0.07f;
            case "Guard_Idle": case "Guard_Walk_Forward": case "Guard_Walk_Back": return 0.24f; case "Guard_Start": case "Hesitate": case "Notice": return 0.18f; case "Guard_Lower": case "Idle_Tighten_Loop": return 0.20f; case "Idle_Tighten_Interrupted": return 0.14f; case "Idle_CheckWrench": return 0.30f;
        }
        return -1f;
    }

    protected override float LeavesAt(string clip)
    {
        switch (clip)
        {
            case "Notice": return 0.20f; case "Idle_Tighten_Interrupted": return 0.34f; case "Idle_Tighten_End": return 0.30f; case "Guard_Lower": return 0.25f;
            case "Attack_Recover": return 0.62f; case "Rush_Recover": return 0.90f; case "Rush_Stop": case "Rush_Stop_Mirror": return 0.36f; case "Hesitate": return 0.5f; case "Blocked": case "Blocked_Rush_1": case "Blocked_Rush_2": case "Blocked_Rush_3": return 0.42f;
        }
        return base.LeavesAt(clip);
    }

    protected override void LateUpdate()
    {
        if (enemy != null && enemy.enabled && enemy.Squad != null) { waiting = enemy.Squad.InSquad; bool h = enemy.Squad.Hesitating; if (h && !hesitated) Hesitate(); hesitated = h; }      // on the host he knows his team
        base.LateUpdate();
    }

    protected override void EnterNotice() { bool works = Clip == "Idle_Tighten_Loop" || Clip == "Idle_Tighten_Start"; FaceNow(); Play(works ? "Idle_Tighten_Interrupted" : "Notice"); }
    protected override bool CalmDown() { if (Clip == null || !EndsInGuard(Clip)) return false; FaceNow(); Play("Guard_Lower"); return true; }

    protected override void EnterAttack(EnemyBase.State from, EnemyBase.State to)
    {
        if (to == EnemyBase.State.Telegraph) { hitNumber = 0; string c = Clip; bool walks = c == "Walk_Fast" && Facing == WantedFacing; float part = walks ? Part : 0f; FaceNow(); Warn(c, 0f, walks, part); }
        else if (to == EnemyBase.State.Attack)
        {
            FaceNow(); if (attack == AttackKind.Swing) Play("Attack", "Attack_Recover"); else if (hitNumber == 0 || !Clip.StartsWith("Rush_Hit")) { hitNumber = 0; Play("Rush_Start", "Rush_Run", 0f, 13f / 60f); }
        }
        else if (attack == AttackKind.Swing) { if (Clip != "Attack" && Clip != "Attack_Recover" && !Clip.StartsWith("Blocked")) Play("Attack_Recover"); }
        else if (Runs(Clip)) { stops++; Skid(); }           // before the first hit: the player got away
        else if (!Clip.StartsWith("Rush_") && !Clip.StartsWith("Blocked")) Play("Rush_Recover");
    }

    /// <summary>The wind-up that fits: out of the fast walk he sets down the foot that is coming anyway, and goes on from there.</summary>
    void Warn(string before, float time, bool walks = false, float part = 0f)
    {
        bool rush = attack == AttackKind.Rush; string c = rush ? "Rush_Windup" : "Attack_Windup"; if (walks) c += part > 0.17f && part < 0.63f ? "_Walk" : "_Walk_Mirror"; else if (before != null && before.EndsWith("_Walk") && time > 0f) c += "_Walk"; else if (before != null && before.EndsWith("_Walk_Mirror") && time > 0f) c += "_Walk_Mirror";
        Play(c, null, time); Rate = Length(c) / (rush ? rushWarning : swingWarning);
    }

    void Skid() { Play(RightFootNext ? "Rush_Stop" : "Rush_Stop_Mirror"); }
    protected override bool Skids(string c) { return c.StartsWith("Rush_Stop") || Runs(c); }

    void Bounce()
    {
        string c = Clip; if (c.StartsWith("Blocked")) return;
        Play(c == "Rush_Hit_2" ? "Blocked_Rush_2" : c == "Rush_Hit_3" || c == "Rush_Recover" ? "Blocked_Rush_3" : c.StartsWith("Rush_Hit_1") ? "Blocked_Rush_1" : "Blocked");
    }

    protected override bool OwnClipOver()
    {
        if (Clip.Contains("_Windup") && Clip != "Jump_Windup") { if (Mood == EnemyBase.State.Telegraph) return true; Play("Guard_Idle"); return true; }       // holds the pose until the attack
        if (Clip == "Rush_Hit_3") { Play("Rush_Recover"); return true; }
        if (Clip.StartsWith("Rush_Hit")) { held += Mathf.Min(Time.deltaTime, 0.05f); if (Mood == EnemyBase.State.Attack && held < 0.2f) return true; held = 0f; Play("Guard_Idle"); return true; }      // the next hit has not come: he gives up
        return false;
    }

    /// <summary>After a player: he walks at them fast, and everything slower is the guard. He always faces the player; backwards he steps backwards.</summary>
    protected override bool NeutralAlert(bool fresh)
    {
        float v = SpeedAhead; string c = Clip; if (c == null) { Play("Guard_Idle"); return true; }
        bool stands = fresh && !EndsInGuard(c) || c == "Idle" || c == "Idle_LookAround" || c == "Idle_CheckWrench" || c.StartsWith("Walk_Stop") || c.StartsWith("Idle_Tighten");
        if (c == "Walk_Fast" && !fresh) { if (v < FastFrom * 0.85f) Play(Part > 0.17f && Part < 0.63f ? "Guard_Stop" : "Guard_Stop_Mirror", null, 0.03f); return true; }
        if (c == "Walk_Start_Fast" || c == "Walk_Start") { if (fresh) Walk("Walk_Fast", 31.5f / 50f); else if (v < 0.2f && ClipTime > 0.2f) Play("Guard_Start"); return true; }
        if (c == "Walk_Patrol") { Walk("Walk_Fast", Part); return true; }
        if (v > FastFrom) { Walk("Walk_Fast", c == "Guard_Walk_Forward" ? Part : 0.1f); return true; }
        if (!waiting && v > 0.05f && (stands || c == "Guard_Idle" || c == "Guard_Start" && ClipTime < 0.25f)) { Play("Walk_Start_Fast", null, Mathf.Min(v / 8f, 0.1f)); return true; }      // straight at the player
        if (stands && (Mood == EnemyBase.State.Notice ? sinceMood < 0.6f : !waiting && Mathf.Abs(v) <= 0.05f && sinceMood < 0.07f)) return true;      // he looks until the game sends him off
        if (stands) { if (Mathf.Abs(v) < 0.5f) Play("Guard_Start"); else Step(v); return true; }
        if (c == "Guard_Start" || c.StartsWith("Guard_Stop")) { if (fresh) Play("Guard_Idle"); else if (Mathf.Abs(v) > 0.5f && ClipTime > 0.3f) Step(v); return true; }
        float edge = c == "Guard_Idle" || fresh ? 0.3f : 0.18f; if (Mathf.Abs(v) < edge) { if (c != "Guard_Idle" || fresh) Play("Guard_Idle"); return true; }
        string want = v > 0f ? "Guard_Walk_Forward" : "Guard_Walk_Back"; if (want != c || fresh) Step(v); else Rate = Mathf.Clamp(Mathf.Abs(v) / 1.4f, 0.5f, 2.2f);
        return true;
    }
    /// <summary>Into the steps of the guard, on the foot that is free to go: the back foot forward, the front foot backward.</summary>
    void Step(float v) { Walk(v > 0f ? "Guard_Walk_Forward" : "Guard_Walk_Back", v > 0f ? 0.60f : 0.62f); Rate = Mathf.Clamp(Mathf.Abs(v) / 1.4f, 0.5f, 2.2f); }

    // ------------------------------------------------------------------ the wrench

    Renderer mesh; Material[] calmLook, alertLook; float keepOut; Transform arm;

    protected override void Prepared()
    {
        WrenchTip = Bone("Wrench_Tip"); arm = Bone("UpperArm_L");
        if (Renderers.Count > 0) { mesh = Renderers[0]; calmLook = mesh.sharedMaterials; alertLook = (Material[])calmLook.Clone(); for (int i = 0; i < alertLook.Length; i++) if (alertLook[i] != null && alertLook[i].name.StartsWith("M_LineWorker_Wrench") && wrenchAlert != null) alertLook[i] = wrenchAlert; }
    }

    /// <summary>Uphill the wrench stays out of the ground.</summary>
    protected override void Extra(float dt)
    {
        bool off = Mood == EnemyBase.State.Dead || Mood == EnemyBase.State.Airborne; float under = off ? 0f : FloorAt(WrenchTip.position) + 0.07f - WrenchTip.position.y;
        keepOut = off ? 0f : Follow(keepOut, Mathf.Clamp(keepOut + under * 75f, 0f, 45f), under > 0f ? 45f : 8f, dt); if (keepOut > 0.05f) Tilt(arm, keepOut * (WrenchTip.position.x >= arm.position.x ? 1f : -1f));
    }

    /// <summary>Orange only for the warning, on the wrench. And it tells you when a hit is live.</summary>
    protected override void Looks(float dt)
    {
        if (!Clip.StartsWith("Rush_Hit") || ClipTime < Length(Clip) - 0.02f) held = 0f;
        bool on = Mood == EnemyBase.State.Telegraph && !HasExploded; if (on != alertOn) { alertOn = on; if (mesh != null && wrenchAlert != null) mesh.sharedMaterials = on ? alertLook : calmLook; }
        int hit = Clip == "Attack" ? 0 : Clip.StartsWith("Rush_Hit_1") ? 1 : Clip == "Rush_Hit_2" ? 2 : Clip == "Rush_Hit_3" ? 3 : -1; if (hit >= 0 && (HasExploded || ClipTime < LiveFrom(hit) || ClipTime >= LiveUntil(hit))) hit = -1;
        if (hit == live) return; int was = live; live = hit; if (was >= 0) HitEnds?.Invoke(was); if (hit >= 0) HitStarts?.Invoke(hit);
    }
}
