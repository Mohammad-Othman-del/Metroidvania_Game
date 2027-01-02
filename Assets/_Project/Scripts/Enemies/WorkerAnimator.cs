using System;
using System.Collections.Generic;
using Metroidvania.Combat;
using Metroidvania.Enemies;
using UnityEngine;

/// <summary>
/// What the Rivet Gunner and the Line Worker share: standing, walking, turning, falling, jumping, hits, stun, breaking out, combos in the air, deaths, the red chip light,
/// and how one clip flows into the next. A robot of its own only adds its attack: see RivetGunnerAnimator and LineWorkerAnimator.
///
/// Put the robot's own script on the model, and the model directly under the enemy prefab (next to "Visual", not inside it), at the height of the floor.
/// It follows the enemy by itself: it reads the state and facing of the EnemyBase above it, the AirborneBody and the hits. That is the same on the host and on the partner's screen.
/// Without an EnemyBase above it (the test scene) you drive it with Show(...).
///
/// It only shows. It never moves the game object and never decides damage.
/// On top of the clips it does this: feet on slopes, a step instead of a slide when the feet have to move, no part under the floor.
/// </summary>
[RequireComponent(typeof(Animator))]
[DefaultExecutionOrder(100)]        // after the enemy has moved this frame
[DisallowMultipleComponent]
public abstract class WorkerAnimator : MonoBehaviour
{
    /// <summary>The three deaths: Spark's sword, Forge's fists, or a kill in the middle of a combo.</summary>
    public enum Death { CutInHalf, FallApart, Quick }
    /// <summary>What he does while he stands still and is calm: just wait, or his old job.</summary>
    public enum Calm { Wait, Work }

    [Header("Looks")]
    [Tooltip("Hide the model on the frame it explodes. It comes back when the enemy respawns.")]
    [SerializeField] bool hideWhenExploded = true;
    [Tooltip("A hit of this much damage or more plays Hit_Heavy.")]
    [SerializeField, Min(1)] int heavyDamage = 3;

    [Header("Floor")]
    [Tooltip("The layers he can stand on (Default, Ground, OneWayPlatform).")]
    [SerializeField] LayerMask floorLayers = 1 | 1 << 6 | 1 << 7;

    // ------------------------------------------------------------------ what it tells you

    /// <summary>Put the explosion here, now: last frame of every death. The point is the middle of the wreck.</summary>
    public event Action<Vector3> ExplodeNow;
    /// <summary>Breakout: the steam bursts out and pushes the players away, now (0.40 s after Breakout()).</summary>
    public event Action<Vector3> SteamBurst;

    public string Clip { get; private set; }
    public float ClipTime { get; private set; }
    /// <summary>1 = right, -1 = left: the way the model faces on screen. It follows your facing with a turn.</summary>
    public int Facing { get; private set; } = 1;
    public bool HasExploded { get; private set; }
    /// <summary>0 = out, 1 = normal: the red chip light. It dims in a stun and goes out when he dies.</summary>
    public float LightLevel { get { return light_; } }
    /// <summary>The same with the blinking in it: 0 off, above 1 a bright blink.</summary>
    public float Shine { get; private set; } = 1f;
    /// <summary>He is squatting before a jump. From 1.0 s on he is at his deepest: launch him at any moment from 1.0 to 1.5 s.</summary>
    public bool IsSquatting { get { return jump == Jump.Squat; } }

    // ------------------------------------------------------------------ calls

    /// <summary>What he does while he stands still and is calm.</summary>
    public void SetCalm(Calm what) { calm = what; }
    /// <summary>One slow look to each side. Only while he stands and waits.</summary>
    public void LookAround() { if (Clip == "Idle") Play("Idle_LookAround"); }

    /// <summary>He squats to jump (1.5 s). Keep him in place until you launch him.</summary>
    public void JumpWindup() { if (Free) { jump = Jump.Squat; Play("Jump_Windup"); } }
    /// <summary>Off he goes: call it on the frame you give him his upward speed. Rising, turning over at the top, falling and landing follow by themselves.</summary>
    public void JumpLaunch() { if (!Free) return; jump = Jump.Up; jumpTime = 0f; Play("Jump_Takeoff", "Jump_Rise"); }
    /// <summary>The jump is called off: he stands up again.</summary>
    public void JumpCancel() { if (jump == Jump.Squat) { jump = Jump.None; Neutral(true); } }

    /// <summary>After too many hits in a row: he pulls himself in and forces himself open. SteamBurst fires at 0.40 s. Hits do not interrupt it.</summary>
    public void Breakout() { if (mood == EnemyBase.State.Dead) return; jump = Jump.None; falling = false; breaks = true; steamed = false; breakouts++; Play("Breakout"); }

    /// <summary>Which death to show next. Call it before or in the same frame as he dies. If you do not, it is Quick in the air and in a fast combo, FallApart when Forge kills him and otherwise CutInHalf.</summary>
    public void SetDeath(Death how) { death = how; }

    /// <summary>The red chip light blinks twice: the signal before a team move. Call it on every machine, from SquadSignal.Play.</summary>
    public void BlinkLight() { blink = 0f; }

    /// <summary>What the partner's screen cannot see by itself, packed into one number: the old job, the squat, the jump, the breakout and what each robot adds.
    /// Host: put it in a NetworkVariable&lt;ushort&gt; every frame. Partner: hand it to Receive when it changes. It is only for show.</summary>
    public ushort Sent { get { return (ushort)((calm == Calm.Work ? 1 : 0) | (int)jump << 1 | (breakouts & 3) << 3 | OwnBits << 5); } }
    /// <summary>The partner's side of Sent.</summary>
    public void Receive(ushort bits)
    {
        int now = bits, was = received; received = now; SetCalm((now & 1) != 0 ? Calm.Work : Calm.Wait); if (was < 0) was = now & ~6;
        int j = now >> 1 & 3, j0 = was >> 1 & 3; if (j != j0) { if (j == 1) JumpWindup(); else if (j == 2) JumpLaunch(); else if (j0 == 1) JumpCancel(); }
        if ((now >> 3 & 3) != (was >> 3 & 3)) Breakout();
        OwnReceive(now >> 5, was >> 5);
    }
    int received = -1, breakouts; float blink = 9f;

    /// <summary>A hit. push = the way he is pushed, in the world. The script hears hits by itself; this is for the test scene, and for heavy = true when you want one.</summary>
    public void Hit(Vector2 push, bool heavy = false) { hit = heavy ? 3 : push.x * Facing > 0.05f ? 2 : 1; }

    /// <summary>Drives him without an EnemyBase: the same things that arrive over the network. Call it every frame.</summary>
    public void Show(EnemyBase.State state, int facing, bool stunned = false, AirborneBody.AirState air = AirborneBody.AirState.None)
    {
        wantedFacing = facing >= 0 ? 1 : -1; if (state == EnemyBase.State.TurnPause) wantedFacing = -wantedFacing;       // he is going to turn: start now
        EnemyBase.State now = state; if (now == EnemyBase.State.Airborne) now = EnemyBase.State.Chase; if (now == EnemyBase.State.TurnPause) now = EnemyBase.State.Patrol;
        if (state != EnemyBase.State.Dead) { if (air != AirborneBody.AirState.None) now = EnemyBase.State.Airborne; else if (stunned) now = EnemyBase.State.Stunned; }
        else air = AirborneBody.AirState.None;
        bool pushed = false; int h = hit; hit = 0;
        if (now != mood) { EnemyBase.State before = mood; mood = now; sinceMood = 0f; pushed = Enter(before, now, air, h); }
        else if (now == EnemyBase.State.Airborne && air != airNow) pushed = EnterAir(airNow, air);
        airNow = air;
        if (h != 0 && !pushed) TakeHit(h);
    }

    /// <summary>Faces this way at once, without a turn.</summary>
    public void SnapFacing(int facing) { wantedFacing = Facing = facing >= 0 ? 1 : -1; Clip = null; Neutral(true); }

    // ------------------------------------------------------------------ what each robot adds

    /// <summary>His own states: Telegraph, Attack, Recover.</summary>
    protected abstract void EnterAttack(EnemyBase.State from, EnemyBase.State to);
    /// <summary>He has noticed a player.</summary>
    protected virtual void EnterNotice() { FaceNow(); Play("Notice"); }
    /// <summary>He has lost the player: how he calms down. Return false for no clip of its own.</summary>
    protected virtual bool CalmDown() { return false; }
    /// <summary>Standing and walking while he is after a player. Return false to use the calm walk.</summary>
    protected virtual bool NeutralAlert(bool fresh) { return false; }
    /// <summary>His old job: clips called (name)_Start, (name)_Loop and (name)_End. Empty: he has none.</summary>
    protected virtual string Job { get { return ""; } }
    /// <summary>What he does by himself every few seconds while he waits.</summary>
    protected virtual string[] Fidgets { get { return new[] { "Idle_LookAround" }; } }
    /// <summary>One of his own clips has ended. Return true if you have started the next one.</summary>
    protected virtual bool OwnClipOver() { return false; }
    /// <summary>After the clips are mixed, before the feet are set down: aiming and so on.</summary>
    protected virtual void Extra(float dt) { }
    /// <summary>Clips in which his feet skid over the floor with him, or run: no foot is held back.</summary>
    protected virtual bool Skids(string clip) { return false; }
    /// <summary>After everything.</summary>
    protected virtual void Looks(float dt) { }
    protected virtual void Prepared() { }
    protected virtual float BlendInto(string clip) { return -1f; }
    /// <summary>His own 11 bits of Sent, and what the partner does with them.</summary>
    protected virtual int OwnBits { get { return 0; } }
    protected virtual void OwnReceive(int now, int was) { }
    /// <summary>When the game walks him off already: from this moment on (seconds into the clip) he goes with it. Negative: he finishes the clip.</summary>
    protected virtual float LeavesAt(string clip) { float t; return Leaves.TryGetValue(clip, out t) ? t : -1f; }
    /// <summary>The name of the mesh that wears his materials.</summary>
    protected abstract string BodyMesh { get; }

    protected EnemyBase enemy;
    protected EnemyBase.State Mood { get { return mood; } }
    protected bool Alert { get { return mood != EnemyBase.State.Patrol; } }
    protected float SpeedAhead { get { return speed.x * Facing; } }
    protected float Rate { set { rate = value; } }
    protected int WantedFacing { get { return wantedFacing; } }
    protected Transform Bone(string n) { Transform t = Find(transform, n); if (t == null) throw new Exception(GetType().Name + ": no bone called " + n + " under " + name); return t; }
    protected bool Has(string clip) { return clips.ContainsKey(clip); }
    protected float Length(string clip) { return clips[clip].length; }
    protected List<Renderer> Renderers { get { return renderers; } }

    // ------------------------------------------------------------------ following the enemy

    enum Jump { None, Squat, Up }
    AirborneBody body_; Health health; int hit, wantedFacing = 1; Calm calm; Death? death; bool deathChosen, byForge, falling, breaks, steamed, stoodUp; Jump jump; float jumpTime;
    EnemyBase.State mood = EnemyBase.State.Patrol; AirborneBody.AirState airNow; string next; float nextTime; Vector3 lastPosition; Vector2 speed; float airHitSide = 1f, sinceAir = 9f, sinceHit = 9f, hitGap = 9f, fallTime, maybeThrown, resting; int fidget;

    bool Free { get { return mood != EnemyBase.State.Dead && mood != EnemyBase.State.Airborne && mood != EnemyBase.State.Stunned && !breaks; } }

    protected virtual void Awake()
    {
        enemy = GetComponentInParent<EnemyBase>();
        if (enemy != null)
        {
            body_ = enemy.GetComponent<AirborneBody>(); health = enemy.GetComponent<Health>();
            if (transform.parent != enemy.transform) Debug.LogWarning("[" + GetType().Name + "] Put the model directly under " + enemy.name + ", next to Visual. Inside Visual it is mirrored, squashed and switched off when the enemy dies.", this);
        }
        home = transform.localPosition; Prepare(); Prepared();
    }

    protected virtual void OnEnable()
    {
        lastPosition = Feet; speed = Vector2.zero;
        if (health != null) health.Damaged += OnDamaged;
        if (enemy != null) SnapFacing(enemy.Facing); else if (Clip == null) Neutral(true);
    }

    protected virtual void OnDisable() { if (health != null) health.Damaged -= OnDamaged; }

    void OnDamaged(DamageInfo info)
    {
        hitGap = sinceHit; sinceHit = 0f; if (info.Source != null) byForge = info.Source.name.IndexOf("Forge", StringComparison.OrdinalIgnoreCase) >= 0;
        if (mood == EnemyBase.State.Dead) { if (!deathChosen && ClipTime < 0.12f) Die(); return; }       // online the state can arrive before the hit that killed him
        Hit(info.Direction, info.Amount >= heavyDamage);
    }

    protected virtual void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f) return;
        Vector3 at = Feet, moved = at - lastPosition; lastPosition = at;
        Vector2 v = moved.magnitude > 2f ? Vector2.zero : new Vector2(moved.x, moved.y) * (1f / dt); speed = Vector2.Lerp(speed, v, 1f - Mathf.Exp(-26f * dt));
        if (enemy != null)
        {
            AirborneBody.AirState air = body_ == null ? AirborneBody.AirState.None : body_.IsPredicting ? body_.State : body_.HostState ?? body_.State;
            Show(enemy.CurrentState, enemy.Facing, enemy.IsStunned, air);
        }
        sinceAir = mood == EnemyBase.State.Airborne ? 0f : sinceAir + dt; sinceHit += dt; jumpTime += dt;
        Tick(dt);
    }

    // ------------------------------------------------------------------ from states to clips

    /// <summary>A new state. Returns true if it already shows the hit that came with it.</summary>
    bool Enter(EnemyBase.State from, EnemyBase.State to, AirborneBody.AirState air, int h)
    {
        if (from == EnemyBase.State.Dead) { Restore(); if (to == EnemyBase.State.Patrol) return false; }
        if (to == EnemyBase.State.Dead) { Die(); return true; }
        if (breaks) return true;
        if (to == EnemyBase.State.Airborne) return EnterAir(AirborneBody.AirState.None, air);
        if (to == EnemyBase.State.Stunned) { jump = Jump.None; falling = false; Play("Stun_Start", "Stun_Loop"); return true; }
        if (falling || jump == Jump.Up) return false;
        switch (to)
        {
            case EnemyBase.State.Patrol:
                if (from == EnemyBase.State.Stunned) Play("Stun_End"); else if (from == EnemyBase.State.Airborne) Up(); else if (!CalmDown() && !IsWalk(Clip)) Neutral(true);
                return false;
            case EnemyBase.State.Notice: jump = Jump.None; EnterNotice(); return false;
            case EnemyBase.State.Chase:
                if (from == EnemyBase.State.Stunned) Play("Stun_End"); else if (from == EnemyBase.State.Airborne) Up(); else if (from == EnemyBase.State.Patrol) EnterNotice();
                return false;               // out of a hit, a warning or an attack: that clip ends first
            case EnemyBase.State.Stagger: jump = Jump.None; Play(HitClip(h)); return true;
            default: jump = Jump.None; EnterAttack(from, to); return false;
        }
    }

    /// <summary>Back on his feet after a combo. Slam_GetUp and Land_GetUp stand up by themselves.</summary>
    void Up() { if (Clip == "Slam_GetUp" || Clip == "Land_GetUp") return; if (stoodUp) Neutral(true); else Play("Land_GetUp"); }

    bool EnterAir(AirborneBody.AirState from, AirborneBody.AirState to)
    {
        falling = stoodUp = false; jump = Jump.None;
        switch (to)
        {
            case AirborneBody.AirState.Launched:
                if (from != AirborneBody.AirState.Held) { Play("Launched", "Air_Held"); return true; }
                if (body_ != null && Mathf.Abs(body_.Velocity.x) > 1.2f || Mathf.Abs(speed.x) > 1.2f) Play("KnockedAway", "Air_Fall"); else { Play("Air_Fall"); maybeThrown = 0.15f; }       // the hold ran out: he just drops
                return true;
            case AirborneBody.AirState.Held: if (from == AirborneBody.AirState.Launched) { if (Clip != "Launched") Play("Air_Held"); return true; } AirHit(); return true;
            case AirborneBody.AirState.Slammed: Play(Has("Slammed") ? "Slammed" : "Air_Fall"); return true;
            case AirborneBody.AirState.Recover: Play((from == AirborneBody.AirState.Slammed || Clip == "Slammed") && Has("Slam_GetUp") ? "Slam_GetUp" : "Land_GetUp"); return true;
        }
        return false;
    }

    void AirHit() { airHitSide = -airHitSide; Play(airHitSide < 0f ? "Air_Hit_A" : "Air_Hit_B", "Air_Held"); }
    static string HitClip(int h) { return h == 3 ? "Hit_Heavy" : h == 2 ? "Hit_Back" : "Hit_Front"; }

    void TakeHit(int h)
    {
        if (mood == EnemyBase.State.Dead || breaks) return;
        if (mood == EnemyBase.State.Airborne) { if ((airNow == AirborneBody.AirState.Held || airNow == AirborneBody.AirState.Launched) && Clip != "KnockedAway") AirHit(); return; }
        if (mood == EnemyBase.State.Stunned) { if (Clip == "Stun_Start" && ClipTime < 0.1f) return; Play(h == 2 ? "Stun_Hit_B" : "Stun_Hit_A", "Stun_Loop"); return; }
        // He keeps his promise: a hit does not stop a warning, an attack or a jump. He only rocks a little.
        if (mood == EnemyBase.State.Telegraph || mood == EnemyBase.State.Attack || jump != Jump.None || falling) { joltTime = 0f; joltSide = h == 2 ? 1f : -1f; return; }
        Play(HitClip(h));
    }

    void Die()
    {
        bool inAir = sinceAir < 0.3f || falling || jump == Jump.Up; falling = breaks = false; jump = Jump.None;
        Death how = death ?? (inAir || hitGap < 0.4f && sinceHit < 0.3f ? Death.Quick : byForge ? Death.FallApart : Death.CutInHalf); deathChosen = death != null; death = null;
        Play(how == Death.Quick ? "Death_Quick" : how == Death.FallApart ? "Death_FallApart" : "Death_CutInHalf");
    }

    void Explode()
    {
        if (HasExploded) return; HasExploded = true; Vector3 at = middle.position;
        if (hideWhenExploded) foreach (Renderer r in renderers) r.enabled = false;
        ExplodeNow?.Invoke(at);
    }

    void Restore()
    {
        HasExploded = falling = deathChosen = byForge = breaks = false; jump = Jump.None; death = null; sinceHit = hitGap = sinceAir = 9f; joltTime = 9f; light_ = 1f; foreach (Renderer r in renderers) r.enabled = true;
        Facing = wantedFacing; Clip = null; Neutral(true);
    }

    /// <summary>One clip is over: what follows by itself.</summary>
    void Over()
    {
        if (Clip.StartsWith("Death_")) { Explode(); return; }
        if (Clip == "Breakout") { breaks = false; if (mood == EnemyBase.State.Stunned) { Play("Stun_Loop"); return; } if (mood == EnemyBase.State.Telegraph || mood == EnemyBase.State.Attack || mood == EnemyBase.State.Recover) { EnterAttack(mood, mood); return; } }
        if (next != null) { string n = next; next = null; if (n == "Stun_Loop" && mood != EnemyBase.State.Stunned) n = "Stun_End"; Play(n, null, nextTime); return; }
        if (mood == EnemyBase.State.Dead || Clip == "Jump_Windup") return;              // holds his last pose
        if (mood == EnemyBase.State.Airborne) { if (airNow != AirborneBody.AirState.Slammed && airNow != AirborneBody.AirState.Recover) Play("Air_Held"); else if (airNow == AirborneBody.AirState.Recover) { stoodUp = true; Play("Idle"); } return; }
        if (Clip == "Jump_Apex") { Play("Jump_Fall"); return; }
        if (OwnClipOver()) return;
        if (mood == EnemyBase.State.Stunned) { Play("Stun_Loop"); return; }
        if (Clip == "Walk_Start") { Walk(SpeedAhead > FastFrom ? "Walk_Fast" : "Walk_Patrol", StartEnds); return; }
        if (Job != "" && Clip == Job + "_Start") { Play(Job + "_Loop"); return; }
        Neutral(true);
    }

    protected const float FastFrom = 2.6f, StartEnds = 34.5f / 52f;        // Walk_Start ends here in the walk
    static readonly Dictionary<string, float> Leaves = new Dictionary<string, float> { { "Slam_GetUp", 0.62f }, { "Land_GetUp", 0.50f }, { "Land", 0.24f }, { "Jump_Land", 0.36f }, { "Hit_Front", 0.22f }, { "Hit_Back", 0.22f }, { "Hit_Heavy", 0.42f }, { "Stun_End", 0.06f }, { "Notice", 0.24f }, { "Aim_Lower", 0.20f }, { "Turn_LeftToRight", 0.38f }, { "Turn_RightToLeft", 0.38f }, { "Idle_Rivet_Interrupted", 0.34f }, { "Idle_Rivet_End", 0.3f } };
    static bool IsWalk(string c) { return c == "Walk_Patrol" || c == "Walk_Fast" || c.StartsWith("Walk_Start"); }
    protected virtual bool IsNeutral(string c) { return c == "Idle" || c == "Idle_LookAround" || c == "Walk_Stop" || c == "Walk_Stop_Mirror" || IsWalk(c) || Job != "" && c == Job + "_Loop" || Array.IndexOf(Fidgets, c) >= 0; }

    /// <summary>Into a walk in step: part = how far along the cycle. The left foot lands at 0, the right one at 0.5, in both walks.</summary>
    protected void Walk(string clip, float part) { Play(clip, null, Mathf.Repeat(part, 1f) * Length(clip)); }
    protected float Part { get { return Mathf.Repeat(ClipTime / Length(Clip), 1f); } }

    /// <summary>Standing and walking: the clip that fits the speed. A change of facing is a turn.</summary>
    protected void Neutral(bool fresh)
    {
        if (!fresh && Facing != wantedFacing) { Turn(); return; }
        if (Alert && NeutralAlert(fresh)) return;
        float v = SpeedAhead; string c = Clip;
        if (fresh) { if (v > FastFrom) Walk("Walk_Fast", 0.1f); else if (v > 0.5f) Walk("Walk_Patrol", 0.1f); else Play("Idle"); return; }
        if (Job != "" && c == Job + "_Loop") { if (Alert || calm != Calm.Work || Mathf.Abs(v) > 0.3f) Play(Job + "_End"); return; }
        switch (c)
        {
            case "Walk_Start": if (v < 0.2f && ClipTime > 0.2f) Play("Idle"); return;
            case "Walk_Patrol": if (v > FastFrom) Walk("Walk_Fast", Part); else if (v < 0.5f) Stop(); return;
            case "Walk_Fast": if (v < 0.5f) Stop(); else if (v < FastFrom * 0.85f) Walk("Walk_Patrol", Part); return;
            case "Walk_Stop": case "Walk_Stop_Mirror": if (v > 1f && ClipTime > 0.35f) Play("Walk_Start"); return;
        }
        if (v > 0.3f) Play("Walk_Start");
    }

    protected virtual void Turn() { Facing = wantedFacing; Play(wantedFacing > 0 ? "Turn_LeftToRight" : "Turn_RightToLeft"); }
    /// <summary>The front foot that is about to come down takes the weight.</summary>
    void Stop() { float p = Part; Play(p > 0.19f && p < 0.69f ? "Walk_Stop_Mirror" : "Walk_Stop"); }
    /// <summary>No time for a turn: he swings round during the blend, past the camera.</summary>
    protected void FaceNow() { if (Facing != wantedFacing) { Facing = wantedFacing; spin = true; } }

    void Settle(float dt)
    {
        string before = Clip; Neutral(false); if (Clip != before || Clip != "Idle" || Alert) { if (Clip != "Idle") resting = 0f; return; }
        resting += dt; if (calm == Calm.Work && Job != "" && resting > 0.4f) Play(Job + "_Start"); else if (calm == Calm.Wait && resting > 7f) { resting = 0f; string[] f = Fidgets; Play(f[fidget++ % f.Length]); }
    }

    // ==================================================================
    // From here on: how the poses are mixed and what the script adds to them. Nothing in it needs changing.
    // ==================================================================
    const float Frame = 1f / 60f, Deg = 57.29578f;
    Animator animator; Vector3 home, offset; Transform hips, spine, middle; int hipsAt; Transform[] bone; Quaternion[] poseQ, oldQ, q; Vector3[] poseP, oldP, p, offR, offRSpeed, offP, offPSpeed; readonly List<Renderer> renderers = new List<Renderer>();
    readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
    float blendTime = 1f, blendLength = 1f, lastDt = Frame, rate = 1f, joltTime = 9f, joltSide = 1f, light_ = 1f, clock, lay, layAt; bool spin, dark, inTick; Leg[] legs;
    /// <summary>Seconds since the game changed his state.</summary>
    protected float sinceMood = 9f;

    /// <summary>The point of the game object where the model stands. The model itself may be lifted a little.</summary>
    protected Vector3 Feet { get { return transform.parent == null ? transform.position - offset : transform.parent.TransformPoint(home); } }

    void Prepare()
    {
        animator = GetComponent<Animator>(); animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; animator.enabled = false;       // evaluated by hand, so the order is always clip, blend, extras
        if (animator.runtimeAnimatorController == null) throw new Exception(GetType().Name + ": no controller on the Animator. Build it with the Tools menu of this robot, and assign it.");
        foreach (AnimationClip c in animator.runtimeAnimatorController.animationClips) clips[c.name] = c;
        var list = new List<Transform>(); Collect(Bone("Root"), list); bone = list.ToArray(); int n = bone.Length;
        poseQ = new Quaternion[n]; oldQ = new Quaternion[n]; q = new Quaternion[n]; poseP = new Vector3[n]; oldP = new Vector3[n]; p = new Vector3[n]; offR = new Vector3[n]; offRSpeed = new Vector3[n]; offP = new Vector3[n]; offPSpeed = new Vector3[n];
        hips = Bone("Hips"); spine = Bone("Spine"); middle = Bone("Chest"); hipsAt = Array.IndexOf(bone, hips); legs = new[] { new Leg(this, "L"), new Leg(this, "R") };
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith(BodyMesh)) renderers.Add(r);
        FindLights();
    }

    static void Collect(Transform t, List<Transform> to) { if (t.name != "Root" && t.name != "Flash") to.Add(t); for (int i = 0; i < t.childCount; i++) Collect(t.GetChild(i), to); }
    static Transform Find(Transform t, string n)
    {
        if (t.name == n) return t;
        for (int i = 0; i < t.childCount; i++) { Transform f = Find(t.GetChild(i), n); if (f != null) return f; }
        return null;
    }

    static readonly Dictionary<string, float> Blend = new Dictionary<string, float>
    {
        { "Hit_Front", 0.07f }, { "Hit_Back", 0.07f }, { "Hit_Heavy", 0.08f }, { "Stun_Hit_A", 0.08f }, { "Stun_Hit_B", 0.08f }, { "Launched", 0.09f }, { "Air_Hit_A", 0.09f }, { "Air_Hit_B", 0.09f }, { "KnockedAway", 0.12f }, { "Slammed", 0.14f }, { "Slam_GetUp", 0.07f },
        { "Land", 0.09f }, { "Jump_Land", 0.09f }, { "Land_GetUp", 0.10f }, { "Jump_Takeoff", 0.09f }, { "Jump_Rise", 0.16f }, { "Death_Quick", 0.08f }, { "Death_CutInHalf", 0.12f }, { "Death_FallApart", 0.09f }, { "Breakout", 0.14f },
        { "Idle", 0.34f }, { "Walk_Patrol", 0.24f }, { "Walk_Fast", 0.24f }, { "Walk_Stop", 0.18f }, { "Walk_Stop_Mirror", 0.18f }, { "Air_Held", 0.24f }, { "Stun_Loop", 0.24f }, { "Fall", 0.26f }, { "Air_Fall", 0.26f }, { "Jump_Fall", 0.24f }, { "Stun_End", 0.2f }, { "Idle_LookAround", 0.3f }
    };

    protected void Play(string clip, string then = null, float time = 0f, float thenTime = 0f)
    {
        AnimationClip a; if (!clips.TryGetValue(clip, out a)) { Debug.LogWarning(GetType().Name + " has no clip called " + clip, this); return; }
        next = then; nextTime = thenTime; rate = 1f; string from = Clip; bool turned = clip.StartsWith("Turn_") || spin; int n = bone.Length;
        if (from == null)
        {
            spin = false; Clip = clip; ClipTime = time; Read(clip, time); for (int i = 0; i < n; i++) { poseQ[i] = oldQ[i] = q[i]; poseP[i] = oldP[i] = p[i]; offR[i] = offRSpeed[i] = offP[i] = offPSpeed[i] = Vector3.zero; }
            blendTime = blendLength = 1f; foreach (Leg l in legs) l.step = 9f; stepsWanted = shownOnce = false; return;
        }
        float T = BlendInto(clip); if (T < 0f && !Blend.TryGetValue(clip, out T)) T = 0.16f; if (spin) T = 0.34f; if (clip.StartsWith("Air_Hit") && !from.StartsWith("Air_")) T = 0.15f;
        var nowQ = (Quaternion[])poseQ.Clone(); var wasQ = (Quaternion[])oldQ.Clone(); var nowP = (Vector3[])poseP.Clone(); var wasP = (Vector3[])oldP.Clone();
        if (turned)         // the model turns round: in its new frame he still looks the old way
        {
            Quaternion half = Quaternion.AngleAxis(180f, Vector3.up); nowQ[hipsAt] = half * nowQ[hipsAt]; wasQ[hipsAt] = half * wasQ[hipsAt]; nowP[hipsAt] = half * nowP[hipsAt]; wasP[hipsAt] = half * wasP[hipsAt];
        }
        float g = Frame / Mathf.Max(lastDt, 1e-4f);
        if (inTick) for (int i = 0; i < n; i++) { Quaternion a0 = Exp(Log(Short(nowQ[i] * Quaternion.Inverse(wasQ[i])))) * nowQ[i]; wasQ[i] = nowQ[i]; nowQ[i] = a0; Vector3 b0 = nowP[i] * 2f - wasP[i]; wasP[i] = nowP[i]; nowP[i] = b0; }       // one clip ran out during this frame: the next one starts where the old one would be now
        Clip = clip; ClipTime = time; Read(clip, time + Frame); var nextQ = (Quaternion[])q.Clone(); var nextP = (Vector3[])p.Clone(); Read(clip, time);
        Quaternion dh = Short(nowQ[hipsAt] * Quaternion.Inverse(q[hipsAt])); T = Mathf.Max(T, Mathf.Min(0.34f, Log(dh).magnitude * Deg / 420f));        // out of a pose that is far away it takes a little longer
        landing = InAir(from); stepsWanted = shownOnce && !InAir(clip) && from != "KnockedAway" && from != "Slammed" && clip != "Jump_Takeoff" && !clip.StartsWith("Death_") && !Skids(clip); if (!stepsWanted) foreach (Leg l in legs) l.step = 9f;
        for (int i = 0; i < n; i++)
        {
            Quaternion d = Short(nowQ[i] * Quaternion.Inverse(q[i]));
            if (i == hipsAt && spin && d.y * Facing < 0f && Mathf.Abs(d.w) < 0.6f) d = Minus(d);       // half a turn either way: past the game camera, never showing his back
            Quaternion d2 = Exp(Log(Short(nowQ[i] * Quaternion.Inverse(wasQ[i]))) * g) * nowQ[i] * Quaternion.Inverse(nextQ[i]); if (d.x * d2.x + d.y * d2.y + d.z * d2.z + d.w * d2.w < 0f) d2 = Minus(d2);
            offR[i] = Log(d); offRSpeed[i] = Calm_(offR[i], (Log(d2) - offR[i]) * (1f / Frame), T, 0.5f);
            offP[i] = nowP[i] - p[i]; offPSpeed[i] = Calm_(offP[i], (nowP[i] + (nowP[i] - wasP[i]) * g - nextP[i] - offP[i]) * (1f / Frame), T, 0.06f);
        }
        spin = false; blendTime = 0f; blendLength = T;
    }

    void Read(string clip, float time)
    {
        AnimationClip c = clips[clip]; float t = c.isLooping ? Mathf.Repeat(time, c.length) : Mathf.Clamp(time, 0f, c.length);
        animator.Play(clip, 0, Mathf.Min(t / c.length, 0.99999f)); animator.Update(0f);
        for (int i = 0; i < bone.Length; i++) { q[i] = Short(bone[i].localRotation); p[i] = bone[i].localPosition; }
    }

    // ------------------------------------------------------------------ every frame

    protected static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
    protected static float Follow(float x, float to, float k, float dt) { return to + (x - to) * Mathf.Exp(-k * dt); }

    void Tick(float dt)
    {
        clock += dt; sinceMood += dt; if (HasExploded) { Lights(dt); return; }
        Vector3 feet = Feet; float ground; bool near = Floor(feet, 0.25f, out ground);
        // ---- off a ledge or in a jump: he falls, and lands. In a combo the combo's own clips do that
        if (mood != EnemyBase.State.Airborne && mood != EnemyBase.State.Dead)
        {
            bool down = near && speed.y > -26f && feet.y - ground < 0.12f && speed.y < 0.5f;
            if (jump == Jump.Up)
            {
                if (jumpTime > 0.12f && down) { jump = Jump.None; Play(mood == EnemyBase.State.Stunned ? "Stun_Start" : "Jump_Land", mood == EnemyBase.State.Stunned ? "Stun_Loop" : null); }
                else if (speed.y < 1.6f && jumpTime > 0.12f && (Clip == "Jump_Rise" || Clip == "Jump_Takeoff")) Play("Jump_Apex");
            }
            else
            {
                fallTime = !near && speed.y < -1f ? fallTime + dt : 0f;
                if (!falling && !near && speed.y > 3f && Free) { jump = Jump.Up; jumpTime = 0f; Play("Jump_Rise"); }         // on the partner's screen, if JumpLaunch did not arrive
                else if (!falling && fallTime > 0.05f && !breaks) { falling = true; jump = Jump.None; Play("Fall"); }
                else if (falling && down) { falling = false; Play(mood == EnemyBase.State.Stunned ? "Stun_Start" : "Land", mood == EnemyBase.State.Stunned ? "Stun_Loop" : null); }
            }
        }
        if (maybeThrown > 0f) { maybeThrown -= dt; if (Clip == "Air_Fall" && Mathf.Abs(speed.x) > 1.5f) { maybeThrown = 0f; Play("KnockedAway", "Air_Fall"); } }
        if (breaks && !steamed && ClipTime >= 0.4f) { steamed = true; SteamBurst?.Invoke(middle.position); }
        bool walks = !falling && jump == Jump.None && !breaks && mood != EnemyBase.State.Airborne && mood != EnemyBase.State.Dead && mood != EnemyBase.State.Stunned;
        if (walks && IsNeutral(Clip)) Settle(dt);
        else if (walks && Mathf.Abs(speed.x) > 0.5f && LeavesAt(Clip) >= 0f && ClipTime > LeavesAt(Clip)) Neutral(true);         // the game moves him already: up he gets
        if (IsWalk(Clip) && !Clip.StartsWith("Walk_Start")) rate = Mathf.Clamp(Mathf.Abs(speed.x) / (Clip == "Walk_Fast" ? 3.2f : 2f), 0.5f, 1.4f);

        AnimationClip c = clips[Clip]; ClipTime += dt * rate / (Clip.StartsWith("Walk_") || Clip.StartsWith("Aim_Walk") || Clip.StartsWith("Guard_Walk") ? narrow : 1f); int guard = 0; inTick = true; lastDt = dt;
        while (!c.isLooping && ClipTime >= c.length - 1e-4f && guard++ < 3 && !HasExploded) { string was = Clip; float past = Mathf.Clamp(ClipTime - c.length, 0f, dt); Over(); if (Clip == was && ClipTime > dt) { ClipTime = Mathf.Min(ClipTime, c.length); break; } ClipTime += past; c = clips[Clip]; }
        inTick = false; if (HasExploded) { Lights(dt); Looks(dt); return; }
        Read(Clip, ClipTime); foreach (Leg l in legs) l.clipAt = l.InModel(this, q, p); blendTime += dt; float ka = 0f, kb = 0f; if (blendTime < blendLength) Fade(blendTime, blendLength, out ka, out kb);
        for (int i = 0; i < bone.Length; i++)
        {
            if (ka > 0f) { q[i] = Exp(offR[i] * ka + offRSpeed[i] * kb) * q[i]; p[i] += offP[i] * ka + offPSpeed[i] * kb; }
            oldQ[i] = poseQ[i]; oldP[i] = poseP[i]; poseQ[i] = q[i]; poseP[i] = p[i];
        }
        Place(dt, feet, near);
        for (int i = 0; i < bone.Length; i++) { bone[i].localRotation = q[i]; bone[i].localPosition = p[i]; }
        if (joltTime < 0.4f) { joltTime += dt; float k = Mathf.Clamp01(joltTime / 0.36f); Tilt(spine, 9f * joltSide * -Facing * 6.75f * k * (1f - k) * (1f - k)); }          // hit during a warning: he only rocks
        Extra(dt);
        if (InAir(Clip)) AboveFloor(); else if (!Clip.StartsWith("Death_")) Stand(dt, feet, near);
        if (Clip.StartsWith("Death_") && ClipTime < 0.4f && near) foreach (Leg l in legs) { float low = l.Low(l.foot.position, l.foot.rotation, FloorUnder); if (low < 0f) l.Reach(l.foot.position - Vector3.up * low, l.foot.rotation); }
        foreach (Leg l in legs) { l.before = l.shown; l.shown = l.foot.position; l.shownTurn = l.foot.rotation; } shownOnce = true;
        Looks(dt); Lights(dt);
    }

    /// <summary>Turns a bone in the plane of the screen, counter-clockwise.</summary>
    protected static void Tilt(Transform t, float degrees) { t.rotation = Quaternion.AngleAxis(degrees, new Vector3(0f, 0f, 1f)) * t.rotation; }

    // ------------------------------------------------------------------ the floor

    /// <summary>Tests and other levels: the height of the floor under a point. Null = a ray against Floor Layers.</summary>
    public Func<Vector3, float> FloorHeight;
    bool Floor(Vector3 from, float within, out float y)
    {
        if (FloorHeight != null) { y = FloorHeight(from); return from.y - y <= within && y - from.y < 0.45f; }
        RaycastHit h; bool ok = Physics.Raycast(from + Vector3.up * 0.45f, Vector3.down, out h, within + 0.45f, floorLayers, QueryTriggerInteraction.Ignore); y = ok ? h.point.y : float.NegativeInfinity; return ok;
    }

    static bool InAir(string c) { return c == "Launched" || c == "KnockedAway" || c == "Slammed" || c == "Fall" || c.StartsWith("Air_") || c == "Jump_Rise" || c == "Jump_Apex" || c == "Jump_Fall" || c == "Death_Quick"; }

    /// <summary>Turns the model the way he faces. Only a wreck is laid along a slope.</summary>
    void Place(float dt, Vector3 feet, bool near)
    {
        float want = 0f, a, b; if (near && Clip.StartsWith("Death_") && Clip != "Death_Quick" && Floor(feet + new Vector3(0.45f, 0f, 0f), 0.6f, out a) && Floor(feet - new Vector3(0.45f, 0f, 0f), 0.6f, out b) && Mathf.Abs(a - b) < 0.95f) want = Mathf.Atan2(a - b, 0.9f) * Deg;
        layAt = Clip.StartsWith("Death_") ? layAt + dt : 0f; lay = Follow(lay, want, Clip == "Death_CutInHalf" ? 3f + 8f * Smooth((layAt - 0.4f) / 0.4f) : 8f, dt);
        transform.rotation = Quaternion.AngleAxis(lay, new Vector3(0f, 0f, 1f)) * Quaternion.AngleAxis(90f * Facing, Vector3.up); offset = Vector3.zero; transform.position = feet;
    }

    static readonly string[] Outside = { "Head", "Chest", "Hips", "UpperArm_L", "UpperArm_R", "LowerArm_L", "LowerArm_R", "Hand_R", "LowerLeg_L", "LowerLeg_R", "Foot_L", "Foot_R", "Toe_L", "Toe_R", "Muzzle", "Wrench_Tip" }; Transform[] outside;
    static readonly float[] Thick = { 0.15f, 0.20f, 0.17f, 0.09f, 0.09f, 0.11f, 0.10f, 0.05f, 0.10f, 0.10f, 0.08f, 0.08f, 0.03f, 0.03f, 0.05f, 0.09f };
    /// <summary>In the air no part of him goes through a floor that is close.</summary>
    void AboveFloor()
    {
        float y; if (!Floor(Feet, 1.2f, out y)) return; if (outside == null) { outside = new Transform[Outside.Length]; for (int i = 0; i < outside.Length; i++) outside[i] = Find(transform, Outside[i]); }
        float low = 0f; for (int i = 0; i < outside.Length; i++) if (outside[i] != null) low = Mathf.Max(low, y + Thick[i] - outside[i].position.y);
        foreach (Leg l in legs) low = Mathf.Max(low, -l.Low(l.foot.position, l.foot.rotation, x => y));
        if (low > 0f) hips.position += Vector3.up * low;
    }

    sealed class Leg
    {
        public Transform upper, lower, foot, toe; public int iu, il, i_f; Quaternion straight; public float ground, tilt, wait, length, step = 9f, lift, gone; public Vector3 clipAt, stood, pace, shown, before; public Quaternion turned = Quaternion.identity, shownTurn = Quaternion.identity; Vector3 ankle; float reach;
        readonly Vector3[] sole = new Vector3[2], tip = new Vector3[1];
        public Leg(WorkerAnimator w, string side)
        {
            upper = w.Bone("UpperLeg_" + side); lower = w.Bone("LowerLeg_" + side); foot = w.Bone("Foot_" + side); toe = w.Bone("Toe_" + side); iu = Array.IndexOf(w.bone, upper); il = Array.IndexOf(w.bone, lower); i_f = Array.IndexOf(w.bone, foot);
            straight = lower.localRotation; ankle = foot.localPosition; Transform m = w.transform; float x = m.InverseTransformPoint(foot.position).x, tx = m.InverseTransformPoint(toe.position).x;        // the rest pose: soles flat on the floor
            sole[0] = foot.InverseTransformPoint(m.TransformPoint(new Vector3(x, 0f, -0.180f))); sole[1] = foot.InverseTransformPoint(m.TransformPoint(new Vector3(tx, 0f, 0.110f))); tip[0] = toe.InverseTransformPoint(m.TransformPoint(new Vector3(tx, 0f, 0.235f)));
            reach = Mathf.Max(End(-6f).magnitude, End(0f).magnitude) - 0.001f;
        }
        Vector3 End(float bend) { return lower.localPosition + straight * Quaternion.AngleAxis(bend, Vector3.right) * ankle; }
        /// <summary>Where the ankle is in a pose, in the model's space.</summary>
        public Vector3 InModel(WorkerAnimator w, Quaternion[] q, Vector3[] p) { return w.hips.parent.localPosition + w.hips.parent.localRotation * (p[w.hipsAt] + q[w.hipsAt] * (p[iu] + q[iu] * (p[il] + q[il] * p[i_f]))); }
        public float Low(Vector3 at, Quaternion turn, Func<float, float> floor)
        {
            Quaternion d = turn * Quaternion.Inverse(foot.rotation); Vector3 o = foot.position; float low = 9f;
            foreach (Vector3 s in sole) { Vector3 v = at + turn * s; low = Mathf.Min(low, v.y - floor(v.x)); }
            Vector3 t = at + d * (toe.TransformPoint(tip[0]) - o); return Mathf.Min(low, t.y - floor(t.x));
        }
        public float Drop(Vector3 at) { Vector3 v = upper.position - at; float side = v.x * v.x + v.z * v.z, r = reach * reach; return side >= r ? Mathf.Max(0f, v.y) : v.y - Mathf.Sqrt(r - side); }
        /// <summary>How far the hips must rise so that the knee can fold over an ankle at this point.</summary>
        public float Rise(Vector3 at) { Vector3 v = upper.position - at; float side = v.x * v.x + v.z * v.z, r = End(106f).magnitude; r *= r; return side >= r ? 0f : Mathf.Max(0f, Mathf.Sqrt(r - side) - v.y); }
        /// <summary>Bends the knee so that the ankle comes to a point. The knee stays in the plane it is in.</summary>
        public void Reach(Vector3 at, Quaternion turn)
        {
            float want = Mathf.Min((at - upper.position).magnitude, reach), a = -6f, b = 109f; for (int i = 0; i < 18; i++) { float m = (a + b) * 0.5f; if (End(m).magnitude > want) a = m; else b = m; }
            lower.localRotation = straight * Quaternion.AngleAxis((a + b) * 0.5f, Vector3.right); Vector3 now = foot.position - upper.position, to = at - upper.position;
            if (now.magnitude > 1e-4f && to.magnitude > 1e-4f) upper.rotation = Quaternion.FromToRotation(now, to) * upper.rotation; foot.rotation = turn;
        }
    }

    float drop, rise, narrow = 1f; bool stepsWanted, shownOnce, landing;
    /// <summary>Clips in which he stands with his feet far apart. On a slope of more than 10 degrees he takes them closer together; walking, his steps get shorter and quicker from 20 degrees on.</summary>
    protected virtual bool Wide(string clip) { return false; }
    /// <summary>A new clip wants the feet somewhere else. A foot in the air goes there first; a foot that carries him stays where it is in the world until the other one is down, and then takes a step. Nothing slides.</summary>
    void BeginSteps()
    {
        stepsWanted = false; float[] far = new float[2], rank = new float[2]; bool[] air = new bool[2];
        for (int j = 0; j < 2; j++)
        {
            Leg l = legs[j]; Vector3 to = transform.TransformPoint(l.clipAt); l.stood = l.shown - Vector3.up * l.ground; l.turned = Quaternion.Inverse(Quaternion.AngleAxis(l.tilt, new Vector3(0f, 0f, 1f))) * l.shownTurn;
            l.pace = (l.shown - l.before) / Mathf.Max(lastDt, 1e-4f); air[j] = l.stood.y - Feet.y > 0.21f || !landing && l.pace.magnitude > 0.7f; if (!air[j] || landing) l.pace = Vector3.zero; else l.pace = l.pace * (0.5f * Mathf.Min(1f, 4f / l.pace.magnitude));
            far[j] = new Vector3(to.x - l.stood.x, 0f, to.z - l.stood.z).magnitude; rank[j] = (air[j] ? 10f : 0f) + (l.clipAt.y - 0.15f) * 5f + far[j];
        }
        int first = rank[0] >= rank[1] ? 0 : 1; float free = 0f;
        for (int i = 0; i < 2; i++)
        {
            int j = i == 0 ? first : 1 - first; Leg l = legs[j]; bool moves = air[j] || far[j] > 0.02f; l.step = l.gone = 0f; l.wait = moves ? free : 0f; l.length = moves ? Mathf.Clamp(0.14f + far[j] * 0.35f, 0.16f, 0.30f) : 0.2f; l.lift = !moves ? 0f : Mathf.Clamp(0.015f + far[j] * 0.16f, air[j] ? 0.045f : 0.02f, 0.08f); if (moves) free = l.length * 0.8f;
        }
    }

    /// <summary>Both feet on the ground that is really under them, soles along the slope. The hips give way as far as the lower foot needs.</summary>
    void Stand(float dt, Vector3 feet, bool near)
    {
        if (stepsWanted) BeginSteps();
        narrow = Follow(narrow, 1f - 0.5f * Mathf.Clamp01((Mathf.Abs(legs[0].tilt + legs[1].tilt) * 0.5f - (Wide(Clip) ? 10f : 20f)) / 25f), 12f, dt); float need = 0f; var at = new Vector3[2]; var turn = new Quaternion[2]; bool work = drop > 0.0005f || rise > 0.0005f; float up_ = 0f, room = 0.12f;
        Func<float, float> floor = x => { float y; return near && Floor(new Vector3(x, feet.y, feet.z), 0.5f, out y) ? y : feet.y; };
        for (int j = 0; j < 2; j++)
        {
            Leg l = legs[j]; Vector3 here = l.foot.position, toe = l.toe.position - here; here.x = feet.x + (here.x - feet.x) * narrow; Quaternion as_ = l.foot.rotation; float lifted = 0f;
            if (l.step < l.wait + l.length || l.step < 8f && blendTime < blendLength)
            {
                l.step += dt; float t = Mathf.Clamp01((l.step - l.wait) / l.length), k = Mathf.Max(Smooth(t), l.gone); Vector3 to = transform.TransformPoint(new Vector3(l.clipAt.x, l.clipAt.y, l.clipAt.z * narrow)), old = l.stood + l.pace * (l.length * t * (1f - t) * (1f - t)); lifted = l.lift * 4f * k * (1f - k);
                Vector3 v = old + (to - old) * k; for (int i = 0; i < 12 && l.Drop(v) > 0.05f; i++) { k = Mathf.Min(1f, k + 0.09f); v = old + (to - old) * k; } l.gone = k;        // the game moves him on: the foot has to come along
                here = v; as_ = Quaternion.Slerp(l.turned, as_, k); work = true;
            }
            Vector3 ball = here + toe; float g = floor(ball.x) - feet.y, up = floor(ball.x + 0.12f) - floor(ball.x - 0.12f), flat = Mathf.Abs(up) > 0.24f ? 0f : Mathf.Atan2(up, 0.24f) * Deg;
            l.ground = Follow(l.ground, g, 30f, dt); if (Mathf.Abs(l.ground - g) > 0.05f) l.ground = g + Mathf.Clamp(l.ground - g, -0.05f, 0.05f); l.tilt = Follow(l.tilt, flat, 18f, dt);
            float low = here.y - feet.y; float on = 1f - Mathf.Clamp01((low - 0.22f) / 0.15f); Quaternion lean = Quaternion.AngleAxis(l.tilt * on, new Vector3(0f, 0f, 1f)); at[j] = ball + lean * (here - ball) + Vector3.up * (l.ground + lifted); turn[j] = lean * as_;
            float under = l.Low(at[j], turn[j], floor) - lifted * 0.6f; if (under < 0f) at[j] += Vector3.up * -under;        // on a step the toes clear the floor too
            need = Mathf.Max(need, l.Drop(at[j])); if (l.step < l.wait + l.length) up_ = Mathf.Max(up_, l.Rise(at[j])); { Vector3 v = l.upper.position - at[j]; float q = 0.72f * 0.72f - v.x * v.x - v.z * v.z; room = Mathf.Min(room, q > 0f ? Mathf.Max(0f, Mathf.Sqrt(q) - v.y) : 0f); } if ((at[j] - l.foot.position).magnitude > 0.0006f || Mathf.Abs(l.tilt) > 0.05f) work = true;
        }
        drop = need > drop ? Follow(drop, need, 40f, dt) : Follow(drop, need, 10f, dt); up_ = Mathf.Min(up_, room); rise = Follow(rise, up_, up_ > rise ? 30f : 9f, dt); if (!work) return;
        hips.position += Vector3.up * (Mathf.Min(rise, room) - Mathf.Min(drop, 0.35f)); for (int j = 0; j < 2; j++) legs[j].Reach(at[j], turn[j]);
    }

    float FloorUnder(float x) { float y; Vector3 f = Feet; return Floor(new Vector3(x, f.y, f.z), 0.5f, out y) ? y : f.y; }
    /// <summary>Height of the floor under a point near him.</summary>
    protected float FloorAt(Vector3 point) { float y; Vector3 f = Feet; return Floor(new Vector3(point.x, f.y + 1f, f.z), 1.6f, out y) ? y : f.y; }

    // ------------------------------------------------------------------ chip light

    struct Lamp { public Renderer r; public int slot; public Color full; }
    readonly List<Lamp> lamps = new List<Lamp>(); MaterialPropertyBlock block;
    void FindLights()
    {
        block = new MaterialPropertyBlock();
        foreach (Renderer r in renderers) { Material[] m = r.sharedMaterials; for (int i = 0; i < m.Length; i++) if (m[i] != null && m[i].name.IndexOf("ChipLight", StringComparison.Ordinal) >= 0 && m[i].HasProperty("_EmissionColor")) lamps.Add(new Lamp { r = r, slot = i, full = m[i].GetColor("_EmissionColor") }); }
    }
    void Lights(float dt)
    {
        float to = Clip.StartsWith("Death_") ? 1f - Mathf.Clamp01((ClipTime - 0.1f) / 0.4f) : Clip.StartsWith("Stun_") && Clip != "Stun_End" ? 0.35f + 0.1f * Mathf.Sin(clock * 3f) : 1f; light_ = Mathf.MoveTowards(light_, to, dt / 0.15f); blink += dt; float shine = light_; if (blink < 0.36f && light_ > 0f) shine *= (int)(blink / 0.09f) % 2 == 0 ? 0f : 2.2f;        // off, on, off, on: as in SquadSignal
        Shine = shine; bool all = shine == 1f; if (all && !dark) return;
        foreach (Lamp l in lamps) { block.Clear(); if (!all) block.SetColor("_EmissionColor", l.full * shine); l.r.SetPropertyBlock(all ? null : block, l.slot); }
        dark = !all;
    }

    // ------------------------------------------------------------------ the mathematics of the blend (as in SparkAnimator and ForgeAnimator)

    /// <summary>Weights for the old pose (a) and its speed (b). Both end softly at zero.</summary>
    static void Fade(float time, float length, out float a, out float b) { float k = Mathf.Min(1f, time / length), c = (1f - k) * (1f - k) * (1f - k); a = c * (1f + 3f * k + 6f * k * k); b = c * k * (1f + 3f * k) * length; }
    /// <summary>The speed the old movement may keep: enough to flow on, never so much that it runs past the new pose.</summary>
    static Vector3 Calm_(Vector3 x, Vector3 v, float T, float cap)
    {
        float n = x.magnitude; Vector3 d = n > 1e-7f ? x * (1f / n) : Vector3.zero; float a = Vector3.Dot(v, d); Vector3 o = v - d * a; a = Mathf.Clamp(a, -Mathf.Max(2.5f * n, cap) / T, cap / T);
        return d * a + o * Mathf.Min(1f, cap / T / Mathf.Max(o.magnitude, 1e-9f));
    }
    static Quaternion Minus(Quaternion a) { return new Quaternion(-a.x, -a.y, -a.z, -a.w); }
    static Quaternion Short(Quaternion a) { return a.w < 0f ? Minus(a) : a; }
    static Vector3 Log(Quaternion a) { float n = Mathf.Sqrt(a.x * a.x + a.y * a.y + a.z * a.z), k = n > 1e-7f ? 2f * Mathf.Atan2(n, a.w) / n : 2f; return new Vector3(a.x * k, a.y * k, a.z * k); }
    static Quaternion Exp(Vector3 v) { float a = v.magnitude, k = a > 1e-7f ? Mathf.Sin(a * 0.5f) / a : 0.5f; return new Quaternion(v.x * k, v.y * k, v.z * k, Mathf.Cos(a * 0.5f)); }
}
