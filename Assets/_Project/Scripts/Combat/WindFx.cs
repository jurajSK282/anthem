using UnityEngine;
using UnityEngine.Rendering;

// Procedural "wind" for the power shot: air gathers around the nocked arrow while the bow is overdrawn,
// then a vortex + trail travels with the arrow in flight. No assets needed.
public static class WindFx
{
    static Material mat;

    static Material Mat()
    {
        if (mat == null) mat = new Material(Shader.Find("Sprites/Default"));
        return mat;
    }

    static ParticleSystem NewSystem(string name, Transform parent, Vector3 localPos)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = Mat();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.lengthScale = 2.5f;
        r.velocityScale = 0.02f;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    static void Fade(ParticleSystem ps, float alpha)
    {
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(0.85f, 0.96f, 1f), 0f), new GradientColorKey(new Color(0.6f, 0.85f, 1f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(alpha, 0.2f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
    }

    // Air spiralling inward onto the arrow. Drive it with SetRate().
    public static ParticleSystem CreateGather(Transform arrow)
    {
        ParticleSystem ps = NewSystem("WindGather", arrow, new Vector3(0f, 0f, 0.42f));
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = 0.42f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.045f);
        main.startColor = new Color(0.85f, 0.96f, 1f, 1f);
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.maxParticles = 260;

        var em = ps.emission;
        em.rateOverTime = 0f;

        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.ConeVolume;
        sh.angle = 0f;
        sh.radius = 0.32f;
        sh.length = 0.9f;
        sh.radiusThickness = 0.25f;

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.x = new ParticleSystem.MinMaxCurve(0f);
        vel.y = new ParticleSystem.MinMaxCurve(0f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.6f);
        vel.orbitalZ = new ParticleSystem.MinMaxCurve(11f);
        vel.radial = new ParticleSystem.MinMaxCurve(-0.7f);

        Fade(ps, 0.7f);
        ps.Play();
        return ps;
    }

    public static void SetRate(ParticleSystem ps, float rate)
    {
        if (ps == null) return;
        var em = ps.emission;
        em.rateOverTime = rate;
    }

    // Vortex + ribbon that travel with a flying power arrow.
    public static void AttachFlight(Transform arrow)
    {
        ParticleSystem ps = NewSystem("WindFlight", arrow, new Vector3(0f, 0f, 0.44f));
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = 0.38f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.06f);
        main.startColor = new Color(0.85f, 0.96f, 1f, 1f);
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.maxParticles = 300;

        var em = ps.emission;
        em.rateOverTime = 170f;

        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.ConeVolume;
        sh.angle = 0f;
        sh.radius = 0.14f;
        sh.length = 0.95f;
        sh.radiusThickness = 0.35f;

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.x = new ParticleSystem.MinMaxCurve(0f);
        vel.y = new ParticleSystem.MinMaxCurve(0f);
        vel.z = new ParticleSystem.MinMaxCurve(-3.2f);
        vel.orbitalZ = new ParticleSystem.MinMaxCurve(17f);
        vel.radial = new ParticleSystem.MinMaxCurve(0.15f);

        Fade(ps, 0.75f);
        ps.Play();

        GameObject ribbon = new GameObject("WindRibbon");
        ribbon.transform.SetParent(arrow, false);
        ribbon.transform.localPosition = new Vector3(0f, 0f, 0.4f);
        TrailRenderer tr = ribbon.AddComponent<TrailRenderer>();
        tr.time = 0.4f;
        tr.startWidth = 0.22f;
        tr.endWidth = 0f;
        tr.minVertexDistance = 0.15f;
        tr.shadowCastingMode = ShadowCastingMode.Off;
        tr.receiveShadows = false;
        tr.sharedMaterial = Mat();
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(0.9f, 0.98f, 1f), 0f), new GradientColorKey(new Color(0.55f, 0.8f, 1f), 1f) },
                  new[] { new GradientAlphaKey(0.4f, 0f), new GradientAlphaKey(0f, 1f) });
        tr.colorGradient = g;
    }

    // Stops the effect on an arrow that has landed.
    public static void Stop(Transform arrow)
    {
        foreach (ParticleSystem ps in arrow.GetComponentsInChildren<ParticleSystem>())
            ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        foreach (TrailRenderer tr in arrow.GetComponentsInChildren<TrailRenderer>())
            tr.emitting = false;
    }

    // Expanding ring of air at the moment of release.
    public static void ReleaseBurst(Vector3 position, Vector3 direction)
    {
        GameObject go = new GameObject("WindBurst");
        go.transform.position = position;
        go.transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = Mat();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.lengthScale = 3f;
        r.velocityScale = 0.04f;
        r.shadowCastingMode = ShadowCastingMode.Off;

        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 0.3f;
        main.startLifetime = 0.3f;
        main.startSpeed = 7f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.08f);
        main.startColor = new Color(0.88f, 0.97f, 1f, 0.7f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 34) });

        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Circle;
        sh.radius = 0.06f;
        sh.radiusThickness = 0f;

        Fade(ps, 0.7f);
        ps.Play();
        Object.Destroy(go, 1.2f);
    }
}
