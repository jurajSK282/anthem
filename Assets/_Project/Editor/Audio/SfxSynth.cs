using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Procedural sound designer: synthesises every sound effect of the game (several variations each) and writes
// them as WAV files into Assets/_Project/Resources/Sfx.   Anthem > Audio > Generate Sound Effects
public static class SfxSynth
{
    const int SR = 32000;
    const string OutDir = "Assets/_Project/Resources/Sfx";

    class Entry
    {
        public string name; public int variants; public Func<System.Random, float[]> fn; public float gain; public bool loop;
    }
    static readonly List<Entry> entries = new List<Entry>();

    static void Add(string name, int variants, float gain, Func<System.Random, float[]> fn, bool loop = false)
    {
        entries.RemoveAll(e => e.name == name);
        entries.Add(new Entry { name = name, variants = variants, fn = fn, gain = gain, loop = loop });
    }

    [MenuItem("Anthem/Audio/Generate Sound Effects")]
    public static void Generate()
    {
        entries.Clear();
        Register();
        RegisterV2();
        entries.RemoveAll(e => e.name == "amb_wind" || e.name.EndsWith("_idle"));   // removed on request
        Directory.CreateDirectory(OutDir);
        AssetDatabase.StartAssetEditing();
        int count = 0;
        try
        {
            foreach (Entry e in entries)
            {
                for (int v = 0; v < e.variants; v++)
                {
                    int seed = e.name.GetHashCode() * 31 + v * 7919 + 17;
                    float[] x = e.fn(new System.Random(seed));
                    Normalize(x, 0.92f * e.gain);
                    string path = OutDir + "/" + e.name + "_" + v + ".wav";
                    WriteWav(path, x);
                    count++;
                }
            }
        }
        finally { AssetDatabase.StopAssetEditing(); }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Debug.Log("[SfxSynth] Generated " + count + " sound files in " + OutDir);
    }

    // ================================================================== recipes

    static void Register()
    {
        // ------------------------------------------------------------- melee weapons
        Add("sword_swing", 4, 0.55f, r =>
        {
            float d = Rnd(r, 0.26f, 0.34f), a = Rnd(r, 450f, 650f), b = Rnd(r, 2200f, 3200f);
            float[] n = Filt(Noise(r, d), 2, t => Mathf.Lerp(a, b, t / d), 1.3f);
            EnvFn(n, t => Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d)), 1.6f));
            float[] hi = Filt(Noise(r, d), 1, t => 3500f, 0.7f); EnvFn(hi, t => 0.25f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d)), 2f));
            AddTo(n, hi);
            return n;
        });
        Add("sword_heavy", 3, 0.7f, r =>
        {
            float d = Rnd(r, 0.45f, 0.55f);
            float[] n = Filt(Noise(r, d), 2, t => Mathf.Lerp(250f, 1700f, t / d), 1.0f);
            EnvFn(n, t => Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d)), 1.4f));
            float[] low = Filt(Noise(r, d), 0, t => 260f, 0.7f); EnvFn(low, t => 0.8f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d)), 1.5f));
            AddTo(n, low);
            return n;
        });
        Add("sword_thrust", 2, 0.6f, r =>
        {
            float d = 0.24f;
            float[] n = Filt(Noise(r, d), 2, t => Mathf.Lerp(900f, 4200f, Mathf.Sqrt(t / d)), 1.5f);
            EnvFn(n, t => Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(Mathf.Pow(t / d, 0.7f))), 1.2f));
            float[] z = Osc(d, t => Mathf.Lerp(1500f, 2600f, t / d), 0); EnvFn(z, t => 0.08f * Mathf.Exp(-t * 14f));
            AddTo(n, z);
            return n;
        });
        Add("hit_flesh", 4, 0.8f, r =>
        {
            float hfl = Rnd(r, 700f, 1100f); float[] x = Filt(Noise(r, 0.3f), 0, t => hfl, 0.8f); Env(x, 0.002f, 0.05f);
            float[] th = Osc(0.3f, t => Mathf.Lerp(130f, 55f, Mathf.Clamp01(t * 8f)), 0); Env(th, 0.002f, 0.09f);
            float[] sq = Filt(Noise(r, 0.3f), 2, t => 2200f, 1.4f); Env(sq, 0.004f, 0.035f);
            AddTo(x, th, 1.0f); AddTo(x, sq, 0.5f, 0.012f);
            return x;
        });
        Add("hit_bone", 4, 0.8f, r =>
        {
            float[] x = Silence(0.4f);
            int pings = r.Next(3, 6);
            for (int i = 0; i < pings; i++)
            {
                float f = Rnd(r, 500f, 2600f);
                float[] p = Osc(0.3f, t => f, 0); Env(p, 0.0008f, Rnd(r, 0.02f, 0.06f));
                AddTo(x, p, Rnd(r, 0.3f, 0.8f), Rnd(r, 0f, 0.03f));
            }
            float[] cr = Filt(Noise(r, 0.2f), 1, t => 1800f, 0.8f); Env(cr, 0.0005f, 0.012f);
            AddTo(x, cr, 0.9f);
            float[] th = Osc(0.2f, t => 140f, 0); Env(th, 0.001f, 0.05f); AddTo(x, th, 0.5f);
            return x;
        });
        Add("hit_ghost", 3, 0.7f, r =>
        {
            float[] n = Filt(Noise(r, 0.35f), 2, t => Mathf.Lerp(2200f, 700f, t / 0.35f), 2.0f); Env(n, 0.003f, 0.12f);
            float[] s = Osc(0.5f, t => Mathf.Lerp(420f, 160f, Mathf.Clamp01(t * 3f)), 0); Env(s, 0.005f, 0.16f);
            AddTo(n, s, 0.5f);
            return Echo(n, 0.55f, 0.4f);
        });
        Add("hit_heavy", 2, 0.9f, r =>
        {
            float[] s = Osc(0.6f, t => Mathf.Lerp(95f, 38f, Mathf.Clamp01(t * 4f)), 0); Env(s, 0.002f, 0.2f);
            float[] n = Filt(Noise(r, 0.4f), 0, t => 500f, 0.7f); Env(n, 0.002f, 0.1f);
            AddTo(s, n, 0.7f);
            return s;
        });

        // ------------------------------------------------------------- bow
        Add("bow_draw", 2, 0.5f, r =>
        {
            float d = 0.75f, k = Rnd(r, 0.9f, 1.15f);
            float[] s = Osc(d, t => Mathf.Lerp(60f, 140f, t / d) * k + (float)Math.Sin(t * 37f) * 9f, 1);
            s = Filt(s, 2, t => Mathf.Lerp(380f, 900f, t / d), 3f);
            float[] am = Filt(Noise(r, d), 0, t => 25f, 0.7f); Normalize(am, 1f);
            for (int i = 0; i < s.Length; i++) s[i] *= 0.6f + 0.6f * am[i];
            EnvFn(s, t => Mathf.Clamp01(t / 0.08f) * Mathf.Clamp01((d - t) / 0.1f) * Mathf.Lerp(0.5f, 1f, t / d));
            float[] st = Osc(d, t => Mathf.Lerp(250f, 420f, t / d), 0); EnvFn(st, t => 0.05f * t / d);
            AddTo(s, st);
            return s;
        });
        Add("bow_overdraw", 2, 0.6f, r =>
        {
            float d = 1.2f;
            float[] s = Osc(d, t => Mathf.Lerp(48f, 125f, t / d) + (float)Math.Sin(t * 29f) * 7f, 1);
            s = Filt(s, 2, t => Mathf.Lerp(300f, 1100f, t / d), 3f);
            float[] am = Filt(Noise(r, d), 0, t => 18f, 0.7f); Normalize(am, 1f);
            for (int i = 0; i < s.Length; i++) s[i] *= 0.5f + 0.7f * am[i];
            EnvFn(s, t => Mathf.Clamp01(t / 0.1f) * Mathf.Clamp01((d - t) / 0.1f));
            float[] w = Filt(Noise(r, d), 2, t => Mathf.Lerp(400f, 1800f, t / d), 1.0f); EnvFn(w, t => 0.35f * (t / d) * (t / d));
            AddTo(s, w);
            return s;
        });
        Add("bow_relax", 2, 0.35f, r =>
        {
            float d = 0.28f;
            float[] s = Osc(d, t => Mathf.Lerp(130f, 70f, t / d), 1); s = Filt(s, 2, t => 500f, 3f); EnvFn(s, t => Mathf.Sin(Mathf.PI * t / d));
            return s;
        });
        Add("bow_loose", 3, 0.85f, r =>
        {
            float f = Rnd(r, 150f, 200f);
            float[] x = Silence(0.7f);
            for (int h = 1; h <= 4; h++)
            {
                float[] p = Osc(0.7f, t => f * h * (1f - 0.015f * Mathf.Exp(-t * 20f)), 0); Env(p, 0.001f, 0.28f / h);
                AddTo(x, p, 0.9f / h);
            }
            float[] cl = Filt(Noise(r, 0.1f), 0, t => 3500f, 0.7f); Env(cl, 0.0005f, 0.012f); AddTo(x, cl, 0.8f);
            float[] w = Filt(Noise(r, 0.25f), 2, t => Mathf.Lerp(2800f, 1200f, t / 0.25f), 1.2f); EnvFn(w, t => 0.35f * Mathf.Exp(-t * 12f)); AddTo(x, w, 1f, 0.01f);
            return x;
        });
        Add("bow_power", 2, 1.0f, r =>
        {
            float f = Rnd(r, 120f, 150f);
            float[] x = Silence(1.0f);
            for (int h = 1; h <= 3; h++)
            {
                float[] p = Osc(1.0f, t => f * h * (1f - 0.02f * Mathf.Exp(-t * 15f)), 0); Env(p, 0.001f, 0.4f / h); AddTo(x, p, 0.9f / h);
            }
            float[] bo = Osc(0.8f, t => Mathf.Lerp(75f, 35f, Mathf.Clamp01(t * 3f)), 0); Env(bo, 0.002f, 0.22f); AddTo(x, bo, 1.1f);
            float[] w = Filt(Noise(r, 0.5f), 2, t => Mathf.Lerp(4200f, 350f, t / 0.5f), 1.0f); EnvFn(w, t => 0.9f * Mathf.Exp(-t * 6f)); AddTo(x, w);
            Drive(x, 1.6f);
            return Echo(x, 0.25f, 0.2f);
        });
        Add("arrow_hit_flesh", 3, 0.7f, r =>
        {
            float[] x = Filt(Noise(r, 0.2f), 0, t => 800f, 0.8f); Env(x, 0.001f, 0.035f);
            float[] th = Osc(0.2f, t => Mathf.Lerp(150f, 80f, Mathf.Clamp01(t * 12f)), 0); Env(th, 0.001f, 0.06f);
            float[] sq = Filt(Noise(r, 0.2f), 2, t => 1900f, 1.5f); Env(sq, 0.003f, 0.04f);
            AddTo(x, th, 1f); AddTo(x, sq, 0.4f, 0.012f);
            return x;
        });
        Add("arrow_hit_wood", 3, 0.7f, r =>
        {
            float[] x = Osc(0.3f, t => Mathf.Lerp(330f, 200f, Mathf.Clamp01(t * 14f)), 0); Env(x, 0.0008f, 0.045f);
            float[] n = Filt(Noise(r, 0.2f), 2, t => 1300f, 1.6f); Env(n, 0.0005f, 0.03f);
            float pgf = Rnd(r, 1400f, 1700f); float[] pg = Osc(0.3f, t => pgf, 0); Env(pg, 0.001f, 0.07f);
            AddTo(x, n, 0.8f); AddTo(x, pg, 0.12f);
            return x;
        });
        Add("arrow_whoosh", 2, 0.45f, r =>
        {
            float d = 0.5f;
            float[] n = Filt(Noise(r, d), 2, t => Mathf.Lerp(700f, 1900f, t / d), 1.8f);
            EnvFn(n, t => Mathf.Pow(Mathf.Sin(Mathf.PI * t / d), 2f));
            return n;
        });
        Add("wind_flight", 1, 0.5f, r =>
        {
            float d = 1.2f;
            float[] n = Filt(Noise(r, d), 2, t => 650f + 220f * (float)Math.Sin(t * 14f), 1.4f);
            float[] hi = Filt(Noise(r, d), 1, t => 2800f, 0.7f); AddTo(n, hi, 0.25f);
            return Loopify(n, 0.2f);
        }, true);
        Add("wind_charge", 1, 0.5f, r =>
        {
            float d = 1.4f;
            float[] n = Filt(Noise(r, d), 2, t => 550f + 350f * (float)Math.Sin(t * 4.5f), 1.2f);
            float[] lo = Filt(Noise(r, d), 0, t => 180f, 0.7f); AddTo(n, lo, 0.9f);
            return Loopify(n, 0.25f);
        }, true);

        // ------------------------------------------------------------- spells
        Add("spell_windup", 2, 0.5f, r =>
        {
            float d = 0.24f;
            float[] n = Filt(Noise(r, d), 1, t => 1500f, 0.7f); EnvFn(n, t => (t / d) * 0.6f);
            float[] s = Osc(d, t => Mathf.Lerp(180f, 520f, t / d), 0); EnvFn(s, t => 0.25f * t / d);
            AddTo(n, s);
            AddTo(n, Crackle(r, d, 40, 0.5f));
            return n;
        });
        Add("spell_cast", 3, 0.85f, r =>
        {
            float d = 0.5f;
            float[] n = Filt(Noise(r, d), 2, t => Mathf.Lerp(350f, 2400f, t / d), 0.9f); EnvFn(n, t => Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(Mathf.Pow(t / d, 0.6f))), 1.3f));
            float[] s = Osc(d, t => Mathf.Lerp(150f, 70f, t / d), 0); Env(s, 0.004f, 0.18f);
            AddTo(n, s, 0.7f); AddTo(n, Crackle(r, d, 60, 0.6f));
            return n;
        });
        Add("spell_cast_big", 2, 1.0f, r =>
        {
            float d = 0.95f;
            float[] n = Filt(Noise(r, d), 2, t => Mathf.Lerp(200f, 1800f, Mathf.Sqrt(t / d)), 0.8f); EnvFn(n, t => Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(Mathf.Pow(t / d, 0.5f))), 1.2f));
            float[] s = Osc(d, t => Mathf.Lerp(90f, 40f, Mathf.Clamp01(t * 2f)), 0); Env(s, 0.005f, 0.35f);
            AddTo(n, s, 1.1f); AddTo(n, Crackle(r, d, 90, 0.7f));
            Drive(n, 1.4f);
            return Echo(n, 0.2f, 0.15f);
        });
        Add("fire_charge", 1, 0.45f, r =>
        {
            float d = 1.2f;
            float[] n = Filt(Noise(r, d), 0, t => 250f + 120f * (float)Math.Sin(t * 9f), 0.8f);
            float[] h = Filt(Noise(r, d), 2, t => 900f, 0.9f); AddTo(n, h, 0.25f);
            AddTo(n, Crackle(r, d, 70, 0.5f));
            return Loopify(n, 0.2f);
        }, true);
        Add("fireball_loop", 1, 0.6f, r =>
        {
            float d = 1.2f;
            float[] n = Filt(Noise(r, d), 2, t => 520f + 180f * (float)Math.Sin(t * 11f), 0.6f);
            float[] am = Filt(Noise(r, d), 0, t => 14f, 0.7f); Normalize(am, 1f);
            for (int i = 0; i < n.Length; i++) n[i] *= 0.6f + 0.7f * am[i];
            float[] lo = Filt(Noise(r, d), 0, t => 160f, 0.7f); AddTo(n, lo, 0.8f);
            AddTo(n, Crackle(r, d, 50, 0.4f));
            return Loopify(n, 0.2f);
        }, true);
        Add("darkbolt_loop", 1, 0.5f, r =>
        {
            float d = 1.2f;
            float[] a = Osc(d, t => 196f + (float)Math.Sin(t * 5f) * 4f, 0);
            float[] b = Osc(d, t => 199f, 0);
            float[] c = Osc(d, t => 392.7f, 0);
            AddTo(a, b, 0.8f); AddTo(a, c, 0.25f);
            float[] n = Filt(Noise(r, d), 2, t => 1200f + 300f * (float)Math.Sin(t * 7f), 3f); AddTo(a, n, 0.25f);
            for (int i = 0; i < a.Length; i++) a[i] *= 0.75f + 0.25f * Mathf.Sin(i / (float)SR * 2f * Mathf.PI * 7f);
            return Loopify(a, 0.2f);
        }, true);
        Add("fireball_explode_small", 3, 0.95f, r => Explosion(r, 0.9f, 1.0f, 0.9f));
        Add("fireball_explode_big", 2, 1.0f, r => Explosion(r, 1.7f, 0.7f, 1.4f));
        Add("dark_explode", 3, 0.8f, r =>
        {
            float[] s = Osc(1.0f, t => Mathf.Lerp(110f, 35f, Mathf.Clamp01(t * 2.5f)), 0); Env(s, 0.004f, 0.3f);
            float[] n = Filt(Noise(r, 0.8f), 2, t => Mathf.Lerp(1400f, 300f, t / 0.8f), 1.4f); Env(n, 0.003f, 0.2f);
            float[] w = Osc(1.0f, t => Mathf.Lerp(700f, 180f, Mathf.Clamp01(t * 2f)), 0); Env(w, 0.01f, 0.25f);
            AddTo(s, n, 0.8f); AddTo(s, w, 0.3f);
            return Echo(s, 0.5f, 0.45f);
        });
        Add("darkbolt_cast", 3, 0.7f, r =>
        {
            float d = 0.7f;
            float[] n = Filt(Noise(r, d), 2, t => Mathf.Lerp(300f, 1800f, t / d), 1.8f); EnvFn(n, t => Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d)));
            float[] w = Osc(d, t => Mathf.Lerp(620f, 190f, t / d) + 25f * (float)Math.Sin(t * 30f), 0); EnvFn(w, t => 0.5f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d)));
            AddTo(n, w);
            return Echo(n, 0.5f, 0.4f);
        });
        Add("mana_denied", 1, 0.5f, r =>
        {
            float[] x = Silence(0.35f);
            for (int i = 0; i < 2; i++)
            {
                float[] s = Osc(0.2f, t => 150f - i * 25f, 0); Env(s, 0.001f, 0.045f);
                float[] n = Filt(Noise(r, 0.1f), 0, t => 700f, 0.7f); Env(n, 0.001f, 0.02f);
                AddTo(x, s, 1f, i * 0.11f); AddTo(x, n, 0.5f, i * 0.11f);
            }
            return x;
        });
        Add("weapon_switch", 3, 0.5f, r =>
        {
            float d = 0.28f;
            float[] n = Filt(Noise(r, d), 2, t => Mathf.Lerp(1200f, 2400f, t / d), 0.9f); EnvFn(n, t => Mathf.Sin(Mathf.PI * t / d) * 0.8f);
            float tif = Rnd(r, 1800f, 2600f); float[] ti = Osc(0.2f, t => tif, 0); Env(ti, 0.001f, 0.045f);
            float[] th = Osc(0.2f, t => 110f, 0); Env(th, 0.002f, 0.05f);
            AddTo(n, ti, 0.18f, d * 0.55f); AddTo(n, th, 0.4f, d * 0.6f);
            return n;
        });

        // ------------------------------------------------------------- player body
        Add("step", 6, 0.5f, r =>
        {
            float lp = Rnd(r, 900f, 1500f);
            float[] x = Filt(Noise(r, 0.25f), 0, t => lp, 0.8f); Env(x, 0.003f, 0.05f);
            float thf = Rnd(r, 60f, 80f); float[] th = Osc(0.2f, t => thf, 0); Env(th, 0.002f, 0.04f);
            float[] cr = Filt(Noise(r, 0.2f), 1, t => 2500f, 0.8f); EnvFn(cr, t => 0.25f * Mathf.Exp(-t * 18f) * (0.5f + 0.5f * (float)r.NextDouble()));
            AddTo(x, th, 0.9f); AddTo(x, cr, 1f, 0.01f);
            return x;
        });
        Add("jump", 2, 0.5f, r =>
        {
            float d = 0.2f;
            float[] n = Filt(Noise(r, d), 2, t => 1000f, 0.8f); EnvFn(n, t => Mathf.Sin(Mathf.PI * t / d) * 0.6f);
            float[] v = Voice(r, d, t => Mathf.Lerp(110f, 150f, t / d), FA, 0.5f, 0f, 0f, 0.02f, 0.05f, 1f, 0.2f, null);
            AddTo(n, v, 0.6f);
            return n;
        });
        Add("land", 2, 0.65f, r =>
        {
            float[] x = Osc(0.3f, t => 85f, 0); Env(x, 0.002f, 0.07f);
            float[] n = Filt(Noise(r, 0.2f), 0, t => 550f, 0.8f); Env(n, 0.002f, 0.06f);
            AddTo(x, n, 0.8f);
            return x;
        });
        Add("dash", 2, 0.6f, r =>
        {
            float d = 0.32f;
            float[] n = Filt(Noise(r, d), 2, t => Mathf.Lerp(500f, 2600f, t / d), 0.9f); EnvFn(n, t => Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(Mathf.Pow(t / d, 0.7f))), 1.3f));
            float[] c = Filt(Noise(r, d), 2, t => 300f, 0.7f); EnvFn(c, t => 0.6f * Mathf.Sin(Mathf.PI * t / d)); AddTo(n, c);
            return n;
        });
        Add("player_hurt", 4, 0.85f, r =>
        {
            float f = Rnd(r, 105f, 135f);
            float[] v = Voice(r, 0.38f, t => Mathf.Lerp(f * 1.25f, f * 0.8f, t / 0.38f), FO, 0.25f, 5f, 0.02f, 0.02f, 0.12f, 1f, 0.5f, null);
            return v;
        });
        Add("player_death", 2, 0.9f, r =>
        {
            float[] v = Voice(r, 1.1f, t => Mathf.Lerp(130f, 55f, t / 1.1f), FA, 0.4f, 4f, 0.02f, 0.03f, 0.4f, 1f, 0.5f, t => Mathf.Lerp(1.1f, 0.75f, t / 1.1f));
            float[] th = Osc(0.4f, t => 70f, 0); Env(th, 0.002f, 0.1f); AddTo(v, th, 0.9f, 0.85f);
            return v;
        });
        Add("heartbeat", 1, 0.8f, r =>
        {
            float[] x = Silence(0.95f);
            float[] a = Osc(0.3f, t => Mathf.Lerp(70f, 45f, Mathf.Clamp01(t * 6f)), 0); Env(a, 0.004f, 0.07f);
            AddTo(x, a, 1f, 0f); AddTo(x, a, 0.7f, 0.2f);
            return x;
        }, true);

        // ------------------------------------------------------------- goblin voice
        Add("goblin_aggro", 3, 0.85f, r =>
        {
            float[] x = Silence(1.0f);
            float f = Rnd(r, 380f, 480f);
            for (int i = 0; i < 4; i++)
            {
                float st = i * 0.16f; float ff = f * (1f - i * 0.06f);
                float[] v = Voice(r, 0.14f, t => ff * (1f + 0.15f * (t / 0.14f)), i % 2 == 0 ? FI : FA, 0.3f, 9f, 0.04f, 0.01f, 0.04f, 1f, 0.5f, null);
                AddTo(x, v, 1f, st);
            }
            float[] shr = Voice(r, 0.4f, t => Mathf.Lerp(550f, 380f, t / 0.4f), FA, 0.4f, 10f, 0.05f, 0.03f, 0.15f, 1f, 0.7f, null); AddTo(x, shr, 0.8f, 0.55f);
            return Echo(x, 0.15f, 0.12f);
        });
        Add("goblin_attack", 3, 0.9f, r =>
        {
            float f = Rnd(r, 190f, 240f);
            float[] v = Voice(r, 0.42f, t => Mathf.Lerp(f, f * 0.75f, t / 0.42f), FA, 0.45f, 0f, 0f, 0.05f, 0.1f, 1f, 1.2f, null);
            float[] gr = Osc(0.42f, t => 42f, 1); for (int i = 0; i < v.Length; i++) v[i] *= 0.6f + 0.5f * gr[i];
            return v;
        });
        Add("goblin_hurt", 3, 0.85f, r =>
        {
            float f = Rnd(r, 430f, 560f);
            return Voice(r, 0.34f, t => Mathf.Lerp(f, f * 0.55f, t / 0.34f), FI, 0.25f, 11f, 0.05f, 0.02f, 0.1f, 1f, 0.6f, null);
        });
        Add("goblin_death", 2, 0.9f, r =>
        {
            float[] v = Voice(r, 1.0f, t => Mathf.Lerp(330f, 80f, t / 1.0f), FA, 0.5f, 8f, 0.06f, 0.03f, 0.35f, 1f, 0.9f, t => Mathf.Lerp(1.1f, 0.7f, t / 1.0f));
            float[] g = Filt(Noise(r, 1.0f), 2, t => 600f, 2f); float[] am = Osc(1.0f, t => 26f, 0);
            for (int i = 0; i < g.Length; i++) g[i] *= 0.5f + 0.5f * am[i];
            EnvFn(g, t => 0.4f * Mathf.Clamp01((t - 0.3f) * 3f) * Mathf.Clamp01((1f - t) * 3f));
            AddTo(v, g);
            return Echo(v, 0.12f, 0.1f);
        });
        Add("goblin_idle", 3, 0.5f, r =>
        {
            float[] x = Silence(1.0f);
            float f = Rnd(r, 150f, 200f);
            for (int i = 0; i < 3; i++)
            {
                float[] v = Voice(r, 0.16f, t => f * (1f - 0.1f * i) * (1f + 0.12f * Mathf.Sin(t * 20f)), FA, 0.5f, 0f, 0f, 0.02f, 0.06f, 0.8f, 0.3f, null);
                AddTo(x, v, 1f - i * 0.15f, 0.1f + i * 0.26f);
            }
            return x;
        });
        Add("goblin_step", 4, 0.28f, r =>
        {
            float gsf = Rnd(r, 95f, 120f); float[] x = Osc(0.2f, t => gsf, 0); Env(x, 0.002f, 0.04f);
            float[] n = Filt(Noise(r, 0.15f), 0, t => 900f, 0.8f); Env(n, 0.002f, 0.03f);
            AddTo(x, n, 0.8f);
            return x;
        });

        // ------------------------------------------------------------- skeleton voice
        Add("skeleton_aggro", 2, 0.75f, r =>
        {
            float d = 1.0f;
            float[] n = Filt(Noise(r, d), 2, t => Mathf.Lerp(1100f, 1900f, t / d), 2f); EnvFn(n, t => Mathf.Sin(Mathf.PI * t / d) * 0.9f);
            float[] g = Osc(d, t => Mathf.Lerp(72f, 58f, t / d), 1); g = Filt(g, 0, t => 420f, 0.9f); EnvFn(g, t => Mathf.Sin(Mathf.PI * t / d));
            AddTo(n, g, 0.9f); AddTo(n, BoneClicks(r, d, 10, 0.5f));
            return n;
        });
        Add("skeleton_attack", 3, 0.85f, r =>
        {
            float f = Rnd(r, 95f, 125f);
            float[] v = Voice(r, 0.5f, t => Mathf.Lerp(f, f * 0.85f, t / 0.5f), FA, 0.9f, 0f, 0f, 0.04f, 0.15f, 1f, 1.5f, null);
            AddTo(v, BoneClicks(r, 0.5f, 5, 0.6f));
            return v;
        });
        Add("skeleton_hurt", 3, 0.8f, r =>
        {
            float[] x = BoneClicks(r, 0.3f, 7, 1f);
            float[] v = Voice(r, 0.25f, t => Mathf.Lerp(150f, 100f, t / 0.25f), FA, 0.9f, 0f, 0f, 0.01f, 0.08f, 0.8f, 1.2f, null);
            AddTo(x, v, 0.7f);
            return x;
        });
        Add("skeleton_death", 2, 0.95f, r =>
        {
            float d = 1.7f;
            float[] x = Silence(d);
            float t0 = 0.05f; int n = 0;
            while (t0 < 1.4f)
            {
                float f = Rnd(r, 700f, 3000f);
                float[] p = Osc(0.2f, t => f, 0); Env(p, 0.0006f, Rnd(r, 0.012f, 0.04f));
                AddTo(x, p, Mathf.Exp(-t0 * 1.6f) * Rnd(r, 0.5f, 1f), t0);
                t0 += Rnd(r, 0.012f, 0.07f) * (1f + n * 0.06f); n++;
            }
            float[] v = Voice(r, 0.7f, t => Mathf.Lerp(105f, 48f, t / 0.7f), FA, 0.9f, 0f, 0f, 0.03f, 0.3f, 1f, 1.4f, null); AddTo(x, v, 0.8f, 0f);
            float[] th = Osc(0.3f, t => 75f, 0); Env(th, 0.003f, 0.09f); AddTo(x, th, 0.8f, 0.12f);
            return x;
        });
        Add("skeleton_idle", 3, 0.4f, r =>
        {
            float d = 0.9f;
            float[] x = BoneClicks(r, d, 6, 0.6f);
            float[] n = Filt(Noise(r, d), 2, t => 1800f, 2f); EnvFn(n, t => 0.3f * Mathf.Sin(Mathf.PI * t / d));
            AddTo(x, n);
            return x;
        });
        Add("skeleton_step", 4, 0.35f, r =>
        {
            float[] x = Silence(0.2f);
            for (int i = 0; i < 2; i++)
            {
                float f = Rnd(r, 1000f, 2200f);
                float[] p = Osc(0.1f, t => f, 0); Env(p, 0.0006f, 0.018f); AddTo(x, p, 0.7f, i * 0.025f);
            }
            float[] n = Filt(Noise(r, 0.1f), 1, t => 1500f, 0.8f); Env(n, 0.0005f, 0.012f); AddTo(x, n, 0.7f);
            float[] th = Osc(0.1f, t => 100f, 0); Env(th, 0.001f, 0.03f); AddTo(x, th, 0.5f);
            return x;
        });

        // ------------------------------------------------------------- wraith voice (cold, echoing)
        Add("wraith_aggro", 2, 0.8f, r =>
        {
            float d = 1.7f; float f = Rnd(r, 280f, 340f);
            float[] v = Voice(r, d, t => f * (1f + 0.55f * Mathf.Sin(Mathf.PI * Mathf.Pow(t / d, 0.8f))), FO, 0.55f, 5f, 0.03f, 0.1f, 0.5f, 1f, 0.2f, t => Mathf.Lerp(0.8f, 1.5f, Mathf.Sin(Mathf.PI * t / d)));
            float[] h = Filt(Noise(r, d), 1, t => 3000f, 0.8f); EnvFn(h, t => 0.15f * Mathf.Sin(Mathf.PI * t / d)); AddTo(v, h);
            return Echo(v, 0.6f, 0.5f);
        });
        Add("wraith_attack", 3, 0.9f, r =>
        {
            float f = Rnd(r, 620f, 760f);
            float[] v = Voice(r, 0.6f, t => Mathf.Lerp(f, f * 1.4f, Mathf.Sin(Mathf.PI * t / 0.6f)), FE, 0.65f, 6f, 0.03f, 0.04f, 0.2f, 1f, 0.9f, null);
            float[] h = Filt(Noise(r, 0.6f), 1, t => 2500f, 0.8f); EnvFn(h, t => 0.4f * Mathf.Sin(Mathf.PI * t / 0.6f)); AddTo(v, h);
            return Echo(v, 0.45f, 0.35f);
        });
        Add("wraith_hurt", 3, 0.85f, r =>
        {
            float f = Rnd(r, 480f, 620f);
            float[] v = Voice(r, 0.65f, t => Mathf.Lerp(f, f * 0.45f, t / 0.65f), FO, 0.5f, 7f, 0.04f, 0.02f, 0.3f, 1f, 0.7f, null);
            return Echo(v, 0.5f, 0.4f);
        });
        Add("wraith_death", 2, 0.95f, r =>
        {
            float d = 2.3f;
            float[] v = Voice(r, d, t => Mathf.Lerp(520f, 70f, Mathf.Pow(t / d, 0.7f)), FO, 0.65f, 4f, 0.03f, 0.05f, 1.0f, 1f, 0.4f, t => Mathf.Lerp(1.4f, 0.6f, t / d));
            float[] h = Filt(Noise(r, d), 2, t => Mathf.Lerp(3000f, 600f, t / d), 1.2f); EnvFn(h, t => 0.5f * Mathf.Clamp01(t * 2f) * Mathf.Clamp01((d - t) / 0.8f)); AddTo(v, h);
            return Echo(v, 0.8f, 0.6f);
        });
        Add("wraith_idle", 3, 0.5f, r =>
        {
            float d = 1.6f;
            float[] v = Voice(r, d, t => 0f, FE, 1f, 0f, 0f, 0.3f, 0.5f, 0f, 0.1f, t => 0.8f + 0.9f * Mathf.Sin(t * 3f + (float)r.NextDouble()));
            return Echo(v, 0.55f, 0.4f);
        });
        Add("wraith_step", 3, 0.22f, r =>
        {
            float d = 0.35f;
            float[] n = Filt(Noise(r, d), 2, t => 450f, 0.9f); EnvFn(n, t => Mathf.Sin(Mathf.PI * t / d) * 0.8f);
            return n;
        });

        // ------------------------------------------------------------- wraith mage voice (deep chant)
        Add("mage_aggro", 2, 0.8f, r =>
        {
            float d = 1.5f; float f = Rnd(r, 100f, 120f);
            float[] v = Voice(r, d, t => f * (1f + 0.15f * Mathf.Sin(t * 3f)), FO, 0.3f, 4f, 0.015f, 0.2f, 0.4f, 1f, 0.2f, null);
            float[] v2 = Voice(r, d, t => f * 1.5f, FA, 0.3f, 4.5f, 0.015f, 0.25f, 0.4f, 1f, 0.1f, null);
            AddTo(v, v2, 0.5f);
            return Echo(v, 0.6f, 0.5f);
        });
        Add("mage_cast", 3, 0.85f, r =>
        {
            float d = 0.95f; float f = Rnd(r, 130f, 160f);
            float[] v = Voice(r, d, t => Mathf.Lerp(f, f * 2f, t / d), FA, 0.6f, 6f, 0.02f, 0.1f, 0.12f, 1f, 0.4f, t => Mathf.Lerp(0.7f, 1.3f, t / d));
            float[] h = Filt(Noise(r, d), 2, t => Mathf.Lerp(900f, 3200f, t / d), 1.2f); EnvFn(h, t => 0.4f * t / d); AddTo(v, h);
            return Echo(v, 0.5f, 0.4f);
        });
        Add("mage_hurt", 3, 0.85f, r =>
        {
            float f = Rnd(r, 220f, 280f);
            float[] v = Voice(r, 0.5f, t => Mathf.Lerp(f, f * 0.5f, t / 0.5f), FO, 0.45f, 6f, 0.03f, 0.02f, 0.2f, 1f, 0.8f, null);
            return Echo(v, 0.45f, 0.35f);
        });
        Add("mage_death", 2, 0.95f, r =>
        {
            float d = 2.0f;
            float[] v = Voice(r, d, t => Mathf.Lerp(260f, 50f, t / d), FO, 0.6f, 4f, 0.03f, 0.04f, 0.8f, 1f, 0.5f, t => Mathf.Lerp(1.2f, 0.6f, t / d));
            float[] w = Osc(0.5f, t => 60f, 0); Env(w, 0.01f, 0.2f); AddTo(v, w, 0.6f, 1.2f);
            return Echo(v, 0.8f, 0.6f);
        });
        Add("mage_idle", 3, 0.4f, r =>
        {
            float d = 1.3f; float f = Rnd(r, 90f, 115f);
            float[] v = Voice(r, d, t => f * (1f + 0.08f * Mathf.Sin(t * 7f)), FO, 0.6f, 3f, 0.02f, 0.25f, 0.4f, 0.8f, 0.1f, t => 0.8f + 0.4f * Mathf.Sin(t * 5f));
            return Echo(v, 0.5f, 0.4f);
        });
        Add("mage_step", 3, 0.22f, r =>
        {
            float d = 0.35f;
            float[] n = Filt(Noise(r, d), 2, t => 380f, 0.9f); EnvFn(n, t => Mathf.Sin(Mathf.PI * t / d) * 0.8f);
            return n;
        });

        // ------------------------------------------------------------- ambience
        Add("amb_wind", 1, 0.5f, r =>
        {
            float d = 10f;
            float[] g = Filt(Noise(r, d), 0, t => 0.35f, 0.7f); Normalize(g, 1f);
            float[] n = Filt(Noise(r, d), 2, t => 420f, 0.6f);
            float[] hi = Filt(Noise(r, d), 2, t => 1700f, 0.7f);
            for (int i = 0; i < n.Length; i++) n[i] = n[i] * (0.35f + 0.65f * Mathf.Abs(g[i])) + hi[i] * 0.15f * Mathf.Abs(g[i]);
            return Loopify(n, 1.0f);
        }, true);
        Add("amb_forest", 1, 0.35f, r =>
        {
            float d = 8f;
            float[] a = Osc(d, t => 55f, 0), b = Osc(d, t => 82.7f, 0), c = Osc(d, t => 110.3f, 0);
            AddTo(a, b, 0.5f); AddTo(a, c, 0.25f);
            float[] n = Filt(Noise(r, d), 0, t => 220f, 0.7f); AddTo(a, n, 1.2f);
            return Loopify(a, 0.8f);
        }, true);
        Add("amb_crickets", 1, 0.18f, r =>
        {
            float d = 5f;
            float[] x = Silence(d);
            for (int c = 0; c < 5; c++)
            {
                float f = Rnd(r, 3800f, 4800f), rate = Rnd(r, 13f, 19f), st = Rnd(r, 0f, 3f), len = Rnd(r, 0.6f, 1.6f);
                float[] s = Osc(len, t => f, 0);
                EnvFn(s, t => Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * rate * 2f * Mathf.PI), 3f) * Mathf.Sin(Mathf.PI * t / len));
                AddTo(x, s, 0.5f, st);
            }
            return Loopify(x, 0.5f);
        }, true);
        Add("amb_owl", 2, 0.35f, r =>
        {
            float f = Rnd(r, 300f, 380f);
            float[] x = Silence(2.0f);
            float[] h1 = Hoot(f, 0.35f), h2 = Hoot(f * 0.93f, 0.5f);
            AddTo(x, h1, 1f, 0.1f); AddTo(x, h2, 0.9f, 0.7f);
            return Echo(x, 0.6f, 0.5f);
        });
        Add("amb_creak", 3, 0.3f, r =>
        {
            float d = Rnd(r, 0.8f, 1.2f);
            float[] s = Osc(d, t => 55f + 25f * Mathf.Sin(t * 5f) + t * 15f, 1);
            s = Filt(s, 2, t => 380f + 250f * Mathf.Sin(t * 4f), 3f);
            EnvFn(s, t => Mathf.Sin(Mathf.PI * t / d));
            return s;
        });
        Add("amb_ember", 4, 0.3f, r =>
        {
            float[] x = Crackle(r, 0.4f, 28, 1f);
            return x;
        });
        Add("amb_branch", 2, 0.4f, r =>
        {
            float[] x = Filt(Noise(r, 0.3f), 1, t => 1500f, 0.9f); Env(x, 0.0004f, 0.02f);
            float[] p = Osc(0.3f, t => Rnd(r, 900f, 1400f), 0); Env(p, 0.0005f, 0.03f); AddTo(x, p, 0.3f);
            return Echo(x, 0.5f, 0.3f);
        });
    }

    // ================================================================== V2: darker, more restrained recipes (override V1 by name)

    static float[] Slow(System.Random r, float d, float hz)
    {
        float[] g = Filt(Noise(r, d), 0, t => hz, 0.7f); Normalize(g, 1f);
        for (int i = 0; i < g.Length; i++) g[i] = 0.5f + 0.5f * g[i];
        return g;
    }

    static float[] Growl(System.Random r, float d, Func<float, float> f0, float[,] forms, float rasp, float breath, float atk, float rel, float drive)
    {
        float[] v = Voice(r, d, f0, forms, breath, 0f, 0f, atk, rel, 1f, drive, null);
        float[] am = Osc(d, t => rasp * (1f + 0.15f * Mathf.Sin(t * 13f)), 1);
        for (int i = 0; i < v.Length; i++) v[i] *= 0.35f + 0.65f * Mathf.Pow(0.5f + 0.5f * am[i], 1.5f);
        return v;
    }

    static float[] Wail(System.Random r, float d, Func<float, float> f0, float breath, float atk, float rel)
    {
        float[] v = Voice(r, d, f0, FE, breath, 0f, 0f, atk, rel, 1f, 1.2f, null);
        float[] v2 = Voice(r, d, t => f0(t) * 1.012f, FE, breath * 0.5f, 0f, 0f, atk, rel, 1f, 1.2f, null);
        float[] sub = Osc(d, t => f0(t) * 0.5f, 0); EnvFn(sub, t => 0.25f * Mathf.Clamp01(t / Mathf.Max(0.001f, atk)) * Mathf.Clamp01((d - t) / Mathf.Max(0.001f, rel)));
        float[] sh = Filt(Noise(r, d), 2, t => 3200f, 4f); EnvFn(sh, t => 0.35f * Mathf.Clamp01(t / Mathf.Max(0.001f, atk)) * Mathf.Clamp01((d - t) / Mathf.Max(0.001f, rel)));
        AddTo(v, v2, 0.8f); AddTo(v, sub, 1f); AddTo(v, sh, 1f);
        return v;
    }

    static void RegisterV2()
    {
        // ---- ambience: no tonal drone any more, only moving air
        Add("amb_wind", 1, 0.45f, r =>
        {
            float d = 12f;
            float[] g = Slow(r, d, 0.16f);
            float[] body = Filt(Noise(r, d), 0, t => 450f + 650f * g[Mathf.Min(g.Length - 1, (int)(t * SR))], 0.6f);
            body = Filt(body, 1, t => 120f, 0.7f);
            float[] whis = Filt(Noise(r, d), 2, t => 760f + 300f * g[Mathf.Min(g.Length - 1, (int)(t * SR))], 7f);
            for (int i = 0; i < body.Length; i++) { body[i] *= 0.2f + 0.9f * g[i]; whis[i] *= g[i] * g[i]; }
            AddTo(body, whis, 0.3f);
            return Loopify(body, 2.5f);
        }, true);
        Add("amb_forest", 1, 0.2f, r =>
        {
            float d = 10f;
            float[] g = Slow(r, d, 0.35f);
            float[] n = Filt(Noise(r, d), 2, t => 1800f, 0.5f);
            n = Filt(n, 1, t => 400f, 0.7f);
            for (int i = 0; i < n.Length; i++) n[i] *= 0.15f + 0.85f * g[i];
            return Loopify(n, 2f);
        }, true);
        Add("amb_creak", 3, 0.25f, r =>
        {
            float d = Rnd(r, 0.9f, 1.5f); float f0 = Rnd(r, 110f, 180f);
            float[] s = Osc(d, t => f0 * (1f + 0.5f * Mathf.Sin(t * 3.1f) + 0.3f * t), 1);
            s = Filt(s, 2, t => 700f + 300f * Mathf.Sin(t * 5f), 4f);
            float[] slip = Osc(d, t => 38f + 10f * Mathf.Sin(t * 7f), 1);
            for (int i = 0; i < s.Length; i++) s[i] *= Mathf.Pow(0.5f * slip[i] + 0.5f, 2f);
            EnvFn(s, t => Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d)));
            return Echo(s, 0.35f, 0.3f);
        });

        // ---- goblin: gravelly, low and brutal instead of cartoon syllables
        float[,] FG = { { 500f, 90f, 1f }, { 1500f, 120f, 0.5f }, { 2500f, 160f, 0.25f } };
        Add("goblin_aggro", 3, 0.8f, r =>
        {
            float d = 1.1f, f = Rnd(r, 120f, 160f);
            float[] v = Growl(r, d, t => f * (1f + 0.5f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d))), FG, Rnd(r, 45f, 65f), 0.5f, 0.12f, 0.35f, 1.6f);
            float[] h = Filt(Noise(r, d), 2, t => 2600f, 1.2f); EnvFn(h, t => 0.25f * Mathf.Clamp01((t - 0.5f) * 3f) * Mathf.Clamp01((d - t) * 4f));
            AddTo(v, h);
            return Echo(v, 0.15f, 0.15f);
        });
        Add("goblin_attack", 3, 0.9f, r =>
        {
            float d = 0.5f, f = Rnd(r, 150f, 190f);
            float[] v = Growl(r, d, t => Mathf.Lerp(f, f * 0.7f, t / d), FG, Rnd(r, 40f, 55f), 0.6f, 0.03f, 0.15f, 2f);
            return v;
        });
        Add("goblin_hurt", 3, 0.85f, r =>
        {
            float d = 0.32f, f = Rnd(r, 240f, 300f);
            return Growl(r, d, t => Mathf.Lerp(f, f * 0.6f, t / d), FG, Rnd(r, 28f, 38f), 0.4f, 0.01f, 0.12f, 1.8f);
        });
        Add("goblin_death", 2, 0.9f, r =>
        {
            float d = 1.1f;
            float[] v = Growl(r, d, t => Mathf.Lerp(210f, 60f, Mathf.Pow(t / d, 0.8f)), FG, 32f, 0.5f, 0.02f, 0.45f, 1.6f);
            float[] g = Filt(Noise(r, d), 2, t => 500f, 2f); float[] am = Osc(d, t => 18f, 0);
            for (int i = 0; i < g.Length; i++) g[i] *= 0.5f + 0.5f * am[i];
            EnvFn(g, t => 0.5f * Mathf.Clamp01((t - 0.3f) * 3f) * Mathf.Clamp01((d - t) * 2.5f));
            AddTo(v, g);
            return Echo(v, 0.15f, 0.15f);
        });
        Add("goblin_idle", 3, 0.4f, r =>
        {
            float d = 1.0f, f = Rnd(r, 90f, 120f);
            return Growl(r, d, t => f * (1f + 0.05f * Mathf.Sin(t * 6f)), FG, 20f, 0.9f, 0.25f, 0.35f, 1.2f);
        });

        // ---- skeleton: bone, dry air, no voice
        Add("skeleton_aggro", 2, 0.7f, r =>
        {
            float d = 1.0f;
            float[] x = BoneClicks(r, d, 22, 0.8f);
            float[] h = Filt(Noise(r, d), 2, t => 2400f, 2f); EnvFn(h, t => 0.35f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d)));
            AddTo(x, h);
            return Echo(x, 0.25f, 0.2f);
        });
        Add("skeleton_attack", 3, 0.8f, r =>
        {
            float d = 0.5f;
            float[] x = BoneClicks(r, d, 9, 0.9f);
            float[] h = Filt(Noise(r, d), 2, t => Mathf.Lerp(1500f, 3500f, t / d), 1.2f); EnvFn(h, t => 0.6f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d)));
            float[] lo = Filt(Noise(r, d), 0, t => 300f, 0.7f); EnvFn(lo, t => 0.5f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d)));
            AddTo(x, h); AddTo(x, lo);
            return x;
        });

        // ---- wraith: cold, wavering wails without the cartoon vibrato
        Add("wraith_aggro", 2, 0.75f, r =>
        {
            float d = 1.8f, f = Rnd(r, 250f, 320f);
            float[] v = Wail(r, d, t => f * (1f + 0.35f * Mathf.Sin(Mathf.PI * Mathf.Pow(Mathf.Clamp01(t / d), 0.8f))), 0.5f, 0.4f, 0.7f);
            return Echo(v, 0.5f, 0.45f);
        });
        Add("wraith_attack", 3, 0.85f, r =>
        {
            float d = 0.55f, f = Rnd(r, 480f, 560f);
            float[] v = Wail(r, d, t => Mathf.Lerp(f, f * 1.45f, t / d), 0.6f, 0.03f, 0.2f);
            return Echo(v, 0.4f, 0.3f);
        });
        Add("wraith_hurt", 3, 0.8f, r =>
        {
            float d = 0.7f, f = Rnd(r, 420f, 500f);
            float[] v = Wail(r, d, t => Mathf.Lerp(f, f * 0.45f, t / d), 0.5f, 0.02f, 0.3f);
            return Echo(v, 0.45f, 0.35f);
        });
        Add("wraith_death", 2, 0.9f, r =>
        {
            float d = 2.4f;
            float[] v = Wail(r, d, t => Mathf.Lerp(420f, 60f, Mathf.Pow(t / d, 0.7f)), 0.6f, 0.05f, 1.2f);
            return Echo(v, 0.75f, 0.6f);
        });

        // ---- footsteps: soft, dull, on dry earth and leaves (short, no pitched ping, no hiss)
        Add("step", 6, 0.55f, r =>
        {
            float[] x = Osc(0.25f, t => Mathf.Lerp(95f, 55f, Mathf.Clamp01(t * 14f)), 0); Env(x, 0.003f, 0.035f);
            float lp = Rnd(r, 500f, 800f);
            float[] body = Filt(Noise(r, 0.2f), 0, t => lp, 0.7f); Env(body, 0.004f, 0.03f);
            float lf = Rnd(r, 1200f, 1800f);
            float[] leaf = Filt(Filt(Noise(r, 0.15f), 2, t => lf, 0.8f), 1, t => 700f, 0.7f); Env(leaf, 0.006f, 0.022f);
            AddTo(x, body, 0.9f); AddTo(x, leaf, 0.25f, 0.012f);
            return x;
        });
        Add("goblin_step", 4, 0.4f, r =>
        {
            float[] x = Osc(0.2f, t => Mathf.Lerp(120f, 70f, Mathf.Clamp01(t * 16f)), 0); Env(x, 0.003f, 0.028f);
            float[] n = Filt(Noise(r, 0.15f), 0, t => 650f, 0.7f); Env(n, 0.004f, 0.025f);
            AddTo(x, n, 0.8f);
            return x;
        });
        Add("skeleton_step", 4, 0.4f, r =>
        {
            float[] x = Osc(0.2f, t => Mathf.Lerp(150f, 90f, Mathf.Clamp01(t * 20f)), 0); Env(x, 0.002f, 0.022f);
            float nf = Rnd(r, 900f, 1300f);
            float[] n = Filt(Noise(r, 0.1f), 2, t => nf, 0.9f); Env(n, 0.001f, 0.014f);
            float[] n2 = Filt(Noise(r, 0.1f), 0, t => 500f, 0.7f); Env(n2, 0.002f, 0.02f);
            AddTo(x, n, 0.5f, 0.004f); AddTo(x, n2, 0.6f);
            return x;
        });

        // ---- player body: no vocal "aah" any more
        Add("jump", 2, 0.4f, r =>
        {
            float d = 0.24f;
            float[] n = Filt(Noise(r, d), 2, t => 900f, 0.7f); EnvFn(n, t => Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d)) * 0.8f);
            return n;
        });
        Add("player_hurt", 4, 0.85f, r =>
        {
            float f = Rnd(r, 95f, 125f);
            float[] v = Voice(r, 0.26f, t => Mathf.Lerp(f * 1.1f, f * 0.8f, t / 0.26f), FA, 0.55f, 0f, 0f, 0.01f, 0.1f, 1f, 1.8f, null);
            float[] th = Osc(0.2f, t => 70f, 0); Env(th, 0.002f, 0.05f); AddTo(v, th, 0.8f);
            return v;
        });
    }

    // ================================================================== composite builders

    static readonly float[,] FA = { { 750f, 90f, 1f }, { 1200f, 110f, 0.6f }, { 2600f, 160f, 0.3f } };
    static readonly float[,] FO = { { 450f, 80f, 1f }, { 850f, 90f, 0.5f }, { 2400f, 150f, 0.15f } };
    static readonly float[,] FI = { { 320f, 70f, 1f }, { 2200f, 150f, 0.7f }, { 3000f, 200f, 0.4f } };
    static readonly float[,] FE = { { 500f, 80f, 1f }, { 1800f, 130f, 0.6f }, { 2500f, 170f, 0.3f } };

    static float[] Explosion(System.Random r, float d, float pitch, float size)
    {
        float[] x = Filt(Noise(r, d), 0, t => Mathf.Lerp(2200f, 160f, Mathf.Clamp01(t / (d * 0.7f))) * pitch, 0.7f);
        Env(x, 0.002f, 0.28f * size);
        float[] s = Osc(d, t => Mathf.Lerp(90f, 32f, Mathf.Clamp01(t * 3f / size)) * pitch, 0); Env(s, 0.002f, 0.3f * size);
        float[] cl = Filt(Noise(r, d), 1, t => 1400f, 0.8f); Env(cl, 0.0005f, 0.03f);
        AddTo(x, s, 1.2f); AddTo(x, cl, 0.5f);
        AddTo(x, Crackle(r, d, (int)(40 * size), 0.5f), 0.6f, 0.15f);
        Drive(x, 1.8f);
        return Echo(x, 0.3f * size, 0.2f * size);
    }

    static float[] Crackle(System.Random r, float d, int count, float amp)
    {
        float[] x = Silence(d);
        for (int i = 0; i < count; i++)
        {
            float at = Rnd(r, 0f, d * 0.95f);
            float cf = Rnd(r, 1500f, 4000f); float[] p = Filt(Noise(r, 0.05f), 1, t => cf, 0.8f); Env(p, 0.0003f, Rnd(r, 0.002f, 0.01f));
            AddTo(x, p, amp * Rnd(r, 0.2f, 1f), at);
        }
        return x;
    }

    static float[] BoneClicks(System.Random r, float d, int count, float amp)
    {
        float[] x = Silence(d);
        for (int i = 0; i < count; i++)
        {
            float f = Rnd(r, 700f, 3200f);
            float[] p = Osc(0.1f, t => f, 0); Env(p, 0.0005f, Rnd(r, 0.008f, 0.03f));
            AddTo(x, p, amp * Rnd(r, 0.3f, 1f), Rnd(r, 0f, d * 0.9f));
        }
        return x;
    }

    static float[] Hoot(float f, float d)
    {
        float[] s = Osc(d, t => f * (1f - 0.1f * t / d), 0); float[] h2 = Osc(d, t => f * 2f, 0);
        AddTo(s, h2, 0.15f);
        EnvFn(s, t => Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d)), 1.5f));
        return s;
    }

    // Formant voice: glottal-ish saw through parallel resonators, optional breath noise.
    static float[] Voice(System.Random r, float d, Func<float, float> f0, float[,] forms, float breath, float vibHz, float vibDepth,
                         float atk, float rel, float voiced, float drive, Func<float, float> fscale)
    {
        int n = (int)(d * SR);
        float[] src = new float[n];
        float ph = 0f;
        float ph2 = (float)r.NextDouble() * 6.28f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float f = f0(t) * (1f + vibDepth * Mathf.Sin(t * vibHz * 6.2832f + ph2));
            ph += Mathf.Max(0f, f) / SR; ph -= Mathf.Floor(ph);
            float saw = 2f * ph - 1f;
            float pulse = ph < 0.4f ? 1f : -0.3f;
            float noise = (float)r.NextDouble() * 2f - 1f;
            src[i] = voiced * (0.7f * saw + 0.3f * pulse) + breath * noise;
        }
        float[] outp = new float[n];
        for (int k = 0; k < forms.GetLength(0); k++)
        {
            float fk = forms[k, 0], bw = forms[k, 1], g = forms[k, 2];
            float[] b = Filt(src, 2, t => fk * (fscale != null ? fscale(t) : 1f), Mathf.Max(1f, fk / bw));
            AddTo(outp, b, g * 1.5f);
        }
        if (drive > 1f) Drive(outp, drive);
        EnvFn(outp, t => Mathf.Clamp01(t / Mathf.Max(0.001f, atk)) * Mathf.Clamp01((d - t) / Mathf.Max(0.001f, rel)));
        return outp;
    }

    // ================================================================== DSP primitives

    static float Rnd(System.Random r, float a, float b) { return a + (float)r.NextDouble() * (b - a); }
    static float[] Silence(float sec) { return new float[Mathf.Max(1, (int)(sec * SR))]; }

    static float[] Noise(System.Random r, float sec)
    {
        float[] x = Silence(sec);
        for (int i = 0; i < x.Length; i++) x[i] = (float)r.NextDouble() * 2f - 1f;
        return x;
    }

    // wave: 0 sine, 1 saw
    static float[] Osc(float sec, Func<float, float> freq, int wave)
    {
        float[] x = Silence(sec);
        float ph = 0f;
        for (int i = 0; i < x.Length; i++)
        {
            float t = i / (float)SR;
            ph += freq(t) / SR; ph -= Mathf.Floor(ph);
            x[i] = wave == 0 ? Mathf.Sin(ph * 6.2831853f) : (2f * ph - 1f);
        }
        return x;
    }

    // type 0 low-pass, 1 high-pass, 2 band-pass (RBJ biquad, cutoff may vary with time)
    static float[] Filt(float[] x, int type, Func<float, float> fc, float q)
    {
        float[] y = new float[x.Length];
        float x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        float b0 = 0, b1 = 0, b2 = 0, a1 = 0, a2 = 0;
        for (int i = 0; i < x.Length; i++)
        {
            if ((i & 15) == 0)
            {
                float f = Mathf.Clamp(fc(i / (float)SR), 18f, SR * 0.45f);
                float w0 = 6.2831853f * f / SR, c = Mathf.Cos(w0), al = Mathf.Sin(w0) / (2f * Mathf.Max(0.1f, q));
                float a0 = 1f + al;
                if (type == 0) { b0 = (1 - c) / 2; b1 = 1 - c; b2 = (1 - c) / 2; }
                else if (type == 1) { b0 = (1 + c) / 2; b1 = -(1 + c); b2 = (1 + c) / 2; }
                else { b0 = al; b1 = 0; b2 = -al; }
                a1 = -2 * c / a0; a2 = (1 - al) / a0; b0 /= a0; b1 /= a0; b2 /= a0;
            }
            float v = b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x[i]; y2 = y1; y1 = v; y[i] = v;
        }
        return y;
    }

    static void Env(float[] x, float atk, float tau)
    {
        for (int i = 0; i < x.Length; i++)
        {
            float t = i / (float)SR;
            x[i] *= Mathf.Clamp01(t / Mathf.Max(0.0001f, atk)) * Mathf.Exp(-t / Mathf.Max(0.0001f, tau));
        }
    }

    static void EnvFn(float[] x, Func<float, float> g)
    {
        for (int i = 0; i < x.Length; i++) x[i] *= g(i / (float)SR);
    }

    static void AddTo(float[] dst, float[] src, float gain = 1f, float at = 0f)
    {
        int off = (int)(at * SR);
        for (int i = 0; i < src.Length; i++)
        {
            int j = i + off;
            if (j >= dst.Length) break;
            if (j >= 0) dst[j] += src[i] * gain;
        }
    }

    static void Drive(float[] x, float k)
    {
        float peak = 0.0001f;
        for (int i = 0; i < x.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(x[i]));
        for (int i = 0; i < x.Length; i++) x[i] = (float)Math.Tanh(x[i] / peak * k) / (float)Math.Tanh(k) * peak;
    }

    // simple cave/reverb: parallel feedback combs, dry + wet, tail appended
    static float[] Echo(float[] x, float wet, float tail)
    {
        int extra = (int)(tail * 2f * SR);
        float[] y = new float[x.Length + extra];
        for (int i = 0; i < x.Length; i++) y[i] = x[i];
        int[] delays = { (int)(0.029f * SR), (int)(0.037f * SR), (int)(0.053f * SR), (int)(0.071f * SR) };
        float fb = Mathf.Clamp(0.45f + tail * 0.5f, 0.4f, 0.8f);
        for (int c = 0; c < delays.Length; c++)
        {
            float[] buf = new float[y.Length];
            for (int i = 0; i < y.Length; i++)
            {
                float inp = i < x.Length ? x[i] : 0f;
                float prev = i >= delays[c] ? buf[i - delays[c]] : 0f;
                buf[i] = inp + prev * fb;
            }
            for (int i = 0; i < y.Length; i++) y[i] += buf[i] * wet * 0.25f;
        }
        // fade the very end
        int fade = Mathf.Min(y.Length, (int)(0.1f * SR));
        for (int i = 0; i < fade; i++) y[y.Length - 1 - i] *= i / (float)fade;
        return y;
    }

    static float[] Loopify(float[] x, float xf)
    {
        int f = (int)(xf * SR);
        int n = x.Length - f;
        float[] y = new float[n];
        for (int i = 0; i < n; i++) y[i] = x[i];
        for (int i = 0; i < f; i++)
        {
            float s = i / (float)f;                    // 0 -> 1
            y[i] = x[i] * s + x[n + i] * (1f - s);     // blend the tail into the head
        }
        return y;
    }

    static void Normalize(float[] x, float peak)
    {
        float m = 0.00001f;
        for (int i = 0; i < x.Length; i++) m = Mathf.Max(m, Mathf.Abs(x[i]));
        float g = peak / m;
        for (int i = 0; i < x.Length; i++) x[i] *= g;
        // tiny fade in/out so nothing clicks
        int f = Mathf.Min(x.Length / 2, (int)(0.004f * SR));
        for (int i = 0; i < f; i++) { float s = i / (float)f; x[i] *= s; x[x.Length - 1 - i] *= s; }
    }

    static void WriteWav(string assetPath, float[] x)
    {
        using (FileStream fs = new FileStream(assetPath, FileMode.Create))
        using (BinaryWriter w = new BinaryWriter(fs))
        {
            int dataLen = x.Length * 2;
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + dataLen);
            w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(SR); w.Write(SR * 2); w.Write((short)2); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(dataLen);
            for (int i = 0; i < x.Length; i++) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(x[i] * 32767f), -32768, 32767));
        }
    }
}
