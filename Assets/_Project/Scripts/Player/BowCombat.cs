using UnityEngine;
using UnityEngine.InputSystem;

// Bow.
//  Left click  : hold to draw, release to shoot. The longer you draw (up to drawTime) the more damage and speed.
//  Right click : POWER SHOT. Hold to overdraw (you cannot move while doing it), wind gathers around the
//                arrow; release for a big hit that pierces several enemies, shoves them back, and carries
//                the wind vortex with the arrow. Releasing too early cancels.
// The string and nocked arrow are animated by the bow model's own Animator (Bow_Idle / Bow_Draw /
// Bow_Overdraw / Bow_Loose); the bow's position in front of the camera is driven here.
public class BowCombat : MonoBehaviour, IWeaponBusy
{
    [Header("References")]
    public Transform holder;               // moved in front of the camera
    public Animator bowAnimator;           // on the bow model (string / arrow)
    public Transform cameraTransform;
    public ArrowProjectile arrowPrefab;

    [Header("Normal shot (left click, hold + release)")]
    public float drawTime = 0.70f;
    public float minDraw = 0.10f;
    public float damageMin = 14f;
    public float damageMax = 46f;
    public float speedMin = 38f;
    public float speedMax = 68f;
    public float arrowKnockback = 3.5f;
    public float cooldown = 0.18f;

    [Header("Power shot (right click, hold + release)")]
    public float powerTime = 1.15f;
    public float powerMinHold = 0.50f;
    public float powerDamageMin = 70f;
    public float powerDamageMax = 115f;
    public float powerSpeed = 84f;
    public int powerPierce = 4;
    public float powerKnockback = 8f;
    public float powerCooldown = 0.45f;

    [Header("Feel")]
    public float recoverTime = 0.28f;
    public float zoomNormal = 0.08f;          // fraction of FOV removed at full draw
    public float zoomPower = 0.22f;
    public Vector3 idlePosition = new Vector3(-0.30f, -0.17f, 0.52f);
    public Vector3 idleEuler = new Vector3(-6f, 14f, 8f);
    public Vector3 drawPosition = new Vector3(-0.075f, -0.07f, 0.66f);
    public Vector3 drawEuler = new Vector3(0f, 1.5f, 0f);
    public float drawClipSeconds = 0.667f;    // length of the draw part of Bow_Draw
    public float overdrawClipSeconds = 1.167f; // whole Bow_Overdraw clip up to its hold

    public bool debugLogs = false;

    enum State { Idle, Draw, Power, Recover }
    State state = State.Idle;
    float stateTime;
    float wait;
    float charge01;
    FirstPersonMotor motor;
    float fovScale = 1f;
    Vector3 kick;
    Vector3 holderPos;
    Vector3 holderEuler;
    float recoil;
    Transform arrowBone;
    Health ownHealth;
    ParticleSystem gather;
    AudioSource windLoop;
    void StopWind() { if (windLoop != null) { Sfx.StopLoop(windLoop, 0.12f); windLoop = null; } }

    public bool IsBusy => state != State.Idle;

    void Awake()
    {
        ownHealth = GetComponent<Health>();
        motor = GetComponent<FirstPersonMotor>();
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
        if (bowAnimator != null) arrowBone = FindDeep(bowAnimator.transform, "Arrow");
    }

    void OnEnable()
    {
        state = State.Idle;
        wait = 0.15f;
        holderPos = idlePosition;
        holderEuler = idleEuler;
        fovScale = 1f;
        if (bowAnimator != null) { bowAnimator.speed = 1f; bowAnimator.Play("Idle", 0, 0f); }
        ArrowProjectile.PlayerArrowHit += OnArrowHit;
    }

    void OnDisable()
    {
        ArrowProjectile.PlayerArrowHit -= OnArrowHit;
        StopGather();
        if (motor != null) { motor.lockMovement = false; motor.fovScale = 1f; }
        state = State.Idle;
    }

    void Update()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return;
        if (ownHealth != null && ownHealth.IsDead)
        {
            if (state != State.Idle) { StopGather(); state = State.Idle; }
            if (motor != null) { motor.lockMovement = false; motor.fovScale = 1f; }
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
                    if (mouse.rightButton.wasPressedThisFrame) BeginPower();
                    else if (mouse.leftButton.wasPressedThisFrame) BeginDraw();
                }
                break;

            case State.Draw:
                charge01 = Mathf.Clamp01(stateTime / drawTime);
                if (!mouse.leftButton.isPressed)
                {
                    if (stateTime >= minDraw)
                    {
                        float k = Mathf.SmoothStep(0f, 1f, charge01);
                        Fire(Mathf.Lerp(damageMin, damageMax, k), Mathf.Lerp(speedMin, speedMax, k), false, 0.5f + k);
                    }
                    else Cancel();
                }
                break;

            case State.Power:
                charge01 = Mathf.Clamp01(stateTime / powerTime);
                WindFx.SetRate(gather, Mathf.Lerp(0f, 190f, charge01 * charge01));
                if (!mouse.rightButton.isPressed)
                {
                    if (stateTime >= powerMinHold)
                    {
                        float k = Mathf.SmoothStep(0f, 1f, charge01);
                        Fire(Mathf.Lerp(powerDamageMin, powerDamageMax, k), powerSpeed, true, 2.2f);
                    }
                    else Cancel();
                }
                break;

            case State.Recover:
                charge01 = 0f;
                if (stateTime >= recoverTime) { state = State.Idle; stateTime = 0f; }
                break;
        }

        if (motor != null) motor.lockMovement = state == State.Power;

        UpdateHolder(dt);
        UpdateZoom(dt);
    }

    void LateUpdate()
    {
        if (cameraTransform == null) return;
        kick = Vector3.Lerp(kick, Vector3.zero, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
        if (kick.sqrMagnitude > 0.0001f)
            cameraTransform.localRotation *= Quaternion.Euler(kick.x, kick.y, kick.z);
    }

    // ------------------------------------------------------------------ actions

    void BeginDraw()
    {
        state = State.Draw;
        stateTime = 0f;
        if (bowAnimator != null)
        {
            bowAnimator.speed = drawClipSeconds / drawTime;
            bowAnimator.Play("Draw", 0, 0f);
            Sfx.Play2D("bow_draw", 0.85f, drawClipSeconds / Mathf.Max(0.1f, drawTime) * 0.75f / 0.667f, 0.04f);
        }
    }

    void BeginPower()
    {
        state = State.Power;
        stateTime = 0f;
        if (bowAnimator != null)
        {
            bowAnimator.speed = overdrawClipSeconds / powerTime;
            bowAnimator.Play("Overdraw", 0, 0f);
        }
        StopGather();
        if (arrowBone != null) gather = WindFx.CreateGather(arrowBone);
        Sfx.Play2D("bow_overdraw", 0.9f, 1f, 0.03f);
        windLoop = Sfx.Loop("wind_charge", transform, 0.55f, 10f, false);
    }

    void StopGather()
    {
        StopWind();
        if (gather == null) return;
        gather.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Destroy(gather.gameObject, 0.6f);
        gather = null;
    }

    void Cancel()
    {
        Sfx.Play2D("bow_relax", 0.8f);
        StopGather();
        state = State.Recover;
        stateTime = recoverTime * 0.5f;
        if (bowAnimator != null)
        {
            bowAnimator.speed = 1f;
            bowAnimator.CrossFadeInFixedTime("Idle", 0.12f);
        }
    }

    void Fire(float damage, float speed, bool power, float shake)
    {
        if (arrowPrefab != null && cameraTransform != null)
        {
            Vector3 origin = arrowBone != null ? arrowBone.position : cameraTransform.position + cameraTransform.forward * 0.6f;
            // converge on whatever the crosshair is on (skip anything very close or our own body)
            Vector3 target = cameraTransform.position + cameraTransform.forward * 120f;
            RaycastHit[] hits = Physics.RaycastAll(cameraTransform.position, cameraTransform.forward, 120f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (RaycastHit h in hits)
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.distance < 1.2f || h.distance >= best) continue;
                best = h.distance;
                target = h.point;
            }
            Vector3 dir = (target - origin);
            if (dir.sqrMagnitude < 4f) dir = cameraTransform.forward;
            dir.Normalize();

            ArrowProjectile arrow = Instantiate(arrowPrefab);
            arrow.knockback = arrowKnockback;
            arrow.Launch(origin, dir, speed, damage, true, transform);
            if (power)
            {
                arrow.MakePower(powerPierce, powerKnockback);
                WindFx.ReleaseBurst(origin + dir * 0.5f, dir);
            }
        }

        StopGather();
        if (bowAnimator != null)
        {
            bowAnimator.speed = 1f;
            bowAnimator.Play("Loose", 0, 0f);
            Sfx.Play2D(power ? "bow_power" : "bow_loose", power ? 1f : Mathf.Lerp(0.6f, 0.95f, damage / damageMax), 1f, 0.05f);
        }

        kick += new Vector3(-0.9f * shake, Random.Range(-0.25f, 0.25f) * shake, Random.Range(-0.5f, 0.5f) * shake);
        recoil = power ? 1.6f : 1f;
        state = State.Recover;
        stateTime = 0f;
        wait = power ? powerCooldown : cooldown;
        if (debugLogs) Debug.Log("[BowCombat] fired " + (power ? "POWER " : "") + "dmg=" + damage + " speed=" + speed);
    }

    void OnArrowHit(Health target, Vector3 point, bool killed)
    {
        kick += new Vector3(killed ? -1.2f : -0.5f, 0f, 0f);
    }

    // ------------------------------------------------------------------ visuals

    void UpdateHolder(float dt)
    {
        if (holder == null) return;
        bool drawing = state == State.Draw || state == State.Power;
        float pull = drawing ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(charge01 * (state == State.Power ? 1.9f : 1.6f))) : 0f;
        Vector3 wantPos = Vector3.Lerp(idlePosition, drawPosition, pull);
        Vector3 wantEuler = Vector3.Lerp(idleEuler, drawEuler, pull);

        // tremble at full draw, stronger on the overdraw
        if (drawing && charge01 >= 1f)
        {
            float t = Time.time;
            float amp = state == State.Power ? 2.2f : 1f;
            wantPos += new Vector3(Mathf.Sin(t * 31f), Mathf.Sin(t * 27f + 1f), 0f) * 0.0016f * amp;
            wantEuler += new Vector3(Mathf.Sin(t * 23f), Mathf.Sin(t * 29f), 0f) * 0.12f * amp;
        }
        else if (state == State.Power)
        {
            float t = Time.time;
            wantEuler += new Vector3(Mathf.Sin(t * 19f), Mathf.Sin(t * 23f), 0f) * 0.1f * charge01;
        }

        if (state == State.Idle)
        {
            float t = Time.time;
            wantPos += new Vector3(Mathf.Sin(t * 1.1f) * 0.004f, Mathf.Sin(t * 1.7f) * 0.004f, 0f);
        }

        recoil = Mathf.MoveTowards(recoil, 0f, dt * 5f);
        wantPos += new Vector3(0f, 0.01f, -0.06f) * recoil;
        wantEuler += new Vector3(-7f, 0f, 0f) * recoil;

        float k = 1f - Mathf.Exp(-(drawing ? 18f : 12f) * dt);
        holderPos = Vector3.Lerp(holderPos, wantPos, k);
        holderEuler = Vector3.Lerp(holderEuler, wantEuler, k);
        holder.localPosition = holderPos;
        holder.localRotation = Quaternion.Euler(holderEuler);
    }

    void UpdateZoom(float dt)
    {
        if (motor == null) return;
        float zoom = state == State.Power ? zoomPower * charge01 : state == State.Draw ? zoomNormal * charge01 : 0f;
        fovScale = Mathf.Lerp(fovScale, 1f - zoom, 1f - Mathf.Exp(-10f * dt));
        motor.fovScale = fovScale;
    }

    void OnGUI()
    {
        if ((state != State.Draw && state != State.Power) || charge01 <= 0.02f) return;
        bool power = state == State.Power;
        float w = power ? 150f : 110f, h = 5f;
        float x = Screen.width * 0.5f - w * 0.5f;
        float y = Screen.height * 0.5f + 46f;
        GUI.color = new Color(0f, 0f, 0f, 0.45f);
        GUI.DrawTexture(new Rect(x - 1f, y - 1f, w + 2f, h + 2f), Texture2D.whiteTexture);
        if (power)
            GUI.color = charge01 >= 1f ? new Color(0.8f, 0.96f, 1f, 0.98f) : new Color(0.55f, 0.82f, 1f, 0.9f);
        else
            GUI.color = charge01 >= 1f ? new Color(1f, 0.85f, 0.4f, 0.95f) : new Color(1f, 0.6f, 0.2f, 0.85f);
        GUI.DrawTexture(new Rect(x, y, w * charge01, h), Texture2D.whiteTexture);
        if (power)
        {
            // marks where the power shot becomes available
            GUI.color = new Color(1f, 1f, 1f, 0.8f);
            GUI.DrawTexture(new Rect(x + w * (powerMinHold / powerTime), y - 2f, 2f, h + 4f), Texture2D.whiteTexture);
        }
        GUI.color = Color.white;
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
