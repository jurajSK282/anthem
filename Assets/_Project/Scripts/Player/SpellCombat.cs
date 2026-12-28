using UnityEngine;
using UnityEngine.InputSystem;

// Fire magic (key 3).
//  Left click  : quick fireball (hold to keep casting). Cheap.
//  Right click : hold to charge a big fireball (bigger the longer you hold), release to throw. Expensive,
//                big explosion that shoves enemies back. You can still walk while charging, a bit slower zoomed.
// Both cost mana (ManaPool). The hand and the flame in it are built here in code.
public class SpellCombat : MonoBehaviour, IWeaponBusy
{
    [Header("References")]
    public Transform slotRoot;             // Slot_Spell (the hand is created under it)
    public Transform cameraTransform;

    [Header("Quick fireball (left click)")]
    public float quickCost = 10f;
    public float quickWindup = 0.20f;
    public float quickRecover = 0.22f;
    public float quickDamage = 26f;
    public float quickRadius = 2.1f;
    public float quickSpeed = 32f;
    public float quickSize = 0.9f;
    public float quickKnockback = 5f;

    [Header("Big fireball (right click, hold + release)")]
    public float bigCostMin = 26f;
    public float bigCostMax = 40f;
    public float chargeTime = 1.05f;
    public float chargeMinHold = 0.35f;
    public float bigDamageMin = 60f;
    public float bigDamageMax = 105f;
    public float bigRadiusMin = 3.4f;
    public float bigRadiusMax = 5.6f;
    public float bigSpeed = 21f;
    public float bigSizeMin = 1.6f;
    public float bigSizeMax = 2.5f;
    public float bigKnockback = 13f;
    public float bigRecover = 0.45f;
    public float chargeMoveScale = 0.55f;   // not used for locking: just zoom, walking stays allowed

    [Header("Look")]
    public Color core = new Color(1f, 0.88f, 0.5f);
    public Color glow = new Color(1f, 0.38f, 0.06f);
    public float zoomCharge = 0.12f;
    public Vector3 idlePos = new Vector3(0.27f, -0.25f, 0.48f);
    public Vector3 idleEuler = new Vector3(-14f, -8f, 0f);
    public Vector3 pullPos = new Vector3(0.22f, -0.27f, 0.36f);
    public Vector3 pullEuler = new Vector3(-28f, -4f, 6f);
    public Vector3 throwPos = new Vector3(0.14f, -0.16f, 0.66f);
    public Vector3 throwEuler = new Vector3(4f, 2f, 0f);

    public bool debugLogs = false;

    enum State { Idle, Quick, Charge, Recover }
    State state = State.Idle;
    float stateTime, wait, charge01, recoverFor;
    bool quickReleased;

    Transform holder, orb;
    ParticleSystem flame, flame2;
    Light orbLight;
    ManaPool mana;
    FirstPersonMotor motor;
    Health ownHealth;
    Vector3 holderPos, holderEuler, kick;
    float fovScale = 1f;
    float recoil;
    float orbSize;

    public bool IsBusy => state != State.Idle;

    void Awake()
    {
        mana = GetComponent<ManaPool>();
        motor = GetComponent<FirstPersonMotor>();
        ownHealth = GetComponent<Health>();
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
        BuildHand();
    }

    void OnEnable()
    {
        state = State.Idle;
        wait = 0.15f;
        holderPos = idlePos; holderEuler = idleEuler;
        fovScale = 1f; orbSize = 0f;
        Fireball.PlayerHit += OnFireballHit;
        Fireball.Exploded += OnExploded;
    }

    void OnDisable()
    {
        Fireball.PlayerHit -= OnFireballHit;
        Fireball.Exploded -= OnExploded;
        if (motor != null) motor.fovScale = 1f;
        state = State.Idle;
    }

    // ------------------------------------------------------------------ input

    void Update()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return;
        if (ownHealth != null && ownHealth.IsDead)
        {
            state = State.Idle;
            if (motor != null) motor.fovScale = 1f;
            return;
        }

        float dt = Time.deltaTime;
        stateTime += dt;
        wait -= dt;
        if (Cursor.lockState != CursorLockMode.Locked) return;

        switch (state)
        {
            case State.Idle:
                charge01 = 0f;
                if (wait <= 0f)
                {
                    if (mouse.rightButton.wasPressedThisFrame)
                    {
                        if (mana != null && !mana.Has(bigCostMin)) mana.Denied();
                        else { state = State.Charge; stateTime = 0f; }
                    }
                    else if (mouse.leftButton.isPressed)
                    {
                        if (mana != null && !mana.Has(quickCost)) { if (mouse.leftButton.wasPressedThisFrame) mana.Denied(); }
                        else { state = State.Quick; stateTime = 0f; quickReleased = false; }
                    }
                }
                break;

            case State.Quick:
                if (!quickReleased && stateTime >= quickWindup)
                {
                    quickReleased = true;
                    if (mana == null || mana.TrySpend(quickCost))
                        Throw(quickDamage, quickRadius, quickSpeed, quickSize, quickKnockback, 0.8f);
                }
                if (stateTime >= quickWindup + quickRecover) { state = State.Idle; wait = 0.02f; }
                break;

            case State.Charge:
                charge01 = Mathf.Clamp01(stateTime / chargeTime);
                if (!mouse.rightButton.isPressed)
                {
                    if (stateTime >= chargeMinHold)
                    {
                        float k = Mathf.SmoothStep(0f, 1f, charge01);
                        float cost = Mathf.Lerp(bigCostMin, bigCostMax, k);
                        if (mana == null || mana.TrySpend(Mathf.Min(cost, mana.Current)))
                        {
                            Throw(Mathf.Lerp(bigDamageMin, bigDamageMax, k), Mathf.Lerp(bigRadiusMin, bigRadiusMax, k), bigSpeed,
                                  Mathf.Lerp(bigSizeMin, bigSizeMax, k), bigKnockback, 2.2f);
                            recoverFor = bigRecover;
                            state = State.Recover; stateTime = 0f;
                        }
                        else { state = State.Idle; }
                    }
                    else { state = State.Idle; wait = 0.1f; }
                }
                break;

            case State.Recover:
                charge01 = 0f;
                if (stateTime >= recoverFor) { state = State.Idle; wait = 0.05f; }
                break;
        }

        UpdateHand(dt);
        UpdateZoom(dt);
    }

    void LateUpdate()
    {
        if (cameraTransform == null) return;
        kick = Vector3.Lerp(kick, Vector3.zero, 1f - Mathf.Exp(-11f * Time.unscaledDeltaTime));
        if (kick.sqrMagnitude > 0.0001f) cameraTransform.localRotation *= Quaternion.Euler(kick.x, kick.y, kick.z);
    }

    // ------------------------------------------------------------------ casting

    void Throw(float damage, float radius, float speed, float size, float knockback, float shake)
    {
        if (cameraTransform == null) return;
        Vector3 origin = orb != null ? orb.position : cameraTransform.position + cameraTransform.forward * 0.6f;
        Vector3 target = cameraTransform.position + cameraTransform.forward * 120f;
        RaycastHit[] hits = Physics.RaycastAll(cameraTransform.position, cameraTransform.forward, 120f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (RaycastHit h in hits)
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.collider.GetComponentInParent<Fireball>() != null || h.collider.GetComponentInParent<ArrowProjectile>() != null) continue;
            if (h.distance < 1.2f || h.distance >= best) continue;
            best = h.distance; target = h.point;
        }
        Vector3 dir = target - origin;
        if (dir.sqrMagnitude < 4f) dir = cameraTransform.forward;
        dir.Normalize();

        Sfx.Play2D(size > 1.4f ? "spell_cast_big" : "spell_cast", size > 1.4f ? 1f : 0.85f, 1f, 0.06f);
        Fireball.Spawn(origin, dir, speed, damage, radius, knockback, size, true, transform, core, glow);
        kick += new Vector3(-1.0f * shake, Random.Range(-0.3f, 0.3f) * shake, Random.Range(-0.4f, 0.4f) * shake);
        recoil = shake;
        if (debugLogs) Debug.Log("[SpellCombat] fireball dmg=" + damage + " radius=" + radius + " size=" + size);
    }

    void OnFireballHit(Health h, bool killed) { kick += new Vector3(killed ? -1.0f : -0.4f, 0f, 0f); }

    void OnExploded(Vector3 pos, float radius, bool fromPlayer)
    {
        if (cameraTransform == null) return;
        float d = Vector3.Distance(cameraTransform.position, pos);
        float k = Mathf.Clamp01(1f - d / (radius * 5f)) * (fromPlayer ? 0.5f : 1f);
        kick += new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), Random.Range(-1f, 1f)) * (radius * 0.35f * k);
    }

    // ------------------------------------------------------------------ hand

    void UpdateHand(float dt)
    {
        if (holder == null) return;
        Vector3 wantPos = idlePos, wantEuler = idleEuler;
        float wantOrb = 0.18f;   // a faint ember always burns in the palm
        float t = Time.time;

        switch (state)
        {
            case State.Idle:
                wantPos += new Vector3(Mathf.Sin(t * 1.1f) * 0.004f, Mathf.Sin(t * 1.6f) * 0.005f, 0f);
                break;
            case State.Quick:
            {
                float k = Mathf.Clamp01(stateTime / quickWindup);
                if (!quickReleased) { wantPos = Vector3.Lerp(idlePos, pullPos, k); wantEuler = Vector3.Lerp(idleEuler, pullEuler, k); wantOrb = Mathf.Lerp(0.2f, 0.9f, k); }
                else { wantPos = throwPos; wantEuler = throwEuler; wantOrb = 0.15f; }
                break;
            }
            case State.Charge:
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(charge01 * 2f));
                wantPos = Vector3.Lerp(idlePos, pullPos, k);
                wantEuler = Vector3.Lerp(idleEuler, pullEuler, k);
                float shake = charge01 * 0.0045f;
                wantPos += new Vector3(Mathf.Sin(t * 41f), Mathf.Sin(t * 37f + 1f), Mathf.Sin(t * 29f)) * shake;
                wantOrb = Mathf.Lerp(0.3f, 2.1f, charge01);
                break;
            }
            case State.Recover:
                wantPos = Vector3.Lerp(throwPos, idlePos, Mathf.Clamp01(stateTime / recoverFor));
                wantEuler = Vector3.Lerp(throwEuler, idleEuler, Mathf.Clamp01(stateTime / recoverFor));
                wantOrb = 0.1f;
                break;
        }

        recoil = Mathf.MoveTowards(recoil, 0f, dt * 5f);
        wantPos += new Vector3(0f, 0.012f, -0.05f) * recoil;

        float sm = 1f - Mathf.Exp(-(state == State.Quick || state == State.Recover ? 24f : 14f) * dt);
        holderPos = Vector3.Lerp(holderPos, wantPos, sm);
        holderEuler = Vector3.Lerp(holderEuler, wantEuler, sm);
        holder.localPosition = holderPos;
        holder.localRotation = Quaternion.Euler(holderEuler);

        orbSize = Mathf.Lerp(orbSize, wantOrb, 1f - Mathf.Exp(-12f * dt));
        if (orb != null)
        {
            orb.localScale = Vector3.one * Mathf.Max(0.05f, orbSize);
            float flick = 0.9f + Mathf.Sin(t * 33f) * 0.1f;
            if (orbLight != null) { orbLight.intensity = (0.4f + orbSize * 2.4f) * flick; orbLight.range = 2.5f + orbSize * 3f; }
            var em = flame.emission; em.rateOverTime = 20f + orbSize * 60f;
            var em2 = flame2.emission; em2.rateOverTime = 10f + orbSize * 25f;
        }
    }

    void UpdateZoom(float dt)
    {
        if (motor == null) return;
        float zoom = state == State.Charge ? zoomCharge * charge01 : 0f;
        fovScale = Mathf.Lerp(fovScale, 1f - zoom, 1f - Mathf.Exp(-9f * dt));
        motor.fovScale = fovScale;
    }

    void BuildHand()
    {
        if (slotRoot == null || holder != null) return;
        holder = new GameObject("SpellHolder").transform;
        holder.SetParent(slotRoot, false);
        holder.localPosition = idlePos;
        holder.localRotation = Quaternion.Euler(idleEuler);

        Material sleeve = Mat(new Color(0.07f, 0.08f, 0.11f), 0f);
        Material glove = Mat(new Color(0.11f, 0.08f, 0.06f), 0.2f);
        Material trim = Mat(new Color(0.16f, 0.12f, 0.09f), 0.3f);

        // forearm (comes in from below the screen), cuff, palm, fingers curled around the flame
        Part("Forearm", PrimitiveType.Cube, new Vector3(0f, -0.045f, -0.20f), new Vector3(0.095f, 0.085f, 0.46f), new Vector3(6f, 0f, 0f), sleeve);
        Part("Cuff", PrimitiveType.Cube, new Vector3(0f, -0.04f, -0.01f), new Vector3(0.11f, 0.10f, 0.07f), new Vector3(6f, 0f, 0f), trim);
        Part("Palm", PrimitiveType.Cube, new Vector3(0f, -0.03f, 0.065f), new Vector3(0.095f, 0.04f, 0.09f), new Vector3(8f, 0f, 0f), glove);
        for (int i = 0; i < 4; i++)
        {
            float x = -0.035f + i * 0.0235f;
            Part("FingerA" + i, PrimitiveType.Cube, new Vector3(x, -0.012f, 0.13f), new Vector3(0.017f, 0.017f, 0.06f), new Vector3(-18f, 0f, 0f), glove);
            Part("FingerB" + i, PrimitiveType.Cube, new Vector3(x, 0.018f, 0.168f), new Vector3(0.015f, 0.015f, 0.05f), new Vector3(-62f, 0f, 0f), glove);
        }
        Part("Thumb", PrimitiveType.Cube, new Vector3(-0.058f, -0.005f, 0.09f), new Vector3(0.018f, 0.018f, 0.07f), new Vector3(-10f, 28f, 0f), glove);

        GameObject o = new GameObject("Orb");
        orb = o.transform;
        orb.SetParent(holder, false);
        orb.localPosition = new Vector3(0f, 0.045f, 0.125f);
        flame = FxKit.Make(orb, "Flame", 0.17f, 0.32f, 40f, 0.18f, core, new Color(glow.r, glow.g, glow.b, 0f), 0.025f, true);
        flame2 = FxKit.Make(orb, "Core", 0.10f, 0.25f, 18f, 0.05f, Color.white, new Color(core.r, core.g, core.b, 0f), 0.012f, true);
        var l = new GameObject("Light");
        l.transform.SetParent(orb, false);
        orbLight = l.AddComponent<Light>();
        orbLight.type = LightType.Point; orbLight.color = glow; orbLight.range = 3f; orbLight.intensity = 1f;
        orbLight.shadows = LightShadows.None;
    }

    void Part(string n, PrimitiveType type, Vector3 pos, Vector3 scale, Vector3 euler, Material m)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = n;
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(holder, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.transform.localRotation = Quaternion.Euler(euler);
        Renderer r = g.GetComponent<Renderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    static Material Mat(Color c, float smooth)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        Material m = new Material(sh);
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", 0f);
        return m;
    }
}
