using UnityEngine;

// Small procedural combat effects (no assets needed): ember sparks on hit.
public static class CombatFx
{
    static Material sparkMat;

    static Material SparkMaterial()
    {
        if (sparkMat == null)
        {
            Shader s = Shader.Find("Sprites/Default");
            sparkMat = new Material(s);
        }
        return sparkMat;
    }

    // pos = where the sparks start, dir = direction they spray toward (away from the attacker)
    public static void HitBurst(Vector3 pos, Vector3 dir, bool heavy)
    {
        GameObject go = new GameObject("HitFx");
        go.transform.position = pos;
        if (dir.sqrMagnitude > 0.0001f) go.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 0.5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, heavy ? 0.7f : 0.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, heavy ? 7f : 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, heavy ? 0.09f : 0.06f);
        main.gravityModifier = 0.9f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.12f), new Color(1f, 0.9f, 0.4f));

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(heavy ? 26 : 14)) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = heavy ? 42f : 30f;
        shape.radius = 0.05f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.9f, 0.5f), 0f), new GradientColorKey(new Color(1f, 0.3f, 0.05f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = SparkMaterial();
        rend.renderMode = ParticleSystemRenderMode.Billboard;

        ps.Play();
        Object.Destroy(go, 1.2f);
    }
}
