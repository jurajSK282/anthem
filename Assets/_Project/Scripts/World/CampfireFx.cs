using UnityEngine;

// A real fire: layered flame particles (white-hot core, orange body, licking tongues), drifting embers, a flickering
// light and soft crackling. Built at runtime from FxKit so it needs no extra assets.
public class CampfireFx : MonoBehaviour
{
    public float scale = 1f;
    public float yOffset = 0.2f;
    public bool magic = false;               // violet fire for the cursed places
    public float lightIntensity = 3.2f;
    public float lightRange = 14f;
    public bool crackle = true;

    float nextCrackle;

    void Start()
    {
        float s = scale;
        Transform root = new GameObject("Flames").transform;
        root.SetParent(transform, false);
        root.localPosition = new Vector3(0f, yOffset, 0f);

        Color core0 = magic ? new Color(0.85f, 0.8f, 1f) : new Color(1f, 0.95f, 0.65f);
        Color core1 = magic ? new Color(0.5f, 0.4f, 1f, 0f) : new Color(1f, 0.55f, 0.1f, 0f);
        Color body0 = magic ? new Color(0.55f, 0.4f, 1f) : new Color(1f, 0.55f, 0.15f);
        Color body1 = magic ? new Color(0.25f, 0.1f, 0.7f, 0f) : new Color(0.85f, 0.12f, 0f, 0f);
        Color tip0 = magic ? new Color(0.7f, 0.5f, 1f) : new Color(1f, 0.7f, 0.2f);
        Color tip1 = magic ? new Color(0.3f, 0.15f, 0.8f, 0f) : new Color(0.9f, 0.2f, 0f, 0f);

        Rise(FxKit.Make(root, "Core", 0.55f * s, 0.55f, 26f, 0.05f, core0, core1, 0.09f * s, true), 0.9f * s);
        Rise(FxKit.Make(root, "Body", 0.9f * s, 0.85f, 22f, 0.1f, body0, body1, 0.2f * s, true), 1.15f * s);
        ParticleSystem tongues = FxKit.Make(root, "Tongues", 0.42f * s, 1.1f, 9f, 0.15f, tip0, tip1, 0.22f * s, true);
        Rise(tongues, 1.7f * s);
        ParticleSystem embers = FxKit.Make(root, "Embers", 0.065f * s, 2.6f, 8f, 0.4f, tip0, tip1, 0.2f * s, false);
        Rise(embers, 1.3f * s);
        var noise = embers.noise; noise.enabled = true; noise.strength = 0.6f; noise.frequency = 0.8f;

        GameObject lg = new GameObject("FireLight");
        lg.transform.SetParent(transform, false);
        lg.transform.localPosition = new Vector3(0f, yOffset + 0.9f * s, 0f);
        Light l = lg.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = magic ? new Color(0.55f, 0.4f, 1f) : new Color(1f, 0.55f, 0.22f);
        l.intensity = lightIntensity * s;
        l.range = lightRange * Mathf.Max(0.6f, s);
        l.shadows = LightShadows.None;
        FlickerLight f = lg.AddComponent<FlickerLight>();
        f.baseIntensity = lightIntensity * s;
        f.amount = 0.3f; f.speed = 7f;

        nextCrackle = Time.time + Random.Range(0.3f, 1.5f);
    }

    static void Rise(ParticleSystem ps, float speed)
    {
        var v = ps.velocityOverLifetime;
        v.enabled = true;
        v.space = ParticleSystemSimulationSpace.Local;
        v.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
        v.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
        v.y = new ParticleSystem.MinMaxCurve(speed * 0.7f, speed);
        var main = ps.main;
        main.startSpeed = 0f;
    }

    void Update()
    {
        if (!crackle || Time.time < nextCrackle) return;
        nextCrackle = Time.time + Random.Range(0.7f, 2.6f);
        Sfx.Play("amb_ember", transform.position + Vector3.up * 0.4f, Random.Range(0.35f, 0.6f), Random.Range(0.85f, 1.2f), 0.1f, 22f);
    }
}
