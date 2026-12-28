using UnityEngine;

// Wraith mage: a floating caster that keeps its distance and hurls slow, dodgeable dark bolts.
//  - walks into its preferred band (preferredMin..preferredMax), backs away if you get closer than retreatDistance
//  - the cast animation has a wind-up; it stops tracking you just before the release, so you can dodge
//  - being hit during the wind-up interrupts the cast (the shot is lost)
[RequireComponent(typeof(CharacterController), typeof(Health))]
public class WraithMageAI : MonoBehaviour
{
    [Header("Senses")]
    public float aggroRange = 36f;
    public float loseRange = 48f;
    public float castRange = 30f;

    [Header("Positioning")]
    public float preferredMin = 9f;
    public float preferredMax = 17f;
    public float retreatDistance = 6f;
    public float moveSpeed = 3.4f;
    public float nativeWalkSpeed = 2.0f;
    public float turnSpeed = 300f;
    public float gravity = 25f;

    [Header("Cast")]
    public float boltDamage = 18f;
    public float boltSpeed = 17f;
    public float boltRadius = 1.7f;
    public float boltSize = 0.85f;
    public float releaseTime = 0.57f;
    public float castDuration = 1.63f;
    public Vector2 cooldownRange = new Vector2(1.6f, 3.0f);
    public float stopAimBeforeRelease = 0.2f;
    public float leadFactor = 0.5f;
    public Color boltCore = new Color(0.9f, 0.7f, 1f);
    public Color boltGlow = new Color(0.55f, 0.15f, 1f);

    [Header("Reactions")]
    public float staggerDamage = 30f;
    public float staggerTime = 0.8f;
    public float staggerAnimSpeed = 1.5f;
    public float flinchTime = 0.35f;
    public float flinchCooldown = 1.0f;
    public float knockbackDrag = 9f;
    public float corpseTime = 8f;

    [Header("Rig")]
    public Animator animator;
    public RuntimeAnimatorController controller;
    public Transform castHand;             // LowerArm.L (found automatically)

    enum State { Idle, Move, Cast, Flinch, Stagger, Dead }
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int WalkSpeedId = Animator.StringToHash("WalkSpeed");

    State state = State.Idle;
    CharacterController cc;
    Health health;
    EnemyAudio audioFx;
    Transform target;
    Health targetHealth;
    CharacterController targetCc;
    Vector3 desiredMove, knockback, lastTargetPos, targetVel;
    float vertical, stateTime, cooldown, nextFlinch, flash, deadTime;
    bool released;
    string currentAnim;
    Renderer[] renderers;
    MaterialPropertyBlock block;
    Transform modelRoot;
    Vector3 modelBasePos;
    ParticleSystem charge;
    float strafeDir = 1f, strafeTimer;

    bool TargetAlive => target != null && (targetHealth == null || !targetHealth.IsDead);

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        health = GetComponent<Health>();
        audioFx = EnemyAudio.Ensure(gameObject);
        health.OnDamaged += HandleDamaged;
        health.OnDied += HandleDied;
        renderers = GetComponentsInChildren<Renderer>();
        block = new MaterialPropertyBlock();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.runtimeAnimatorController == null && controller != null) animator.runtimeAnimatorController = controller;
        if (animator != null)
        {
            modelRoot = animator.transform;
            modelBasePos = modelRoot.localPosition;
            if (castHand == null) castHand = FindDeep(animator.transform, "LowerArm.L");
        }
    }

    void OnDestroy()
    {
        if (health == null) return;
        health.OnDamaged -= HandleDamaged;
        health.OnDied -= HandleDied;
    }

    void Start()
    {
        FirstPersonMotor m = FindFirstObjectByType<FirstPersonMotor>();
        if (m != null)
        {
            target = m.transform;
            targetHealth = m.GetComponent<Health>();
            targetCc = m.GetComponent<CharacterController>();
            lastTargetPos = target.position;
        }
        cooldown = Random.Range(0.6f, 1.6f);
        Play("Idle", 0f, true);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        stateTime += dt;
        cooldown -= dt;
        UpdateFlash(dt);
        desiredMove = Vector3.zero;

        if (target != null)
        {
            targetVel = Vector3.Lerp(targetVel, (target.position - lastTargetPos) / Mathf.Max(0.0001f, dt), 0.2f);
            lastTargetPos = target.position;
        }

        switch (state)
        {
            case State.Idle:
                Play("Idle", 0.2f);
                if (TargetAlive && Flat().magnitude < aggroRange) SetState(State.Move);
                break;
            case State.Move: UpdateMove(dt); break;
            case State.Cast: UpdateCast(dt); break;
            case State.Flinch:
                if (stateTime >= flinchTime) SetState(State.Move);
                break;
            case State.Stagger:
                if (stateTime >= staggerTime) { if (animator != null) animator.speed = 1f; SetState(State.Move); }
                break;
            case State.Dead:
                UpdateDead(dt);
                return;
        }
        ApplyMotion(dt);
    }

    void UpdateMove(float dt)
    {
        if (!TargetAlive) { SetState(State.Idle); return; }
        Vector3 d = Flat();
        float dist = d.magnitude;
        if (dist > loseRange) { SetState(State.Idle); return; }

        Face(d, dt, 1f);
        float walk = 0f;

        if (dist < retreatDistance) walk = -1f;                     // back away
        else if (dist > preferredMax) walk = 1f;                    // close in
        else if (dist < preferredMin) walk = -0.5f;

        Vector3 move = transform.forward * walk * moveSpeed;
        if (Mathf.Abs(walk) < 0.01f || (dist >= preferredMin && dist <= preferredMax))
        {
            // drift sideways a little so it isn't a sitting duck
            strafeTimer -= dt;
            if (strafeTimer <= 0f) { strafeDir = Random.value < 0.5f ? -1f : 1f; strafeTimer = Random.Range(1.2f, 2.6f); }
            move += transform.right * strafeDir * moveSpeed * 0.35f;
        }
        desiredMove = move;

        if (move.sqrMagnitude > 0.01f)
        {
            float signed = Vector3.Dot(move, transform.forward) >= -0.01f ? 1f : -1f;
            if (animator != null) animator.SetFloat(WalkSpeedId, signed * Mathf.Max(0.4f, move.magnitude / Mathf.Max(0.1f, nativeWalkSpeed)));
            Play("Walk", 0.18f);
        }
        else
        {
            Play("Idle", 0.2f);
        }

        if (cooldown <= 0f && dist <= castRange && Vector3.Angle(transform.forward, d) < 25f && HasLineOfSight())
            StartCast();
    }

    void StartCast()
    {
        released = false;
        SetState(State.Cast);
        if (animator != null) animator.speed = 1f;
        Play("Cast", 0.1f, true);
        if (audioFx != null) audioFx.Say("cast", 1f, 55f);
        charge = FxKit.Make(transform, "CastCharge", 0.35f, 0.35f, 45f, 0f, boltCore, new Color(boltGlow.r, boltGlow.g, boltGlow.b, 0f), 0.1f, false);
    }

    void UpdateCast(float dt)
    {
        float t = stateTime;
        if (TargetAlive && t < releaseTime - stopAimBeforeRelease) Face(Flat(), dt, 0.8f);

        if (charge != null)
        {
            charge.transform.position = HandPoint();
            var em = charge.emission; em.rateOverTime = Mathf.Lerp(20f, 110f, Mathf.Clamp01(t / releaseTime));
            var sh = charge.shape; sh.radius = Mathf.Lerp(0.05f, 0.18f, Mathf.Clamp01(t / releaseTime));
        }

        if (!released && t >= releaseTime)
        {
            released = true;
            Release();
        }
        if (t >= castDuration)
        {
            cooldown = Random.Range(cooldownRange.x, cooldownRange.y);
            StopCharge();
            SetState(State.Move);
        }
    }

    void Release()
    {
        StopCharge();
        if (!TargetAlive) return;
        Vector3 origin = HandPoint();
        Vector3 aimPoint = target.position + Vector3.up * 1.0f;
        float travel = Vector3.Distance(origin, aimPoint) / boltSpeed;
        aimPoint += new Vector3(targetVel.x, 0f, targetVel.z) * travel * leadFactor;
        Vector3 dir = (aimPoint - origin).normalized;
        Sfx.Play("darkbolt_cast", origin, 1f, 1f, 0.06f, 60f);
        Fireball.Spawn(origin, dir, boltSpeed, boltDamage, boltRadius, 4f, boltSize, false, transform, boltCore, boltGlow);
    }

    Vector3 HandPoint()
    {
        Vector3 p = castHand != null ? castHand.position : transform.position + Vector3.up * 1.4f;
        return p + transform.forward * 0.55f + Vector3.up * 0.05f;
    }

    void StopCharge()
    {
        if (charge == null) return;
        charge.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Destroy(charge.gameObject, 1f);
        charge = null;
    }

    bool HasLineOfSight()
    {
        Vector3 from = transform.position + Vector3.up * 1.5f;
        Vector3 to = target.position + Vector3.up * 1.0f;
        Vector3 d = to - from;
        RaycastHit[] hits = Physics.RaycastAll(from, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit h in hits)
        {
            if (h.collider.transform.IsChildOf(transform) || h.collider.transform.IsChildOf(target)) continue;
            if (h.collider.GetComponentInParent<Health>() != null) continue;
            return false;
        }
        return true;
    }

    void UpdateDead(float dt)
    {
        deadTime += dt;
        if (modelRoot == null) return;
        float sink = Mathf.Clamp01((deadTime - (corpseTime - 2.5f)) / 2.5f);
        modelRoot.localPosition = modelBasePos + Vector3.down * (sink * 0.8f);
    }

    // ---------------------------------------------------------------- reactions

    void HandleDamaged(float amount, Vector3 from, float kb)
    {
        flash = 0.12f;
        Vector3 away = transform.position - from; away.y = 0f;
        away = away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;
        knockback += away * kb;
        bool heavy = amount >= staggerDamage;
        CombatFx.HitBurst(transform.position + Vector3.up * 1.2f, away, heavy);

        if (state == State.Dead) return;
        if (state == State.Idle) SetState(State.Move);

        if (heavy || state == State.Cast && !released)
        {
            StopCharge();
            if (heavy)
            {
                if (animator != null) animator.speed = staggerAnimSpeed;
                SetState(State.Stagger);
                Play("Stagger", 0.05f, true);
            }
            else
            {
                SetState(State.Flinch);
                Play("Hit", 0.04f, true);
            }
            cooldown = Mathf.Max(cooldown, 0.6f);
        }
        else if ((state == State.Move || state == State.Flinch) && Time.time >= nextFlinch)
        {
            nextFlinch = Time.time + flinchCooldown;
            SetState(State.Flinch);
            Play("Hit", 0.04f, true);
        }
    }

    void HandleDied()
    {
        StopCharge();
        if (animator != null) animator.speed = 1f;
        SetState(State.Dead);
        deadTime = 0f;
        Play("Death", 0.06f, true);
        cc.enabled = false;
        Destroy(gameObject, corpseTime);
    }

    // ---------------------------------------------------------------- helpers

    void SetState(State s) { state = s; stateTime = 0f; }

    void Play(string stateName, float fade, bool force = false)
    {
        if (animator == null) return;
        if (!force && currentAnim == stateName) return;
        currentAnim = stateName;
        animator.CrossFadeInFixedTime(stateName, fade, 0, 0f);
    }

    Vector3 Flat()
    {
        Vector3 d = target.position - transform.position;
        d.y = 0f;
        return d;
    }

    void Face(Vector3 d, float dt, float mult)
    {
        if (d.sqrMagnitude < 0.0001f) return;
        Quaternion want = Quaternion.LookRotation(d.normalized, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * mult * dt);
    }

    void ApplyMotion(float dt)
    {
        if (cc.isGrounded && vertical < 0f) vertical = -2f;
        vertical -= gravity * dt;
        knockback = Vector3.MoveTowards(knockback, Vector3.zero, knockbackDrag * dt);
        cc.Move((desiredMove + knockback + Vector3.up * vertical) * dt);
    }

    void UpdateFlash(float dt)
    {
        if (flash <= 0f) return;
        flash -= dt;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            if (flash > 0f) { block.SetColor(BaseColorId, new Color(0.8f, 0.7f, 1f)); renderers[i].SetPropertyBlock(block); }
            else renderers[i].SetPropertyBlock(null);
        }
    }

    static Transform FindDeep(Transform root, string n)
    {
        if (root.name == n) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform r = FindDeep(root.GetChild(i), n);
            if (r != null) return r;
        }
        return null;
    }
}
