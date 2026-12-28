using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds the playable layout of Emberwood: a start camp with a test station, a lantern-lit path and five points of
// interest (goblin camp, watch tower, graveyard, wraith altar on the hill, ruined temple), each with its own enemies.
// Props are real models made in Blender (Assets/_Project/Models/Level). Anthem > World > Build Level Layout
// Safe to run again: it rebuilds the terrain from its original heights, moves every plant back onto the ground,
// removes what it built before and builds it again.
public static class LevelLayout
{
    const string Root = "LevelLayout";
    const string ModelDir = "Assets/_Project/Models/Level";
    static Material stone, darkStone, wood, magic, cyan, green, red, amber, ember;
    static Terrain terrain;
    static Transform parent;
    static System.Random rnd = new System.Random(11);

    struct Poi { public string name; public Vector2 pos; public float flat; public float clear; }

    static readonly Poi[] pois =
    {
        new Poi { name = "Start",      pos = new Vector2(0f, -72f),   flat = 11f, clear = 14f },
        new Poi { name = "GoblinCamp", pos = new Vector2(-32f, -42f), flat = 11f, clear = 14f },
        new Poi { name = "Tower",      pos = new Vector2(30f, -60f),  flat = 9f,  clear = 12f },
        new Poi { name = "Graveyard",  pos = new Vector2(-55f, 28f),  flat = 12f, clear = 15f },
        new Poi { name = "Altar",      pos = new Vector2(-10f, 2f),   flat = 7f,  clear = 10f },
        new Poi { name = "Temple",     pos = new Vector2(6f, 55f),    flat = 14f, clear = 17f },
    };

    static readonly Vector2[] path =
    {
        new Vector2(0f, -72f), new Vector2(-12f, -60f), new Vector2(-32f, -42f), new Vector2(-40f, -20f),
        new Vector2(-55f, 5f), new Vector2(-55f, 28f), new Vector2(-38f, 22f), new Vector2(-22f, 12f), new Vector2(-10f, 2f),
        new Vector2(-2f, 25f), new Vector2(6f, 55f),
    };
    static readonly Vector2[] branch = { new Vector2(0f, -72f), new Vector2(14f, -66f), new Vector2(30f, -60f) };

    [MenuItem("Anthem/World/Build Level Layout")]
    public static void Build()
    {
        terrain = Terrain.activeTerrain;
        if (terrain == null) { Debug.LogError("No terrain."); return; }

        MakeMaterials();
        ImportModels();
        GameObject old = GameObject.Find(Root);
        if (old != null) Object.DestroyImmediate(old);
        RemoveOldTestEnemies();

        bool grounded = GameObject.Find("LevelLayoutState") != null;
        List<Transform> props = CollectProps();
        float[] prev = new float[props.Count];
        for (int i = 0; i < props.Count; i++)
        {
            Vector3 pp = props[i].position;
            prev[i] = grounded ? H(pp.x, pp.z) : OrigGround(pp.x, pp.z);
        }
        ResetTerrain();
        FlattenTerrain();
        ShiftProps(props, prev);
        ClearVegetation();
        if (!grounded) new GameObject("LevelLayoutState");

        parent = new GameObject(Root).transform;
        EnsureSpawnRoot();
        BuildStart();
        BuildGoblinCamp();
        BuildTower();
        BuildGraveyard();
        BuildAltar();
        BuildTemple();
        BuildLanterns(path, 12f);
        BuildLanterns(branch, 12f);
        BuildManager();
        MovePlayer();

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        Debug.Log("[LevelLayout] Built.");
    }

    // ------------------------------------------------------------------ prep

    static void RemoveOldTestEnemies()
    {
        foreach (string n in new[] { "Goblin", "Skeleton", "SkeletonArcher", "Wraith", "WraithMage", "Enemies" })
        {
            GameObject g;
            while ((g = GameObject.Find(n)) != null && g.transform.parent == null) Object.DestroyImmediate(g);
        }
    }

    static float H(float x, float z) { return terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y; }
    static Vector3 P(float x, float z, float up = 0f) { return new Vector3(x, H(x, z) + up, z); }

    static List<Transform> CollectProps()
    {
        List<Transform> l = new List<Transform>();
        foreach (string group in new[] { "Trees", "Rocks", "Mushrooms", "Flowers" })
        {
            GameObject g = GameObject.Find(group);
            if (g == null) continue;
            foreach (Transform c in g.transform) l.Add(c);
        }
        return l;
    }

    // ground height of the original generated terrain (what every plant was placed on)
    static float OrigGround(float x, float z)
    {
        TerrainData d = terrain.terrainData;
        int res = d.heightmapResolution;
        Vector3 tp = terrain.transform.position;
        float fx = Mathf.Clamp((x - tp.x) / d.size.x * (res - 1), 0f, res - 1.001f);
        float fz = Mathf.Clamp((z - tp.z) / d.size.z * (res - 1), 0f, res - 1.001f);
        int ix = (int)fx, iz = (int)fz;
        float tx = fx - ix, tz = fz - iz;
        float G(int a, int b) { return EmberTerrain.Height(tp.x + a / (float)(res - 1) * d.size.x, tp.z + b / (float)(res - 1) * d.size.z); }
        return Mathf.Lerp(Mathf.Lerp(G(ix, iz), G(ix + 1, iz), tx), Mathf.Lerp(G(ix, iz + 1), G(ix + 1, iz + 1), tx), tz);
    }

    static void ResetTerrain()
    {
        TerrainData d = terrain.terrainData;
        int res = d.heightmapResolution;
        Vector3 tp = terrain.transform.position;
        float[,] hm = new float[res, res];
        for (int zi = 0; zi < res; zi++)
            for (int xi = 0; xi < res; xi++)
                hm[zi, xi] = Mathf.Clamp01((EmberTerrain.Height(tp.x + xi / (float)(res - 1) * d.size.x, tp.z + zi / (float)(res - 1) * d.size.z) - tp.y) / d.size.y);
        d.SetHeights(0, 0, hm);
    }

    static void ShiftProps(List<Transform> props, float[] prev)
    {
        int moved = 0;
        for (int i = 0; i < props.Count; i++)
        {
            if (props[i] == null) continue;
            Vector3 p = props[i].position;
            float dy = H(p.x, p.z) - prev[i];
            if (Mathf.Abs(dy) < 0.002f) continue;
            p.y += dy;
            props[i].position = p;
            moved++;
        }
        Debug.Log("[LevelLayout] Re-grounded " + moved + " props.");
    }

    static void FlattenTerrain()
    {
        TerrainData d = terrain.terrainData;
        int res = d.heightmapResolution;
        float[,] hm = d.GetHeights(0, 0, res, res);
        Vector3 tp = terrain.transform.position;
        float sx = d.size.x, sz = d.size.z, sy = d.size.y;
        foreach (Poi poi in pois)
        {
            float target = (H(poi.pos.x, poi.pos.y) - tp.y) / sy;
            float r1 = poi.flat + 9f;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((poi.pos.x - r1 - tp.x) / sx * (res - 1)));
            int x1 = Mathf.Min(res - 1, Mathf.CeilToInt((poi.pos.x + r1 - tp.x) / sx * (res - 1)));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((poi.pos.y - r1 - tp.z) / sz * (res - 1)));
            int z1 = Mathf.Min(res - 1, Mathf.CeilToInt((poi.pos.y + r1 - tp.z) / sz * (res - 1)));
            for (int zi = z0; zi <= z1; zi++)
                for (int xi = x0; xi <= x1; xi++)
                {
                    float wx = tp.x + xi / (float)(res - 1) * sx;
                    float wz = tp.z + zi / (float)(res - 1) * sz;
                    float dist = Mathf.Sqrt((wx - poi.pos.x) * (wx - poi.pos.x) + (wz - poi.pos.y) * (wz - poi.pos.y));
                    if (dist >= r1) continue;
                    float w = dist <= poi.flat ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (dist - poi.flat) / (r1 - poi.flat));
                    hm[zi, xi] = Mathf.Lerp(hm[zi, xi], target, w);
                }
        }
        d.SetHeights(0, 0, hm);
    }

    static float DistToPath(Vector2 p, Vector2[] pts)
    {
        float best = 1e9f;
        for (int i = 0; i < pts.Length - 1; i++)
        {
            Vector2 a = pts[i], b = pts[i + 1], ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
        }
        return best;
    }

    static bool InZone(Vector2 p)
    {
        foreach (Poi poi in pois) if (Vector2.Distance(p, poi.pos) < poi.clear) return true;
        return DistToPath(p, path) < 3.2f || DistToPath(p, branch) < 3.2f;
    }

    static void ClearVegetation()
    {
        int removed = 0;
        foreach (string group in new[] { "Trees", "Rocks", "Mushrooms", "Flowers" })
        {
            GameObject g = GameObject.Find(group);
            if (g == null) continue;
            for (int i = g.transform.childCount - 1; i >= 0; i--)
            {
                Transform c = g.transform.GetChild(i);
                if (InZone(new Vector2(c.position.x, c.position.z))) { Object.DestroyImmediate(c.gameObject); removed++; }
            }
        }
        // bushes, ferns and flowers are baked into big combined meshes: cut the triangles out of the play areas
        // and let the rest follow the new ground
        int cut = 0;
        foreach (string group in new[] { "Foliage", "Flowers" })
        {
            GameObject g = GameObject.Find(group);
            if (g == null) continue;
            foreach (MeshFilter mf in g.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null && mf.sharedMesh.vertexCount > 800) cut += CullMesh(mf);
        }
        Debug.Log("[LevelLayout] Removed " + removed + " plants/rocks and " + cut + " foliage triangles from the play areas.");
    }

    static Mesh LoadOriginal(Mesh current)
    {
        string n = current.name;
        while (n.EndsWith("_cleared")) n = n.Substring(0, n.Length - 8);
        foreach (string guid in AssetDatabase.FindAssets("t:Mesh " + n))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (p.Contains("/Art/Level/")) continue;
            Mesh m = AssetDatabase.LoadAssetAtPath<Mesh>(p);
            if (m != null && m.name == n) return m;
        }
        return current;
    }

    static int CullMesh(MeshFilter mf)
    {
        Mesh src = LoadOriginal(mf.sharedMesh);
        Mesh m = Object.Instantiate(src);
        m.name = src.name + "_cleared";
        Vector3[] v = m.vertices;
        Transform tr = mf.transform;
        int removed = 0;
        bool shifted = false;
        for (int i = 0; i < v.Length; i++)
        {
            Vector3 w = tr.TransformPoint(v[i]);
            float dy = H(w.x, w.z) - OrigGround(w.x, w.z);
            if (Mathf.Abs(dy) < 0.002f) continue;
            w.y += dy;
            v[i] = tr.InverseTransformPoint(w);
            shifted = true;
        }
        if (shifted) { m.vertices = v; m.RecalculateBounds(); }
        for (int s = 0; s < m.subMeshCount; s++)
        {
            int[] tri = m.GetTriangles(s);
            List<int> keep = new List<int>(tri.Length);
            for (int i = 0; i < tri.Length; i += 3)
            {
                Vector3 c = (v[tri[i]] + v[tri[i + 1]] + v[tri[i + 2]]) / 3f;
                Vector3 w = tr.TransformPoint(c);
                if (InZone(new Vector2(w.x, w.z))) { removed++; continue; }
                keep.Add(tri[i]); keep.Add(tri[i + 1]); keep.Add(tri[i + 2]);
            }
            m.SetTriangles(keep, s);
        }
        if (removed == 0 && !shifted) { Object.DestroyImmediate(m); mf.sharedMesh = src; return 0; }
        if (!AssetDatabase.IsValidFolder("Assets/_Project/Art/Level")) AssetDatabase.CreateFolder("Assets/_Project/Art", "Level");
        string apath = "Assets/_Project/Art/Level/" + m.name + ".asset";
        if (AssetDatabase.LoadAssetAtPath<Mesh>(apath) != null) AssetDatabase.DeleteAsset(apath);
        AssetDatabase.CreateAsset(m, apath);
        mf.sharedMesh = m;
        return removed;
    }

    // ------------------------------------------------------------------ materials, models, primitives

    static Material Mat(string name, Color c, float emission = 0f, float smooth = 0.1f)
    {
        string p = "Assets/_Project/Art/Level/" + name + ".mat";
        if (!AssetDatabase.IsValidFolder("Assets/_Project/Art/Level")) AssetDatabase.CreateFolder("Assets/_Project/Art", "Level");
        Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, p); }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        if (emission > 0f) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * emission); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
        else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); }
        EditorUtility.SetDirty(m);
        return m;
    }

    static readonly Dictionary<string, Color> modelColors = new Dictionary<string, Color>
    {
        { "L_Wood", new Color(0.20f, 0.12f, 0.07f) }, { "L_WoodDark", new Color(0.11f, 0.07f, 0.045f) },
        { "L_Stone", new Color(0.26f, 0.26f, 0.27f) }, { "L_StoneDark", new Color(0.14f, 0.14f, 0.16f) },
        { "L_Moss", new Color(0.12f, 0.16f, 0.09f) }, { "L_Hide", new Color(0.27f, 0.19f, 0.13f) },
        { "L_Cloth", new Color(0.17f, 0.14f, 0.11f) }, { "L_Bone", new Color(0.62f, 0.58f, 0.48f) },
        { "L_Iron", new Color(0.09f, 0.09f, 0.10f) }, { "L_Black", new Color(0.02f, 0.02f, 0.03f) },
        { "L_Rune", new Color(0.45f, 0.35f, 1f) }, { "L_Lantern", new Color(1f, 0.55f, 0.18f) },
        { "L_Ash", new Color(0.05f, 0.04f, 0.04f) },
    };

    static void MakeMaterials()
    {
        stone = Mat("L_Stone", new Color(0.26f, 0.26f, 0.27f), 0f, 0.12f);
        darkStone = Mat("L_DarkStone", new Color(0.14f, 0.14f, 0.16f), 0f, 0.15f);
        wood = Mat("L_Wood", new Color(0.2f, 0.12f, 0.07f), 0f, 0.05f);
        ember = Mat("L_Ember", new Color(1f, 0.45f, 0.1f), 3f, 0.1f);
        magic = Mat("L_Magic", new Color(0.45f, 0.35f, 1f), 3f, 0.1f);
        cyan = Mat("L_BtnCyan", new Color(0.2f, 0.8f, 1f), 1.5f, 0.2f);
        green = Mat("L_BtnGreen", new Color(0.3f, 1f, 0.4f), 1.5f, 0.2f);
        red = Mat("L_BtnRed", new Color(1f, 0.2f, 0.15f), 1.5f, 0.2f);
        amber = Mat("L_BtnAmber", new Color(1f, 0.7f, 0.2f), 1.5f, 0.2f);
    }

    // Imports every Blender model with the game's own materials (matched by material name).
    static void ImportModels()
    {
        AssetDatabase.Refresh();
        Dictionary<string, Material> lm = new Dictionary<string, Material>();
        foreach (KeyValuePair<string, Color> kv in modelColors)
        {
            bool glow = kv.Key == "L_Rune" || kv.Key == "L_Lantern";
            lm[kv.Key] = Mat("LM_" + kv.Key, kv.Value, glow ? 3f : 0f, glow ? 0.2f : 0.08f);
        }
        AssetDatabase.SaveAssets();
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ModelDir }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            ModelImporter imp = AssetImporter.GetAtPath(p) as ModelImporter;
            if (imp == null) continue;
            imp.globalScale = 1f;
            imp.importCameras = false; imp.importLights = false; imp.importAnimation = false;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
            imp.SaveAndReimport();
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(p))
            {
                Material mm = o as Material;
                if (mm == null) continue;
                Material target;
                if (lm.TryGetValue(mm.name, out target))
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(mm), target);
            }
            imp.SaveAndReimport();
        }
    }

    // Puts a model on the ground. Models are modelled facing +Z (front), origin at the bottom centre.
    static GameObject Mdl(string name, Transform par, Vector3 pos, float yaw = 0f, float scale = 1f, bool collide = false, Vector3? tilt = null, bool snap = true)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + "/" + name + ".fbx");
        if (asset == null) { Debug.LogWarning("[LevelLayout] Missing model " + name); return null; }
        GameObject g = (GameObject)PrefabUtility.InstantiatePrefab(asset, par);
        if (snap) pos.y = H(pos.x, pos.z) - 0.03f;
        g.transform.position = pos;
        g.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(tilt ?? Vector3.zero);
        g.transform.localScale = Vector3.one * scale;
        if (collide)
            foreach (MeshFilter mf in g.GetComponentsInChildren<MeshFilter>())
                if (mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>();
        return g;
    }

    static float LookYaw(Vector3 from, Vector3 to) { Vector3 d = to - from; return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }

    static GameObject Prim(PrimitiveType type, Transform par, Vector3 pos, Vector3 scale, Vector3 euler, Material m, bool collider = true, string name = null)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name ?? type.ToString();
        g.transform.SetParent(par, false);
        g.transform.position = pos;
        g.transform.eulerAngles = euler;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = m;
        if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
        return g;
    }

    static Transform Group(string name, Vector3 pos)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.position = pos;
        return g.transform;
    }

    static float R(float a, float b) { return a + (float)rnd.NextDouble() * (b - a); }

    static Light PointLight(Transform par, Vector3 pos, Color c, float intensity, float range, bool flicker = true)
    {
        GameObject g = new GameObject("Light");
        g.transform.SetParent(par, false);
        g.transform.position = pos;
        Light l = g.AddComponent<Light>();
        l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
        if (flicker) { FlickerLight f = g.AddComponent<FlickerLight>(); f.baseIntensity = intensity; }
        return l;
    }

    static void Fire(Transform par, Vector3 pos, float scale, bool onBrazier = false, bool violet = false)
    {
        if (!onBrazier) Mdl("CampfireBase", par, pos, R(0, 360), scale);
        GameObject f = new GameObject("Fire");
        f.transform.SetParent(par, false);
        f.transform.position = new Vector3(pos.x, (onBrazier ? pos.y : H(pos.x, pos.z)), pos.z);
        CampfireFx fx = f.AddComponent<CampfireFx>();
        fx.scale = scale * (onBrazier ? 0.8f : 1f);
        fx.yOffset = onBrazier ? 0.95f : 0.18f;
        fx.magic = violet;
        fx.lightIntensity = onBrazier ? 2.2f : 3.4f;
    }

    // ------------------------------------------------------------------ spawn points

    static GameObject PrefabNamed(string n) { return AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/" + n + ".prefab"); }

    static void Spawn(string prefab, Vector3 pos, Vector3 lookAt)
    {
        GameObject g = new GameObject("Spawn_" + prefab);
        g.transform.SetParent(parent.Find("SpawnPoints"), false);
        g.transform.position = pos;
        EnemySpawnPoint sp = g.AddComponent<EnemySpawnPoint>();
        sp.prefab = PrefabNamed(prefab);
        Vector3 d = lookAt - pos;
        sp.yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
    }

    static void EnsureSpawnRoot()
    {
        if (parent.Find("SpawnPoints") == null) { GameObject g = new GameObject("SpawnPoints"); g.transform.SetParent(parent, false); }
    }

    // ------------------------------------------------------------------ places

    static void BuildStart()
    {
        Vector2 c = pois[0].pos;
        Transform t = Group("StartCamp", P(c.x, c.y));
        Vector3 fire = P(c.x + 3f, c.y + 3f);
        Fire(t, fire, 1.2f);
        Mdl("SignPost", t, P(c.x - 4f, c.y + 6f), 20f);
        Mdl("Tent", t, P(c.x + 2f, c.y + 12f), LookYaw(P(c.x + 2f, c.y + 12f), fire), 1.1f, false);
        Mdl("Crate", t, P(c.x + 7f, c.y + 6.5f), 25f, 1f, true);
        Mdl("Crate", t, P(c.x + 7.9f, c.y + 6.2f), 70f, 0.8f, true);
        Mdl("Barrel", t, P(c.x + 6.4f, c.y + 7.6f), 0f, 1f, true);
        Mdl("Barrel", t, P(c.x - 2.2f, c.y + 8.9f), 0f, 1f, true);

        // test station: a stone slab with five glowing buttons
        Vector3 s = P(c.x + 9f, c.y - 2f);
        Transform st = Group("TestStation", s);
        st.rotation = Quaternion.Euler(0f, 270f, 0f);
        Prim(PrimitiveType.Cube, st, s + Vector3.up * 0.6f, new Vector3(5.6f, 1.2f, 0.9f), st.eulerAngles, darkStone, true, "Plinth");
        Prim(PrimitiveType.Cube, st, s + Vector3.up * 1.3f + st.forward * 0.1f, new Vector3(5.6f, 0.2f, 1.2f), st.eulerAngles, stone, true, "Top");
        Prim(PrimitiveType.Cube, st, s + Vector3.up * 2.1f - st.forward * 0.3f, new Vector3(5.6f, 1.6f, 0.2f), st.eulerAngles, darkStone, true, "Back");
        string[] labels =
        {
            "Odstranit všechny nepřátele",
            "Obnovit nepřátele na původních místech",
            "Vyvolat nepřítele před sebe (další typ)",
            "Doplnit zdraví a manu",
            "Nesmrtelnost zapnout / vypnout",
        };
        TestButton.Act[] acts = { TestButton.Act.ClearEnemies, TestButton.Act.RespawnEnemies, TestButton.Act.SpawnOne, TestButton.Act.HealAll, TestButton.Act.GodMode };
        Material[] mats = { red, amber, cyan, green, green };
        Material godOff = Mat("L_BtnOff", new Color(0.1f, 0.2f, 0.1f), 0f, 0.2f);
        for (int i = 0; i < 5; i++)
        {
            float off = (i - 2) * 1.05f;
            Vector3 bp = s + Vector3.up * 1.48f + st.right * off + st.forward * 0.1f;
            GameObject b = Prim(PrimitiveType.Cylinder, st, bp, new Vector3(0.62f, 0.12f, 0.62f), Vector3.zero, i == 4 ? godOff : mats[i], true, "Button_" + acts[i]);
            TestButton tb = b.AddComponent<TestButton>();
            tb.action = acts[i]; tb.label = labels[i];
            if (i == 4) { tb.lamp = b.GetComponent<Renderer>(); tb.offColor = new Color(0.1f, 0.2f, 0.1f); tb.onColor = new Color(0.3f, 1f, 0.4f); }
        }
        PointLight(st, s + Vector3.up * 2.6f + st.forward * 1.0f, new Color(0.6f, 0.85f, 1f), 1.6f, 7f, false);
        GameObject ts = new GameObject("TestStationLogic"); ts.transform.SetParent(parent, false);
        ts.AddComponent<TestStation>();
    }

    static void BuildGoblinCamp()
    {
        Vector2 c = pois[1].pos;
        Transform t = Group("GoblinCamp", P(c.x, c.y));
        Vector3 fire = P(c.x, c.y);
        Fire(t, fire, 1.3f);
        Mdl("SkullPile", t, fire + new Vector3(2.2f, 0, -1.6f), 30f, 1.2f);
        for (int i = 0; i < 3; i++)
        {
            float a = i * 120f + 20f;
            Vector3 p = fire + Quaternion.Euler(0, a, 0) * Vector3.forward * 6.5f;
            Mdl("Tent", t, p, LookYaw(p, fire), 1f, true);
        }
        for (int i = 0; i < 7; i++)
        {
            Vector3 p = fire + Quaternion.Euler(0, R(0, 360), 0) * Vector3.forward * R(3.8f, 9f);
            if (i % 2 == 0) Mdl("Crate", t, p, R(0, 90), R(0.85f, 1.15f), true);
            else Mdl("Barrel", t, p, R(0, 90), R(0.9f, 1.1f), true);
        }
        for (int i = 0; i < 14; i++)
        {
            float a = i * (360f / 14f) * Mathf.Deg2Rad;
            Vector3 p = fire + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 12.5f;
            Mdl("SpikeStake", t, p, R(0, 360), R(0.9f, 1.15f), false, new Vector3(R(-8, 8), 0, R(-8, 8)));
        }
        Vector3 lp = fire + new Vector3(-8f, 0f, 6f);
        Mdl("WatchPlatform", t, lp, 180f, 1f, true);

        Vector3 toStart = P(0, -72);
        Spawn("Goblin", fire + new Vector3(2.5f, 0, 1.5f), toStart);
        Spawn("Goblin", fire + new Vector3(-3f, 0, 2f), toStart);
        Spawn("Goblin", fire + new Vector3(0.5f, 0, -3.5f), toStart);
        Spawn("SkeletonArcher", new Vector3(lp.x, H(lp.x, lp.z) + 3.55f, lp.z), toStart);
    }

    static void BuildTower()
    {
        Vector2 c = pois[2].pos;
        Transform t = Group("WatchTower", P(c.x, c.y));
        Vector3 o = P(c.x, c.y);
        int segs = 10;
        for (int i = 0; i < segs; i++)
        {
            if (i == 3) continue;      // doorway
            float a = i * (360f / segs);
            Vector3 p = o + Quaternion.Euler(0, a, 0) * Vector3.forward * 5f;
            GameObject w = Mdl("WallSeg", t, p, a + 90f, 1f, true);
            if (w != null && i % 3 == 0) w.transform.localScale = new Vector3(1f, R(1.5f, 2.0f), 1f);
        }
        for (int i = 0; i < 7; i++)
            Mdl("Rubble", t, o + Quaternion.Euler(0, R(0, 360), 0) * Vector3.forward * R(5.5f, 9f), R(0, 360), R(0.8f, 1.3f), false);
        Fire(t, o, 0.7f);
        Vector3 look = P(0, -72);
        Spawn("Skeleton", o + new Vector3(3f, 0, -1f), look);
        Spawn("SkeletonArcher", o + new Vector3(-3.5f, 0, 2.5f), look);
        Spawn("SkeletonArcher", o + new Vector3(2f, 0, 7.5f), look);
    }

    static void BuildGraveyard()
    {
        Vector2 c = pois[3].pos;
        Transform t = Group("Graveyard", P(c.x, c.y));
        Vector3 o = P(c.x, c.y);
        string[] kinds = { "TombSlab", "TombCross", "TombBroken", "TombSlab", "TombCross" };
        for (int row = -2; row <= 2; row++)
            for (int col = -2; col <= 2; col++)
            {
                if (Mathf.Abs(row) <= 1 && Mathf.Abs(col) <= 1) continue;      // room for the crypt
                Vector3 p = o + new Vector3(col * 3.9f + R(-0.5f, 0.5f), 0, row * 3.7f + R(-0.5f, 0.5f));
                Mdl(kinds[rnd.Next(kinds.Length)], t, p, R(-12f, 12f) + (row < 0 ? 180f : 0f), R(0.95f, 1.15f), true, new Vector3(R(-5, 5), 0, R(-5, 5)));
            }
        Mdl("Crypt", t, o, 180f, 1.15f, true);
        Mdl("SkullPile", t, o + new Vector3(2.6f, 0, 3.1f), R(0, 360), 1.3f);
        Mdl("SpikeStake", t, o + new Vector3(-3f, 0, 3.4f), 0f, 1f, false, new Vector3(5, 0, -6));
        PointLight(t, o + new Vector3(0, 1.4f, 3.2f), new Color(0.4f, 0.9f, 0.7f), 1.4f, 8f);
        int n = 24;
        for (int i = 0; i < n; i++)
        {
            if (i == 5 || i == 6 || i == 18) continue;     // gaps: gates and a broken part
            float a = i * (360f / n) * Mathf.Deg2Rad;
            Vector3 p = o + new Vector3(Mathf.Cos(a) * 13.5f, 0, Mathf.Sin(a) * 12f);
            Mdl("FenceIron", t, p, -i * (360f / n) + 90f + (i % 2 == 0 ? 0f : 3f), 1f, false);
        }
        Vector3 look = P(-30, 5);
        Spawn("Skeleton", o + new Vector3(-5f, 0, -2f), look);
        Spawn("Skeleton", o + new Vector3(5f, 0, 1f), look);
        Spawn("Skeleton", o + new Vector3(1f, 0, -6.5f), look);
        Spawn("Skeleton", o + new Vector3(-6f, 0, 5f), look);
        Spawn("SkeletonArcher", o + new Vector3(8f, 0, 6f), look);
    }

    static void BuildAltar()
    {
        Vector2 c = pois[4].pos;
        Transform t = Group("WraithAltar", P(c.x, c.y));
        Vector3 o = P(c.x, c.y);
        int n = 8;
        for (int i = 0; i < n; i++)
        {
            float a = i * (360f / n);
            Vector3 p = o + Quaternion.Euler(0, a, 0) * Vector3.forward * 6.2f;
            Mdl("Menhir", t, p, a + R(-6, 6), R(0.9f, 1.1f), true);
        }
        Mdl("Altar", t, o, 0f, 1f, true);
        Vector3 orb = o + Vector3.up * 2.4f;
        Prim(PrimitiveType.Sphere, t, orb, new Vector3(0.55f, 0.55f, 0.55f), Vector3.zero, magic, false, "Orb");
        PointLight(t, orb, new Color(0.5f, 0.4f, 1f), 4f, 16f);
        Vector3 look = P(-40, 10);
        Spawn("WraithMage", o + new Vector3(0f, 0, -2.5f), look);
        Spawn("Wraith", o + new Vector3(-4f, 0, 2f), look);
        Spawn("Wraith", o + new Vector3(4f, 0, 2.5f), look);
    }

    static void BuildTemple()
    {
        Vector2 c = pois[5].pos;
        Transform t = Group("Temple", P(c.x, c.y));
        Vector3 o = P(c.x, c.y);
        Prim(PrimitiveType.Cube, t, o + Vector3.up * 0.15f, new Vector3(22f, 0.3f, 18f), Vector3.zero, darkStone, true, "Floor");
        Prim(PrimitiveType.Cube, t, o + new Vector3(0, 0.45f, 0), new Vector3(18f, 0.3f, 14f), Vector3.zero, stone, true, "Floor2");
        float fy = o.y + 0.6f;
        for (int row = 0; row < 2; row++)
            for (int i = 0; i < 5; i++)
            {
                float x = (row == 0 ? -6.5f : 6.5f), z = -5.5f + i * 2.75f;
                Vector3 p = new Vector3(o.x + x, fy, o.z + z);
                bool broken = (i + row) % 3 == 0;
                Mdl(broken ? "PillarBroken" : "Pillar", t, p, R(0, 360), 1f, true, null, false);
            }
        Mdl("GreatArch", t, new Vector3(o.x, fy, o.z + 6.4f), 180f, 1f, true, null, false);
        Vector3 eye = new Vector3(o.x, fy + 3.9f, o.z + 5.6f);
        Prim(PrimitiveType.Sphere, t, eye, new Vector3(0.9f, 0.9f, 0.9f), Vector3.zero, magic, false, "Eye");
        PointLight(t, eye + Vector3.back * 1f, new Color(0.5f, 0.35f, 1f), 5f, 20f);
        foreach (float x in new[] { -4f, 4f })
        {
            Vector3 bp = new Vector3(o.x + x, fy, o.z - 8.5f);
            Mdl("Brazier", t, bp, 0f, 1f, false, null, false);
            Fire(t, bp, 0.8f, true, false);
        }
        foreach (float x in new[] { -2.5f, 2.5f })
        {
            Vector3 bp = new Vector3(o.x + x, fy, o.z + 1.2f);
            Mdl("Brazier", t, bp, 0f, 1f, false, null, false);
            Fire(t, bp, 0.8f, true, true);
        }
        Vector3 look = P(-2, 25);
        Spawn("WraithMage", new Vector3(o.x, fy + 0.25f, o.z + 4f), look);
        Spawn("Wraith", new Vector3(o.x - 3.5f, fy + 0.25f, o.z + 1f), look);
        Spawn("Wraith", new Vector3(o.x + 3.5f, fy + 0.25f, o.z + 1f), look);
        Spawn("Skeleton", new Vector3(o.x - 8f, fy + 0.25f, o.z - 2f), look);
        Spawn("Skeleton", new Vector3(o.x + 8f, fy + 0.25f, o.z - 2f), look);
        Spawn("SkeletonArcher", new Vector3(o.x, fy + 0.25f, o.z - 4f), look);
    }

    static void BuildLanterns(Vector2[] pts, float spacing)
    {
        Transform t = parent.Find("Lanterns");
        if (t == null) { GameObject g = new GameObject("Lanterns"); g.transform.SetParent(parent, false); t = g.transform; }
        float carry = 0f; int count = 0;
        for (int i = 0; i < pts.Length - 1; i++)
        {
            Vector2 a = pts[i], b = pts[i + 1];
            float len = Vector2.Distance(a, b);
            Vector2 dir = (b - a) / len, side = new Vector2(-dir.y, dir.x);
            for (float d = carry; d < len; d += spacing)
            {
                float sgn = count % 2 == 0 ? 1f : -1f;
                Vector2 p = a + dir * d + side * (2.2f * sgn);
                bool near = false;
                foreach (Poi poi in pois) if (Vector2.Distance(p, poi.pos) < 6f) near = true;
                if (near) { count++; continue; }
                Vector3 pos = P(p.x, p.y);
                // the arm of the post points out over the path
                float yaw = Mathf.Atan2(-side.x * sgn, -side.y * sgn) * Mathf.Rad2Deg - 90f;
                GameObject post = Mdl("LanternPost", t, pos, yaw, 1f, false);
                if (count % 2 == 0 && post != null)
                    PointLight(t, post.transform.TransformPoint(new Vector3(0.4f, 1.85f, 0f)), new Color(1f, 0.6f, 0.28f), 1.4f, 9f);
                count++;
            }
            carry = (carry + Mathf.Ceil((len - carry) / spacing) * spacing) - len;
            if (carry < 0f) carry = 0f;
        }
    }

    static void BuildManager()
    {
        GameObject g = new GameObject("EncounterManager");
        g.transform.SetParent(parent, false);
        EncounterManager em = g.AddComponent<EncounterManager>();
        em.testPrefabs = new[] { PrefabNamed("Goblin"), PrefabNamed("Skeleton"), PrefabNamed("SkeletonArcher"), PrefabNamed("Wraith"), PrefabNamed("WraithMage") };
    }

    static void MovePlayer()
    {
        GameObject pl = GameObject.Find("Player");
        if (pl == null) return;
        Vector2 s = pois[0].pos;
        CharacterController cc = pl.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        pl.transform.position = P(s.x, s.y, 1.3f);
        Vector2 look = pois[1].pos - s;
        pl.transform.rotation = Quaternion.Euler(0f, Mathf.Atan2(look.x, look.y) * Mathf.Rad2Deg, 0f);
        if (cc != null) cc.enabled = true;
    }
}
