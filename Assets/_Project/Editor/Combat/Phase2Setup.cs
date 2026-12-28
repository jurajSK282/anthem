using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Phase 2: bow + arrows + skeleton archer. Safe to re-run.   Anthem > Combat > Phase 2 - Build Bow And Archer
public static class Phase2Setup
{
    const string ModelDir = "Assets/_Project/Art/Models";
    const string MatDir = "Assets/_Project/Materials/Models";
    const string AnimDir = "Assets/_Project/Animations/Enemies";
    const string PrefabDir = "Assets/_Project/Prefabs";

    [MenuItem("Anthem/Combat/Phase 2 - Build Bow And Archer")]
    public static void Run()
    {
        EnsureFolder(MatDir);
        EnsureFolder(AnimDir);
        EnsureFolder(PrefabDir);
        EnsureFolder("Assets/_Project/Animations/Player");

        foreach (string n in new[] { "Bow", "Arrow", "SkeletonArcher" }) ConfigureImporter(n);
        AssetDatabase.Refresh();

        Material[] bowMats = BuildMaterials("Bow");
        Material[] arrowMats = BuildMaterials("Arrow");
        Material[] archerMats = BuildMaterials("SkeletonArcher");

        GameObject arrowPrefab = BuildArrowPrefab(arrowMats);
        GameObject archerPrefab = BuildArcher(archerMats, arrowPrefab.GetComponent<ArrowProjectile>());
        SpawnArcher(archerPrefab);
        SetupPlayerBow(bowMats, arrowPrefab.GetComponent<ArrowProjectile>());

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[Phase2Setup] Done: arrow prefab, skeleton archer, bow weapon (key 2).");
    }

    // ------------------------------------------------------------------ import

    internal static void ConfigureImporter(string name)
    {
        string fbx = ModelDir + "/" + name + "/" + name + ".fbx";
        ModelImporter imp = AssetImporter.GetAtPath(fbx) as ModelImporter;
        if (imp == null) { Debug.LogError("[Phase2Setup] Missing " + fbx); return; }

        imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
        imp.importCameras = false;
        imp.importLights = false;

        if (name == "Arrow")
        {
            imp.animationType = ModelImporterAnimationType.None;
            imp.importAnimation = false;
        }
        else
        {
            imp.animationType = ModelImporterAnimationType.Generic;
            imp.importAnimation = true;
            var list = new List<ModelImporterClipAnimation>();
            foreach (ModelImporterClipAnimation c in imp.defaultClipAnimations)
            {
                string take = c.takeName;
                int bar = take.IndexOf('|');
                string shortName = bar >= 0 ? take.Substring(bar + 1) : take;
                c.name = shortName;
                bool loop = shortName.EndsWith("_Idle") || shortName.EndsWith("_Walk");
                c.loopTime = loop;
                c.loopPose = loop;
                list.Add(c);
            }
            imp.clipAnimations = list.ToArray();
        }
        imp.SaveAndReimport();
    }

    // ------------------------------------------------------------------ materials

    internal static Material[] BuildMaterials(string name)
    {
        TextAsset ta = AssetDatabase.LoadAssetAtPath<TextAsset>(ModelDir + "/" + name + "/" + name + ".info.json");
        JObject j = JObject.Parse(ta.text);
        var mats = new List<Material>();
        foreach (JToken m in j["materials"])
        {
            string mname = (string)m["name"];
            string path = MatDir + "/" + mname + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            JToken c = m["color"];
            mat.SetColor("_BaseColor", new Color((float)c[0], (float)c[1], (float)c[2], 1f));

            bool metal = mname.Contains("Metal") || mname.Contains("Steel");
            mat.SetFloat("_Metallic", metal ? 0.6f : 0f);
            mat.SetFloat("_Smoothness", metal ? 0.5f : 0.1f);

            float strength = (float)m["emissionStrength"];
            if (strength > 0f)
            {
                JToken e = m["emission"];
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", new Color((float)e[0], (float)e[1], (float)e[2]) * strength);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(mat);
            mats.Add(mat);
        }
        AssetDatabase.SaveAssets();
        return mats.ToArray();
    }

    internal static Material[] MapByName(Material[] current, Material[] ours)
    {
        var result = new Material[current.Length];
        for (int i = 0; i < current.Length; i++)
        {
            string n = current[i] != null ? current[i].name : "";
            result[i] = System.Array.Find(ours, m => m.name == n);
            if (result[i] == null) { Debug.LogWarning("[Phase2Setup] No material for slot '" + n + "'"); result[i] = current[i]; }
        }
        return result;
    }

    // ------------------------------------------------------------------ helpers for animators

    internal static Dictionary<string, AnimationClip> LoadClips(string name)
    {
        var dict = new Dictionary<string, AnimationClip>();
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ModelDir + "/" + name + "/" + name + ".fbx"))
        {
            AnimationClip clip = o as AnimationClip;
            if (clip == null || clip.name.StartsWith("__preview__")) continue;
            dict[clip.name] = clip;
        }
        return dict;
    }

    static Avatar LoadAvatar(string name)
    {
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ModelDir + "/" + name + "/" + name + ".fbx"))
            if (o is Avatar) return (Avatar)o;
        return null;
    }

    internal static AnimatorController BuildController(string path, string prefix, Dictionary<string, AnimationClip> clips, bool walkSpeedParam)
    {
        AssetDatabase.DeleteAsset(path);
        AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        if (walkSpeedParam)
        {
            ctrl.AddParameter("WalkSpeed", AnimatorControllerParameterType.Float);
            AnimatorControllerParameter[] ps = ctrl.parameters;
            ps[0].defaultFloat = 1f;
            ctrl.parameters = ps;
        }

        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
        AnimatorState idle = null;
        foreach (KeyValuePair<string, AnimationClip> kv in clips)
        {
            string stateName = kv.Key.StartsWith(prefix) ? kv.Key.Substring(prefix.Length) : kv.Key;
            AnimatorState st = sm.AddState(stateName);
            st.motion = kv.Value;
            if (walkSpeedParam && stateName == "Walk")
            {
                st.speedParameterActive = true;
                st.speedParameter = "WalkSpeed";
            }
            if (stateName == "Idle") idle = st;
        }
        if (idle != null) sm.defaultState = idle;
        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        AnimatorController reloaded = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        return reloaded != null ? reloaded : ctrl;
    }

    // ------------------------------------------------------------------ arrow

    static GameObject BuildArrowPrefab(Material[] mats)
    {
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + "/Arrow/Arrow.fbx");
        GameObject root = new GameObject("Arrow");
        ArrowProjectile proj = root.AddComponent<ArrowProjectile>();
        proj.tipLength = 0.88f;

        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;   // cancel the FBX import rotation (arrow must point along +Z)
        model.transform.localScale = Vector3.one;
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterials = MapByName(r.sharedMaterials, mats);
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        GameObject trailGo = new GameObject("Trail");
        trailGo.transform.SetParent(root.transform, false);
        trailGo.transform.localPosition = new Vector3(0f, 0f, 0.15f);
        TrailRenderer tr = trailGo.AddComponent<TrailRenderer>();
        tr.time = 0.22f;
        tr.startWidth = 0.035f;
        tr.endWidth = 0f;
        tr.minVertexDistance = 0.1f;
        tr.shadowCastingMode = ShadowCastingMode.Off;
        tr.receiveShadows = false;
        tr.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.6f, 0.25f), 0f), new GradientColorKey(new Color(1f, 0.3f, 0.1f), 1f) },
                  new[] { new GradientAlphaKey(0.55f, 0f), new GradientAlphaKey(0f, 1f) });
        tr.colorGradient = g;

        string path = PrefabDir + "/Arrow.prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    // ------------------------------------------------------------------ archer

    static GameObject BuildArcher(Material[] mats, ArrowProjectile arrow)
    {
        string name = "SkeletonArcher";
        string fbxPath = ModelDir + "/" + name + "/" + name + ".fbx";
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        Dictionary<string, AnimationClip> clips = LoadClips(name);
        AnimatorController ctrl = BuildController(AnimDir + "/" + name + ".controller", "Archer_", clips, true);

        JObject info = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(ModelDir + "/" + name + "/" + name + ".info.json").text);
        float fps = (float)info["fps"];
        AnimationClip shoot = clips["Archer_Shoot"];
        float impact = (float)info["anims"]["Archer_Shoot"]["impact"];
        float start = (float)info["anims"]["Archer_Shoot"]["start"];

        GameObject root = new GameObject(name);
        CharacterController cc = root.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.35f;
        cc.center = new Vector3(0f, 0.9f, 0f);
        cc.stepOffset = 0.3f;
        cc.slopeLimit = 50f;
        cc.skinWidth = 0.03f;

        Health health = root.AddComponent<Health>();
        health.maxHealth = 70f;

        ArcherAI ai = root.AddComponent<ArcherAI>();
        ai.arrowPrefab = arrow;
        ai.controller = ctrl;
        ai.animSpeed = 1f;
        ai.shootDuration = shoot.length / ai.animSpeed;
        ai.releaseTime = ((impact - start) / fps) / ai.animSpeed;

        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        Animator animator = model.GetComponent<Animator>();
        if (animator == null) animator = model.AddComponent<Animator>();
        animator.runtimeAnimatorController = ctrl;
        Avatar avatar = LoadAvatar(name);
        if (avatar != null) animator.avatar = avatar;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        ai.animator = animator;

        foreach (SkinnedMeshRenderer smr in model.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            smr.sharedMaterials = MapByName(smr.sharedMaterials, mats);
            smr.updateWhenOffscreen = true;
            smr.shadowCastingMode = ShadowCastingMode.On;
        }

        string prefabPath = PrefabDir + "/" + name + ".prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);

        // make sure the animator really references the controller in the saved prefab
        GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
        Animator saved = contents.GetComponentInChildren<Animator>(true);
        if (saved != null)
        {
            saved.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AnimDir + "/" + name + ".controller");
            if (avatar != null) saved.avatar = avatar;
            ArcherAI savedAi = contents.GetComponent<ArcherAI>();
            if (savedAi != null) savedAi.animator = saved;
        }
        PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
        PrefabUtility.UnloadPrefabContents(contents);
        return AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
    }

    static void SpawnArcher(GameObject archer)
    {
        foreach (ArcherAI old in Object.FindObjectsByType<ArcherAI>(FindObjectsSortMode.None))
            Object.DestroyImmediate(old.gameObject);

        FirstPersonMotor motor = Object.FindFirstObjectByType<FirstPersonMotor>();
        if (motor == null) return;
        Transform p = motor.transform;
        Vector3 fwd = p.forward; fwd.y = 0f; fwd.Normalize();
        Vector3 pos = p.position + fwd * 26f + p.right * 6f;

        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(archer);
        RaycastHit[] hits = Physics.RaycastAll(pos + Vector3.up * 100f, Vector3.down, 300f, ~0, QueryTriggerInteraction.Ignore);
        float y = pos.y;
        bool found = false;
        foreach (RaycastHit h in hits)
            if (h.collider is TerrainCollider) { y = h.point.y; found = true; break; }
        if (!found && hits.Length > 0) y = hits[0].point.y;
        go.transform.position = new Vector3(pos.x, y + 0.05f, pos.z);
        Vector3 d = p.position - go.transform.position; d.y = 0f;
        if (d.sqrMagnitude > 0.01f) go.transform.rotation = Quaternion.LookRotation(d);
        Undo.RegisterCreatedObjectUndo(go, "Spawn archer");
    }

    // ------------------------------------------------------------------ player bow

    static void SetupPlayerBow(Material[] bowMats, ArrowProjectile arrow)
    {
        FirstPersonMotor motor = Object.FindFirstObjectByType<FirstPersonMotor>();
        if (motor == null) { Debug.LogError("[Phase2Setup] No player found."); return; }
        GameObject player = motor.gameObject;
        Camera cam = player.GetComponentInChildren<Camera>();

        Transform weapons = cam.transform.Find("Weapons");
        if (weapons == null) { Debug.LogError("[Phase2Setup] Run Phase 1 first (no Weapons root)."); return; }
        Transform bowSlot = weapons.Find("Slot_Bow");
        if (bowSlot == null)
        {
            GameObject s = new GameObject("Slot_Bow");
            s.transform.SetParent(weapons, false);
            bowSlot = s.transform;
        }

        for (int i = bowSlot.childCount - 1; i >= 0; i--) Object.DestroyImmediate(bowSlot.GetChild(i).gameObject);

        GameObject holder = new GameObject("BowHolder");
        holder.transform.SetParent(bowSlot, false);
        holder.transform.localPosition = new Vector3(-0.30f, -0.17f, 0.52f);
        holder.transform.localRotation = Quaternion.Euler(-6f, 14f, 8f);

        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + "/Bow/Bow.fbx");
        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, holder.transform);
        model.name = "BowModel";
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one;

        Dictionary<string, AnimationClip> clips = LoadClips("Bow");
        AnimatorController ctrl = BuildController("Assets/_Project/Animations/Player/BowAnimator.controller", "Bow_", clips, false);
        Animator animator = model.GetComponent<Animator>();
        if (animator == null) animator = model.AddComponent<Animator>();
        animator.runtimeAnimatorController = ctrl;
        Avatar avatar = LoadAvatar("Bow");
        if (avatar != null) animator.avatar = avatar;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterials = MapByName(r.sharedMaterials, bowMats);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            SkinnedMeshRenderer smr = r as SkinnedMeshRenderer;
            if (smr != null) smr.updateWhenOffscreen = true;
        }

        BowCombat bow = player.GetComponent<BowCombat>();
        if (bow == null) bow = Undo.AddComponent<BowCombat>(player);
        bow.holder = holder.transform;
        bow.bowAnimator = animator;
        bow.cameraTransform = cam.transform;
        bow.arrowPrefab = arrow;
        bow.idlePosition = holder.transform.localPosition;
        bow.idleEuler = new Vector3(-6f, 14f, 8f);
        bow.enabled = false;
        EditorUtility.SetDirty(bow);

        WeaponSwitcher sw = player.GetComponent<WeaponSwitcher>();
        if (sw != null && sw.slots != null && sw.slots.Length > 1)
        {
            sw.slots[1].name = "Bow";
            sw.slots[1].root = bowSlot;
            sw.slots[1].behaviour = bow;
            sw.slots[1].available = true;
            EditorUtility.SetDirty(sw);
        }
        bowSlot.gameObject.SetActive(false);
    }

    internal static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        string leaf = System.IO.Path.GetFileName(path);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}
