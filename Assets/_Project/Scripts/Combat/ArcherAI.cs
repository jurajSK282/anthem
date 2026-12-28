using UnityEngine;

// Skeleton archer. Keeps its distance: walks in when you are far or out of sight, backs away when you
// get close, and shoots when it has a clear line. The shot is telegraphed by the draw animation; it keeps
// aiming until a split second before the release, then commits (so side-stepping or dashing works).
// The arrow leaves from the bow and leads a moving target a little.
[RequireComponent(typeof(CharacterController), typeof(Health))]
public class ArcherAI : MonoBehaviour
{
    [Header("Senses")]
    public float aggroRange = 32f;
    public float loseRange = 60f;

    [Header("Positioning")]
    public float preferredMax = 20f;       // walks closer than this before shooting
    public float retreatDistance = 7f;     // backs away when you are closer than this
    public float maxShootRange = 34f;
    public float moveSpeed = 2.5f;
    public float retreatSpeed = 2.2f;
    public float nativeWalkSpeed = 1.5f;
    public float turnSpeed = 260f;
    public float gravity = 25f;

    [Header("Shot")]
    public ArrowProjectile arrowPrefab;
    public float arrowDamage = 16f;
    public float arrowSpeed = 34f;
    public float arrowKnockback = 2f;
    public float shootDuration = 1.7f;     // seconds, the whole Shoot clip (already divided by animSpeed)
    public float releaseTime = 0.97f;      // seconds into the clip when the arrow leaves
    public float animSpeed = 1f;
    public float stopAimBeforeRelease = 0.2f;
    public float leadFactor = 0.7f;
    public float spreadDegrees = 1.2f;
    public Vector2 cooldownRange = new Vector2(1.3f, 2.6f);

    [Header("Reactions")]
    public float staggerDamage = 35f;
    public float staggerTime = 0.8f;
    public float staggerAnimSpeed = 1.5f;
    public float flinchTime = 0.35f;
    public float flinchCooldown = 0.9f;
    public float knockbackDrag = 9f;
    public float corpseTime = 8f;

    [Header("Rig")]
    public Animator animator;
    public RuntimeAnimatorController controller;   // fallback: assigned at startup if the model's Animator has none

    public bool debugLogs = false;

    enum State { Idle, Move, Shoot, Flinch, Stagger, Dead }

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int WalkSpeedId = Animator.StringToHash("WalkSpeed");

    State state = State.Idle;
    CharacterController cc;
    Health health;
    EnemyAudio audioFx;
    Transform target;
    Health targetHealth;
    CharacterController targetCc;
    Transform nockBone;

    string currentAnim;
    Vector3 desiredMove;
    Vector3 knockback;
    float vertical;
    float stateTime;
    float cooldown;
    float nextFlinch;
    float flash;
    float deadTime;
    bool released;
    Vector3 lastTargetPos;
    Vector3 targetVel;
    Renderer[] renderers;
    MaterialPropertyBlock block;
    Vector3 modelBasePos;
    Transform modelRoot;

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
            nockBone = FindDeep(animator.transform, "Nock");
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
        FirstPersonMotor motor = FindFirstObjectByType<FirstPersonMotor>();
        if (motor != null)
        {
            target = motor.transform;
            targetHealth = motor.GetComponent<Health>();
            targetCc = motor.GetComponent<CharacterController>();
            lastTargetPos = target.position;
        }
        cooldown = Random.Range(cooldownRange.x, cooldownRange.y) * 0.5f;
        Play("Idle", 0f, true);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        stateTime += dt;
        cooldown -= dt;
        UpdateFlash(dt);

        if (target != null && dt > 0f)
        {
            Vector3 v = (target.position - lastTargetPos) / dt;
            targetVel = Vector3.Lerp(targetVel, v, 0.2f);
            lastTargetPos = target.position;
        }

        desiredMove = Vector3.zero;

        switch (state)
        {
            case State.Idle: UpdateIdle(); break;
            case State.Move: UpdateMove(dt); break;
            case State.Shoot: UpdateShoot(dt); break;
            case State.Flinch:
                if (stateTime >= flinchTime) SetState(State.Move);
                break;
            case State.Stagger:
                if (stateTime >= staggerTime)
                {
                    if (animator != null) animator.speed = 1f;
                    SetState(State.Move);
                }
                break;
            case State.Dead:
                UpdateDead(dt);
                return;
        }

        ApplyMotion(dt);
    }

    // ---------------------------------------------------------------- states

    void UpdateIdle()
    {
        Play("Idle", 0.2f);
        if (TargetAlive && Flat().magnitude < aggroRange) SetState(State.Move);
    }

    void UpdateMove(float dt)
    {
        if (!TargetAlive) { SetState(State.Idle); return; }

        Vector3 d = Flat();
        float dist = d.magnitude;
        if (dist > loseRange) { SetState(State.Idle); return; }

        Face(d, dt, 1f);
        bool los = HasLineOfSight();

        if (cooldown <= 0f && los && dist <= maxShootRange && dist > 2.5f && Vector3.Angle(transform.forward, d) < 25f)
        {
            StartShoot();
            return;
        }

        if (dist < retreatDistance)
        {
            desiredMove = -transform.forward * retreatSpeed;
            if (animator != null) animator.SetFloat(WalkSpeedId, -retreatSpeed / Mathf.Max(0.1f, nativeWalkSpeed));
            Play("Walk", 0.18f);
        }
        else if (dist > preferredMax || !los)
        {
            desiredMove = transform.forward * moveSpeed;
            if (animator != null) animator.SetFloat(WalkSpeedId, moveSpeed / Mathf.Max(0.1f, nativeWalkSpeed));
            Play("Walk", 0.18f);
        }
        else
        {
            Play("Idle", 0.2f);
        }
    }

    void StartShoot()
    {
        released = false;
        SetState(State.Shoot);
        Sfx.Play("bow_draw", transform.position + Vector3.up * 1.3f, 0.6f, 0.95f, 0.05f, 40f);
        if (audioFx != null) audioFx.Say("attack", 0.55f, 40f);
        if (animator != null) animator.speed = animSpeed;
        Play("Shoot", 0.1f, true);
        if (debugLogs) Debug.Log("[" + name + "] draw");
    }

    void UpdateShoot(float dt)
    {
        float t = stateTime;
        if (TargetAlive && t < releaseTime - stopAimBeforeRelease) Face(Flat(), dt, 0.9f);

        if (!released && t >= releaseTime)
        {
            released = true;
            Release();
        }

        if (t >= shootDuration)
        {
            if (animator != null) animator.speed = 1f;
            cooldown = Random.Range(cooldownRange.x, cooldownRange.y);
            SetState(State.Move);
        }
    }

    void Release()
    {
        if (arrowPrefab == null || !TargetAlive) return;

        Vector3 origin = nockBone != null ? nockBone.position : transform.position + Vector3.up * 1.4f + transform.forward * 0.5f;
        Vector3 chest = target.position + Vector3.up * (targetCc != null ? targetCc.center.y + targetCc.height * 0.1f : 1.1f);
        Vector3 flatVel = new Vector3(targetVel.x, 0f, targetVel.z);

        float dist = Vector3.Distance(origin, chest);
        float flight = dist / arrowSpeed;
        Vector3 aim = chest + flatVel * flight * leadFactor;
        flight = Vector3.Distance(origin, aim) / arrowSpeed;
        aim.y += 0.5f * 9.8f * flight * flight;                // compensate the arrow's drop

        Vector3 dir = (aim - origin).normalized;
        dir = Quaternion.Euler(Random.Range(-spreadDegrees, spreadDegrees), Random.Range(-spreadDegrees, spreadDegrees), 0f) * dir;

        Sfx.Play("bow_loose", transform.position + Vector3.up * 1.3f, 0.85f, 1.05f, 0.06f, 55f);
            ArrowProjectile arrow = Instantiate(arrowPrefab);
        arrow.knockback = arrowKnockback;
        arrow.Launch(origin, dir, arrowSpeed, arrowDamage, false, transform);
        if (debugLogs) Debug.Log("[" + name + "] released");
    }

    bool HasLineOfSight()
    {
        if (target == null) return false;
        Vector3 from = transform.position + Vector3.up * 1.5f;
        Vector3 to = target.position + Vector3.up * 1.1f;
        Vector3 d = to - from;
        RaycastHit[] hits = Physics.RaycastAll(from, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit h in hits)
        {
            if (h.collider.transform.IsChildOf(transform) || h.collider.transform.IsChildOf(target)) continue;
            if (h.collider.GetComponentInParent<Health>() != null) continue;   // other creatures don't block
            if (h.collider.GetComponentInParent<ArrowProjectile>() != null) continue;
            return false;
        }
        return true;
    }

    void UpdateDead(float dt)
    {
        deadTime += dt;
        if (modelRoot == null) return;
        float sink = Mathf.Clamp01((deadTime - (corpseTime - 2.5f)) / 2.5f);
        modelRoot.localPosition = modelBasePos + Vector3.down * (sink * 0.7f);
    }

    void SetState(State s)
    {
        state = s;
        stateTime = 0f;
    }

    // ---------------------------------------------------------------- reactions

    void HandleDamaged(float amount, Vector3 from, float kb)
    {
        flash = 0.12f;

        Vector3 away = transform.position - from;
        away.y = 0f;
        away = away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;
        knockback += away * kb;

        bool heavy = amount >= staggerDamage;
        Vector3 chest = transform.position + Vector3.up * (cc != null ? cc.height * 0.62f : 1f);
        CombatFx.HitBurst(chest, away, heavy);

        if (state == State.Dead) return;
        if (state == State.Idle) SetState(State.Move);

        if (heavy)
        {
            if (animator != null) animator.speed = staggerAnimSpeed;
            SetState(State.Stagger);
            Play("Stagger", 0.05f, true);
        }
        else if (state != State.Stagger && Time.time >= nextFlinch)
        {
            // a flinch interrupts a draw (the shot is lost), which is the reward for hitting an archer mid-aim
            nextFlinch = Time.time + flinchCooldown;
            if (animator != null) animator.speed = 1f;
            SetState(State.Flinch);
            Play("Hit", 0.04f, true);
            cooldown = Mathf.Max(cooldown, 0.7f);
        }
    }

    void HandleDied()
    {
        if (animator != null) animator.speed = 1f;
        SetState(State.Dead);
        deadTime = 0f;
        Play("Death", 0.06f, true);
        cc.enabled = false;
        Destroy(gameObject, corpseTime);
    }

    // ---------------------------------------------------------------- helpers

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

    void Face(Vector3 d, float dt, float turnMultiplier)
    {
        if (d.sqrMagnitude < 0.0001f) return;
        Quaternion want = Quaternion.LookRotation(d.normalized, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * turnMultiplier * dt);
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
            if (flash > 0f)
            {
                block.SetColor(BaseColorId, new Color(1f, 0.45f, 0.35f));
                renderers[i].SetPropertyBlock(block);
            }
            else
            {
                renderers[i].SetPropertyBlock(null);
            }
        }
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform r = FindDeep(root.GetChild(i), name);
            if (r != null) return r;
        }
        return null;
    }
}
