using UnityEngine;

// The player's mana: spent by spells, regenerates after a short delay. Draws its own bar above the health bar.
[RequireComponent(typeof(Health))]
public class ManaPool : MonoBehaviour
{
    public float maxMana = 100f;
    public float regenPerSecond = 9f;
    public float regenDelay = 1.1f;

    public float Current { get; private set; }
    public float Normalized => Current / maxMana;

    Health health;
    float lastSpend = -99f;
    float shown;
    float deniedFlash;
    bool wasDead;

    void Awake()
    {
        health = GetComponent<Health>();
        Current = maxMana;
        shown = 1f;
    }

    public void Refill() { Current = maxMana; }
    public bool Has(float amount) { return Current >= amount; }

    public bool TrySpend(float amount)
    {
        if (Current < amount) { Denied(); return false; }
        Current -= amount;
        lastSpend = Time.time;
        return true;
    }

    public void Denied()
    {
        if (deniedFlash < 0.5f) Sfx.Play2D("mana_denied", 0.8f);
        deniedFlash = 1f;
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        bool dead = health != null && health.IsDead;
        if (wasDead && !dead) Current = maxMana;        // respawned
        wasDead = dead;

        if (!dead && Time.time - lastSpend > regenDelay)
        {
            // regenerates faster the emptier it is, so a dry pool recovers in a reasonable time
            float rate = regenPerSecond * (1.2f - 0.5f * Normalized);
            Current = Mathf.Min(maxMana, Current + rate * Time.deltaTime);
        }
        shown = Mathf.MoveTowards(shown, Normalized, dt * 1.6f);
        deniedFlash = Mathf.MoveTowards(deniedFlash, 0f, dt * 3f);
    }

    void OnGUI()
    {
        float w = Screen.width, h = Screen.height;
        float bw = Mathf.Min(320f, w * 0.3f) * 0.85f, bh = 10f;
        float x = 24f, y = h - 62f;
        Texture2D white = Texture2D.whiteTexture;
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(new Rect(x - 3f, y - 3f, bw + 6f, bh + 6f), white);
        GUI.color = new Color(0.04f, 0.06f, 0.2f, 1f);
        GUI.DrawTexture(new Rect(x, y, bw, bh), white);
        Color fill = new Color(0.25f, 0.5f, 1f, 1f);
        if (deniedFlash > 0f) fill = Color.Lerp(fill, new Color(1f, 0.25f, 0.2f), deniedFlash);
        GUI.color = fill;
        GUI.DrawTexture(new Rect(x, y, bw * Mathf.Clamp01(shown), bh), white);
        GUI.color = Color.white;
    }
}
