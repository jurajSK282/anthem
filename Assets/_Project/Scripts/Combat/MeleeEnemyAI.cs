using UnityEngine;

// Melee enemy brain (goblin, skeleton, ...). Plays real animation clips from an Animator whose states
// have no transitions: this script drives everything with CrossFadeInFixedTime so the timing is exact.
//
//  Idle -> (player in aggroRange) -> Chase -> (in range) -> Attack -> Chase ...
//  Light hits flinch the enemy (with a cooldown so it can't be stun-locked); attacks in progress have
//  "hyper armour" against light hits. Heavy hits (>= staggerDamage) always interrupt with a stagger.
//
// Telegraph: the enemy tracks the player during the wind-up, then stops turning just before the impact
// frame, so a well-timed dash (Q) or side-step avoids the hit.
[RequireComponent(typeof(CharacterController), typeof(Health))]
public class MeleeEnemyAI : MonoBehaviour
{
    [System.Serializable]
    public class AttackDef
    {
        public string state = "Attack";     // Animator state name
        public float damage = 12f;
        public float range = 1.8f;          // starts the attack when closer than this
        public float reach = 2.3f;          // the strike still connects up to this distance
        public float arc = 80f;             // half-angle (degrees) the strike covers in front
        public float duration = 1.6f;       // seconds, whole animation (already divided by speed)
        public float impactTime = 0.8f;     // seconds into the animation when damage lands
        public float lungeSpeed = 3f;       // forward burst around the impact
        public float cooldown = 0.6f;       // pause after the attack before the next one
        public float weight = 1f;           // random pick weight
        public float animSpeed = 1f;
        public float trackStopBeforeImpact = 0.22f;
    }

    [Header("Senses")]
    public float aggroRange = 14f;
    public float loseRange = 28f;

    [Header("Movement")]
    public float moveSpeed = 3.3f;
    public float nativeWalkSpeed = 2.1f;    // ground speed the Walk clip was authored for (foot sync)
    public float turnSpeed = 380f;
    public float gravity = 25f;

    [Header("Attacks")]
    public AttackDef[] attacks;

    [Header("Reactions")]
    public float staggerDamage = 30f;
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

    enum State { Idle, Chase, Attack, Flinch, Stagger, Dead }

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int WalkSpeedId = Animator.StringToHash("WalkSpeed");

    State state = State.Idle;
    CharacterController cc;
    Health health;
    EnemyAudio audioFx;
    Transform target;
    Health targetHealth;

    AttackDef current;
    AttackDef next;
    string currentAnim;
    Vector3 desiredMove;
    Vector3 knockback;
    float vertical;
    float stateTime;
    float cooldown;
    float nextFlinch;
    float flash;
    float deadTime;
    bool struck;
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
        }
        next = PickAttack();
        Play("Idle", 0f, true);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        stateTime += dt;
        cooldown -= dt;
        UpdateFlash(dt);

        desiredMove = Vector3.zero;

        switch (state)
        {
            case State.Idle: UpdateIdle(); break;
            case State.Chase: UpdateChase(dt); break;
            case State.Attack: UpdateAttack(dt); break;
            case State.Flinch:
                if (stateTime >= flinchTime) SetState(State.Chase);
                break;
            case State.Stagger:
                if (stateTime >= staggerTime)
                {
                    if (animator != null) animator.speed = 1f;
                    SetState(State.Chase);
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
        if (TargetAlive && Flat().magnitude < aggroRange) SetState(State.Chase);
    }

    void UpdateChase(float dt)
    {
        if (!TargetAlive)
        {
            SetState(State.Idle);
            return;
        }

        Vector3 d = Flat();
        float dist = d.magnitude;
        if (dist > loseRange)
        {
            SetState(State.Idle);
            return;
        }

        Face(d, dt, 1f);

        if (next == null) next = PickAttack();

        if (next != null && dist <= next.range && cooldown <= 0f && Vector3.Angle(transform.forward, d) < 40f)
        {
            StartAttack(next);
            return;
        }

        float stopDist = next != null ? next.range * 0.7f : 1.2f;
        if (dist > stopDist)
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

    void StartAttack(AttackDef a)
    {
        current = a;
        struck = false;
        SetState(State.Attack);
        if (animator != null) animator.speed = a.animSpeed;
        Play(a.state, 0.08f, true);
        if (audioFx != null) audioFx.Attack(Mathf.Max(0f, a.impactTime / Mathf.Max(0.1f, a.animSpeed) - 0.3f));
        if (debugLogs) Debug.Log("[" + name + "] attack " + a.state);
    }

    void UpdateAttack(float dt)
    {
        AttackDef a = current;
        float t = stateTime;

        // keeps turning toward the player during the wind-up, then commits just before the hit
        if (TargetAlive && t < a.impactTime - a.trackStopBeforeImpact) Face(Flat(), dt, 0.6f);

        // forward lunge around the impact frame
        if (t > a.impactTime - 0.15f && t < a.impactTime + 0.12f)
            desiredMove = transform.forward * a.lungeSpeed;

        if (!struck && t >= a.impactTime)
        {
            struck = true;
            Strike(a);
        }

        if (t >= a.duration)
        {
            if (animator != null) animator.speed = 1f;
            cooldown = a.cooldown;
            next = PickAttack();
            SetState(State.Chase);
        }
    }

    void Strike(AttackDef a)
    {
        if (!TargetAlive || targetHealth == null) return;
        Vector3 d = Flat();
        if (d.magnitude <= a.reach && Vector3.Angle(transform.forward, d) < a.arc)
            targetHealth.TakeDamage(a.damage, transform.position, 0f);
    }

    AttackDef PickAttack()
    {
        if (attacks == null || attacks.Length == 0) return null;
        float total = 0f;
        foreach (AttackDef a in attacks) total += Mathf.Max(0.0001f, a.weight);
        float r = Random.value * total;
        foreach (AttackDef a in attacks)
        {
            r -= Mathf.Max(0.0001f, a.weight);
            if (r <= 0f) return a;
        }
        return attacks[attacks.Length - 1];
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
        knockback += away * kb * (state == State.Attack ? 0.4f : 1f);

        bool heavy = amount >= staggerDamage;
        Vector3 chest = transform.position + Vector3.up * (cc != null ? cc.height * 0.62f : 1f);
        CombatFx.HitBurst(chest, away, heavy);

        if (state == State.Dead) return;
        if (state == State.Idle) SetState(State.Chase);

        if (heavy)
        {
            if (animator != null) animator.speed = staggerAnimSpeed;
            SetState(State.Stagger);
            Play("Stagger", 0.05f, true);
        }
        else if ((state == State.Chase || state == State.Idle || state == State.Flinch) && Time.time >= nextFlinch)
        {
            nextFlinch = Time.time + flinchCooldown;
            SetState(State.Flinch);
            Play("Hit", 0.04f, true);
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
}
