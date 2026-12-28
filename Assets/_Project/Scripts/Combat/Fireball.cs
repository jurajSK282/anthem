using System;
using System.Collections.Generic;
using UnityEngine;

// A flying ball of fire (the player's fireball and the wraith mage's bolt). Everything is built in code:
// soft additive particles, a flickering light, an exploding burst and an area-of-effect hit.
public class Fireball : MonoBehaviour
{
    public float speed = 26f;
    public float damage = 28f;
    public float radius = 2.2f;
    public float knockback = 5f;
    public float size = 1f;
    public float gravity = 0f;
    public bool fromPlayer;
    public Transform shooter;
    public Color core = new Color(1f, 0.85f, 0.45f);
    public Color glow = new Color(1f, 0.4f, 0.08f);

    // position, radius, fromPlayer
    public static event Action<Vector3, float, bool> Exploded;
    // a player fireball damaged something
    public static event Action<Health, bool> PlayerHit;

    Vector3 velocity;
    float age;
    bool done;
    Light fireLight;
    AudioSource loop;
    float seed;

    // ------------------------------------------------------------------ spawning

    public static Fireball Spawn(Vector3 pos, Vector3 dir, float speed, float damage, float radius, float knockback,
                                 float size, bool fromPlayer, Transform shooter, Color core, Color glow, float gravity = 0f)
    {
        GameObject go = new GameObject(fromPlayer ? "Fireball" : "DarkBolt");
        go.transform.position = pos;
        go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        Fireball f = go.AddComponent<Fireball>();
        f.speed = speed; f.damage = damage; f.radius = radius; f.knockback = knockback; f.size = size;
        f.fromPlayer = fromPlayer; f.shooter = shooter; f.core = core; f.glow = glow; f.gravity = gravity;
        f.velocity = dir.normalized * speed;
        f.BuildVisual();
        return f;
    }

    void BuildVisual()
    {
        seed = UnityEngine.Random.value * 10f;
        Color transparentGlow = new Color(glow.r, glow.g, glow.b, 0f);

        // bright core
        ParticleSystem c = FxKit.Make(transform, "Core", 0.9f * size, 0.22f, 60f, 0f, core, new Color(glow.r, glow.g, glow.b, 0.0f), 0.12f * size, true);
        // flame body
        FxKit.Make(transform, "Body", 1.3f * size, 0.35f, 55f, 0.4f, glow, transparentGlow, 0.18f * size, true);
        // long smoky trail left behind in world space
        ParticleSystem t = FxKit.Make(transform, "Trail", 0.9f * size, 0.55f, 80f, 0.3f, glow, transparentGlow, 0.12f * size, false);
        var main = t.main; main.gravityModifier = -0.05f;
        // flying sparks
        ParticleSystem s = FxKit.Make(transform, "Sparks", 0.09f * size, 0.7f, 24f, 1.6f, core, transparentGlow, 0.15f * size, false);
        var sm = s.main; sm.gravityModifier = 0.25f;

        GameObject lg = new GameObject("Light");
        lg.transform.SetParent(transform, false);
        fireLight = lg.AddComponent<Light>();
        fireLight.type = LightType.Point;
        fireLight.color = glow;
        fireLight.range = 9f * size;
        fireLight.intensity = 3.2f * size;
        fireLight.shadows = LightShadows.None;
        loop = Sfx.Loop(fromPlayer ? "fireball_loop" : "darkbolt_loop", transform, Mathf.Lerp(0.5f, 0.9f, Mathf.Clamp01((size - 0.8f) / 1.7f)), 38f);
        if (loop != null) loop.pitch = fromPlayer ? Mathf.Lerp(1.15f, 0.8f, Mathf.Clamp01((size - 0.8f) / 1.7f)) : 1f;
    }

    // ------------------------------------------------------------------ flight

    void Update()
    {
        if (done) return;
        float dt = Time.deltaTime;
        age += dt;
        if (age > 6f) { Explode(transform.position, Vector3.up); return; }

        if (fireLight != null)
            fireLight.intensity = (3.2f + Mathf.Sin(Time.time * 37f + seed) * 0.5f + UnityEngine.Random.Range(-0.3f, 0.3f)) * size;

        velocity += Vector3.down * gravity * dt;
        Vector3 step = velocity * dt;
        float dist = step.magnitude;
        if (dist > 0.0001f)
        {
            RaycastHit[] hits = Physics.SphereCastAll(transform.position, 0.22f * size, step / dist, dist, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                if (hit.distance <= 0f && hit.point == Vector3.zero) continue;
                Transform ht = hit.collider.transform;
                if (shooter != null && ht.IsChildOf(shooter)) continue;
                if (hit.collider.GetComponentInParent<Fireball>() != null) continue;
                if (hit.collider.GetComponentInParent<ArrowProjectile>() != null) continue;

                Health h = hit.collider.GetComponentInParent<Health>();
                if (h != null)
                {
                    bool isPlayer = h.GetComponent<FirstPersonMotor>() != null;
                    if (h.IsDead) continue;
                    if (fromPlayer == isPlayer) continue;
                }
                Explode(transform.position + step.normalized * Mathf.Max(0f, hit.distance - 0.05f), hit.normal, h);
                return;
            }
        }
        transform.position += step;
        if (velocity.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(velocity.normalized, Vector3.up);
    }

    // ------------------------------------------------------------------ explosion

    void Explode(Vector3 pos, Vector3 normal, Health direct = null)
    {
        if (done) return;
        done = true;

        HashSet<Health> seen = new HashSet<Health>();
        Collider[] cols = Physics.OverlapSphere(pos, radius, ~0, QueryTriggerInteraction.Ignore);
        foreach (Collider col in cols)
        {
            Health h = col.GetComponentInParent<Health>();
            if (h == null || h.IsDead || !seen.Add(h)) continue;
            bool isPlayer = h.GetComponent<FirstPersonMotor>() != null;
            if (fromPlayer == isPlayer) continue;

            Vector3 center = h.transform.position + Vector3.up * 1f;
            float d = Vector3.Distance(pos, center);
            float k = h == direct ? 1f : Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(d / radius));
            Vector3 origin = pos + Vector3.down * 0.4f;
            h.TakeDamage(damage * k, origin, knockback * k);
            if (fromPlayer && PlayerHit != null) PlayerHit(h, h.IsDead);
        }

        if (loop != null) { Destroy(loop.gameObject); loop = null; }
        string snd = fromPlayer ? (radius > 3f ? "fireball_explode_big" : "fireball_explode_small") : "dark_explode";
        Sfx.Play(snd, pos, Mathf.Clamp(0.7f + radius * 0.08f, 0.8f, 1f), 1f, 0.07f, 90f);
        FxKit.Blast(pos, normal, radius, core, glow, size);
        if (Exploded != null) Exploded(pos, radius, fromPlayer);

        // let the trail particles die out on their own
        foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>()) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (fireLight != null) fireLight.enabled = false;
        enabled = false;
        Destroy(gameObject, 1.2f);
    }

    void Explode(Vector3 pos, Vector3 normal) { Explode(pos, normal, null); }
}

// Small particle helpers shared by the spell effects.
public static class FxKit
{
    static Texture2D soft;
    static Material additive;

    static Texture2D Soft()
    {
        if (soft != null) return soft;
        const int n = 64;
        soft = new Texture2D(n, n, TextureFormat.RGBA32, false);
        soft.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - r);
                a = a * a * (3f - 2f * a);
                soft.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        soft.Apply();
        return soft;
    }

    public static Material Additive()
    {
        if (additive != null) return additive;
        Shader sh = Shader.Find("Legacy Shaders/Particles/Additive");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        additive = new Material(sh);
        additive.mainTexture = Soft();
        if (additive.HasProperty("_TintColor")) additive.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
        return additive;
    }

    // A continuously emitting soft particle system.
    public static ParticleSystem Make(Transform parent, string name, float startSize, float life, float rate, float speed,
                                      Color from, Color to, float shapeRadius, bool localSpace)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life);
        main.startSpeed = speed;
        main.startSize = new ParticleSystem.MinMaxCurve(startSize * 0.6f, startSize);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        main.simulationSpace = localSpace ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;

        var em = ps.emission; em.rateOverTime = rate;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = shapeRadius;

        var col = ps.colorOverLifetime; col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(from, 0f), new GradientColorKey(to, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.1f)));

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = Additive();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        ps.Play();
        return ps;
    }

    // One-shot burst particles.
    static ParticleSystem Burst(Transform parent, string name, int count, float size, float life, float speed, Color from, Color to, float gravity, float shapeRadius)
    {
        ParticleSystem ps = Make(parent, name, size, life, 0f, speed, from, to, shapeRadius, false);
        var main = ps.main; main.loop = false; main.gravityModifier = gravity;
        ps.Emit(count);
        return ps;
    }

    // The explosion: bright flash, fireball cloud, flying embers, a fading light.
    public static void Blast(Vector3 pos, Vector3 normal, float radius, Color core, Color glow, float size)
    {
        GameObject go = new GameObject("Blast");
        go.transform.position = pos;
        Color fade = new Color(glow.r * 0.4f, glow.g * 0.3f, glow.b * 0.3f, 0f);
        Burst(go.transform, "Flash", 3, radius * 1.5f, 0.16f, 0f, Color.white, core, 0f, 0.05f);
        Burst(go.transform, "Fire", Mathf.RoundToInt(30 + radius * 8), radius * 0.62f, 0.7f, radius * 1.6f, core, glow, -0.15f, radius * 0.25f);
        Burst(go.transform, "Smoke", 14, radius * 0.7f, 1.1f, radius * 0.7f, new Color(glow.r * 0.35f, glow.g * 0.2f, glow.b * 0.2f), fade, -0.25f, radius * 0.3f);
        Burst(go.transform, "Embers", Mathf.RoundToInt(24 + radius * 6), 0.12f * size, 1.3f, radius * 3.2f, core, fade, 1.2f, 0.1f);

        GameObject lg = new GameObject("Light");
        lg.transform.SetParent(go.transform, false);
        Light l = lg.AddComponent<Light>();
        l.type = LightType.Point; l.color = glow; l.range = radius * 4.5f; l.intensity = 9f * Mathf.Min(1.6f, size);
        l.shadows = LightShadows.None;
        go.AddComponent<LightFade>().light = l;
        UnityEngine.Object.Destroy(go, 2.5f);
    }
}

public class LightFade : MonoBehaviour
{
    public Light light;
    float start;
    void Start() { start = light != null ? light.intensity : 0f; }
    void Update()
    {
        if (light == null) return;
        light.intensity = Mathf.MoveTowards(light.intensity, 0f, start * 2.6f * Time.deltaTime);
    }
}
