using UnityEngine;

// Gives an enemy its voice and body sounds: notices you (aggro), mutters now and then, footsteps while it moves,
// grunts or wails when hurt, a death sound, and an impact sound for every hit it takes.
// Added automatically by the enemy AI scripts. Voice is picked from the enemy's name.
[RequireComponent(typeof(Health))]
public class EnemyAudio : MonoBehaviour
{
    public string voice = "skeleton";        // goblin | skeleton | wraith | mage
    public float voiceVolume = 1f;
    public float aggroDistance = 20f;

    Health health;
    Transform player;
    Vector3 lastPos;
    float stride;
    float nextIdle;
    float nextHurtVoice;
    bool aggroed;
    bool dead;
    float stepLength = 1.1f;
    string impact = "hit_bone";

    public static EnemyAudio Ensure(GameObject go)
    {
        EnemyAudio a = go.GetComponent<EnemyAudio>();
        if (a == null) a = go.AddComponent<EnemyAudio>();
        return a;
    }

    void Awake()
    {
        health = GetComponent<Health>();
        string n = name;
        if (n.Contains("WraithMage")) voice = "mage";
        else if (n.Contains("Wraith")) voice = "wraith";
        else if (n.Contains("Goblin")) voice = "goblin";
        else voice = "skeleton";

        switch (voice)
        {
            case "goblin": stepLength = 0.95f; impact = "hit_flesh"; break;
            case "skeleton": stepLength = 1.15f; impact = "hit_bone"; break;
            case "wraith": stepLength = 1.9f; impact = "hit_ghost"; break;
            default: stepLength = 2.1f; impact = "hit_ghost"; break;
        }
        health.OnDamaged += OnDamaged;
        health.OnDied += OnDied;
        nextIdle = Time.time + Random.Range(8f, 20f);
    }

    void OnDestroy()
    {
        if (health == null) return;
        health.OnDamaged -= OnDamaged;
        health.OnDied -= OnDied;
    }

    void Start()
    {
        FirstPersonMotor m = FindFirstObjectByType<FirstPersonMotor>();
        if (m != null) player = m.transform;
        lastPos = transform.position;
        FindFeet();
    }

    Transform[] feet;
    float footLen = 0.35f;
    public int stepCount;
    float[] lo, hi, lastStep;
    bool[] raised;

    void FindFeet()
    {
        System.Collections.Generic.List<Transform> l = new System.Collections.Generic.List<Transform>();
        foreach (Transform t in GetComponentsInChildren<Transform>())
            if (t.name.StartsWith("LowerLeg")) l.Add(t);
        if (l.Count == 0) return;
        feet = l.ToArray();
        if (feet[0].parent != null) footLen = Vector3.Distance(feet[0].position, feet[0].parent.position);
        lo = new float[feet.Length]; hi = new float[feet.Length]; lastStep = new float[feet.Length]; raised = new bool[feet.Length];
        for (int i = 0; i < feet.Length; i++) { lo[i] = 99f; hi[i] = -99f; }
    }

    void Update()
    {
        if (dead) return;
        float dt = Time.deltaTime;

        Vector3 p = transform.position;
        Vector3 d = p - lastPos; d.y = 0f;
        lastPos = p;
        float moved = d.magnitude;
        bool walking = dt > 0f && moved / dt > 0.5f && moved / dt < 14f;
        if (feet != null && (voice == "goblin" || voice == "skeleton"))
        {
            for (int i = 0; i < feet.Length; i++)
            {
                // height of the lower leg above the enemy's own feet; a footfall is the moment it comes down to its lowest point
                Vector3 foot = feet[i].position + feet[i].TransformDirection(Vector3.up) * footLen;   // the bone's local up points down to the ankle
                float h = foot.y - p.y;
                if (h < lo[i]) lo[i] = h; else lo[i] = Mathf.Lerp(lo[i], h, dt * 0.3f);
                if (h > hi[i]) hi[i] = h; else hi[i] = Mathf.Lerp(hi[i], h, dt * 0.3f);
                float range = hi[i] - lo[i];
                if (range < 0.03f) continue;
                float n = (h - lo[i]) / range;
                if (n > 0.6f) raised[i] = true;
                else if (n < 0.25f && raised[i])
                {
                    raised[i] = false;
                    if (walking && Time.time - lastStep[i] > 0.15f)
                    {
                        lastStep[i] = Time.time; stepCount++;
                        Sfx.Play(voice + "_step", new Vector3(foot.x, p.y, foot.z), 0.55f, 1f, 0.08f, 22f);
                    }
                }
            }
        }

        if (player == null) return;
        float dist = Vector3.Distance(player.position, p);

        if (!aggroed && dist < aggroDistance)
        {
            aggroed = true;
            Say("aggro", 1f, 60f);
            nextIdle = Time.time + Random.Range(12f, 22f);
        }
        else if (aggroed && dist > aggroDistance * 2.4f) aggroed = false;

        // (no random muttering: enemies only make sound when they react)
    }

    // ---------------------------------------------------------------- events from the AI

    // whooshDelay: when to play the weapon swing sound (so it lines up with the swing in the animation)
    public void Attack(float whooshDelay = 0f, float vol = 1f)
    {
        Say("attack", vol, 50f);
        if (voice == "goblin" || voice == "skeleton" || voice == "wraith")
        {
            pendingWhoosh = true;
            CancelInvoke(nameof(Whoosh));
            Invoke(nameof(Whoosh), whooshDelay);
        }
    }

    bool pendingWhoosh;
    void Whoosh()
    {
        if (dead || !pendingWhoosh) return;
        pendingWhoosh = false;
        float pitch = voice == "goblin" ? 1.25f : voice == "wraith" ? 1.4f : 0.95f;
        Sfx.Play("sword_swing", transform.position + Vector3.up * 1.2f, voice == "wraith" ? 0.45f : 0.7f, pitch, 0.08f, 35f);
    }

    public void Say(string what, float vol = 1f, float maxDist = 45f)
    {
        if (dead && what != "death") return;
        Sfx.Play(voice + "_" + what, transform.position + Vector3.up * 1.4f, vol * voiceVolume, 1f, 0.07f, maxDist);
    }

    void OnDamaged(float amount, Vector3 from, float kb)
    {
        Vector3 pos = transform.position + Vector3.up * 1.2f;
        bool heavy = amount >= 30f;
        Sfx.Play(impact, pos, Mathf.Lerp(0.8f, 1f, Mathf.Clamp01(amount / 60f)), heavy ? 0.9f : 1f, 0.08f, 45f);
        if (heavy) Sfx.Play("hit_heavy", pos, 0.8f, 1f, 0.1f, 45f);

        if (health != null && health.IsDead) return;            // the death sound takes over
        if (Time.time >= nextHurtVoice)
        {
            nextHurtVoice = Time.time + (heavy ? 0.2f : 0.55f);
            Sfx.Play(voice + "_hurt", pos + Vector3.up * 0.2f, heavy ? 1f : 0.85f, heavy ? 0.9f : 1f, 0.08f, 50f);
        }
        aggroed = true;
    }

    void OnDied()
    {
        if (dead) return;
        Vector3 pos = transform.position + Vector3.up * 1.0f;
        Sfx.Play(voice + "_death", pos, 1f * voiceVolume, 1f, 0.06f, 60f);
        dead = true;
    }
}
