using UnityEngine;

// The player's own body sounds (footsteps, jump, landing, dash, pain, death, heartbeat at low health) plus the
// ambience of the forest. Added automatically at scene start by AudioBootstrap.
[RequireComponent(typeof(CharacterController), typeof(Health))]
public class PlayerAudio : MonoBehaviour
{
    CharacterController cc;
    Health health;
    FirstPersonMotor motor;
    float stride;
    bool wasGrounded = true;
    float airTime;
    float fallSpeed;
    bool wasDashing;
    float nextHurt;
    AudioSource heart;
    float heartVol;
    bool dead;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        health = GetComponent<Health>();
        motor = GetComponent<FirstPersonMotor>();
    }

    void OnEnable()
    {
        health.OnDamaged += OnDamaged;
        health.OnDied += OnDied;
        if (motor != null) motor.OnFootstep += Footstep;
    }

    void Footstep(float speed)
    {
        if (health.IsDead) return;
        Sfx.Play2D("step", speed > 5f ? 0.55f : 0.38f, speed > 5f ? 0.95f : 1f, 0.07f);
    }

    void OnDisable()
    {
        health.OnDamaged -= OnDamaged;
        health.OnDied -= OnDied;
        if (motor != null) motor.OnFootstep -= Footstep;
    }

    void Start()
    {
        heart = Sfx.Loop("heartbeat", transform, 0f, 10f, false);
        if (heart != null) heart.volume = 0f;
    }

    void Update()
    {
        if (health.IsDead) { dead = true; SetHeart(0f); return; }
        if (dead) dead = false;           // respawned

        bool grounded = cc.isGrounded;
        Vector3 v = cc.velocity;
        float horiz = new Vector2(v.x, v.z).magnitude;

        if (grounded)
        {
            if (!wasGrounded && airTime > 0.22f)
                Sfx.Play2D("land", Mathf.Clamp01(0.45f + fallSpeed * 0.06f), 1f, 0.06f);
            // footsteps come from FirstPersonMotor.OnFootstep (in sync with the camera bob)
            airTime = 0f;
        }
        else
        {
            if (wasGrounded && v.y > 1.5f) Sfx.Play2D("jump", 0.7f, 1f, 0.06f);
            airTime += Time.deltaTime;
            fallSpeed = Mathf.Max(0f, -v.y);
        }
        wasGrounded = grounded;

        bool dashing = motor != null && motor.IsDashing;
        if (dashing && !wasDashing) Sfx.Play2D("dash", 0.8f, 1f, 0.05f);
        wasDashing = dashing;

        // heartbeat when badly hurt
        float want = health.Normalized < 0.3f ? Mathf.Lerp(0.2f, 0.7f, 1f - health.Normalized / 0.3f) : 0f;
        SetHeart(want);
    }

    void SetHeart(float want)
    {
        if (heart == null) return;
        heartVol = Mathf.MoveTowards(heartVol, want, Time.deltaTime * 0.8f);
        heart.volume = heartVol;
        heart.pitch = 1f + (want > 0f ? (0.3f - Mathf.Min(0.3f, health.Normalized)) * 1.2f : 0f);
    }

    void OnDamaged(float amount, Vector3 from, float kb)
    {
        if (health.IsDead) return;
        if (Time.time < nextHurt) return;
        nextHurt = Time.time + 0.3f;
        Sfx.Play2D("player_hurt", Mathf.Lerp(0.7f, 1f, Mathf.Clamp01(amount / 30f)), 1f, 0.07f);
    }

    void OnDied()
    {
        Sfx.Play2D("player_death", 1f, 1f, 0.03f);
    }
}
