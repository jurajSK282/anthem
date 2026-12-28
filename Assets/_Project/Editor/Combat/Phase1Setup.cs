using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Phase 1: imports the Blender models, builds URP materials, animator controllers and enemy prefabs,
// swaps the player's primitive sword for the real model and adds number-key weapon switching.
// Safe to re-run.   Anthem > Combat > Phase 1 - Build Enemies And Sword
public static class Phase1Setup
{
    const string ModelDir = "Assets/_Project/Art/Models";
    const string MatDir = "Assets/_Project/Materials/Models";
    const string AnimDir = "Assets/_Project/Animations/Enemies";
    const string PrefabDir = "Assets/_Project/Prefabs";

    class AtkCfg
    {
        public string state;
        public float damage, range, reach, arc, lunge, cooldown, weight, speed;
        public AtkCfg(string state, float damage, float range, float reach, float arc, float lunge, float cooldown, float weight, float speed)
        {
            this.state = state; this.damage = damage; this.range = range; this.reach = reach; this.arc = arc;
            this.lunge = lunge; this.cooldown = cooldown; this.weight = weight; this.speed = speed;
        }
    }

    [MenuItem("Anthem/Combat/Phase 1 - Build Enemies And Sword")]
    public static void Run()
    {
        EnsureFolder(MatDir);
        EnsureFolder(AnimDir);
        EnsureFolder(PrefabDir);

        foreach (string n in new[] { "Goblin", "Skeleton", "Sword" }) ConfigureImporter(n);
        AssetDatabase.Refresh();

        Material[] gobMats = BuildMaterials("Goblin");
        Material[] skeMats = BuildMaterials("Skeleton");
        Material[] swordMats = BuildMaterials("Sword");

        GameObject goblin = BuildEnemy("Goblin", gobMats, 1.25f, 0.32f, 60f, 3.4f, 2.1f, 30f, 15f, new[]
        {
            new AtkCfg("Attack", 12f, 1.75f, 2.25f, 80f, 3.2f, 0.5f, 1f, 1.2f),
        });
        GameObject skeleton = BuildEnemy("Skeleton", skeMats, 1.8f, 0.35f, 90f, 2.3f, 1.5f, 40f, 16f, new[]
        {
            new AtkCfg("Attack1", 14f, 1.95f, 2.6f, 85f, 2.6f, 0.7f, 2f, 1.1f),
            new AtkCfg("Attack2", 26f, 2.15f, 2.75f, 70f, 3.6f, 1.0f, 1f, 1.0f),
        });

        SpawnEnemies(goblin, skeleton);
        SetupPlayerSword(swordMats);

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[Phase1Setup] Done: goblin + skeleton prefabs, sword model, weapon switcher.");
    }

    // ------------------------------------------------------------------ import

    static void ConfigureImporter(string name)
    {
        string fbx = ModelDir + "/" + name + "/" + name + ".fbx";
        ModelImporter imp = AssetImporter.GetAtPath(fbx) as ModelImporter;
        if (imp == null) { Debug.LogError("[Phase1Setup] Missing " + fbx); return; }

        imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
        imp.importCameras = false;
        imp.importLights = false;

        if (name == "Sword")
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

    static Material[] BuildMaterials(string name)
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

            bool metal = mname.Contains("Steel") || mname.Contains("Gold");
            mat.SetFloat("_Metallic", metal ? 0.75f : 0f);
            mat.SetFloat("_Smoothness", metal ? 0.55f : 0.1f);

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

    // ------------------------------------------------------------------ animator + prefab

    static Dictionary<string, AnimationClip> LoadClips(string name)
    {
        var dict = new Dictionary<string, AnimationClip>();
        string fbx = ModelDir + "/" + name + "/" + name + ".fbx";
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(fbx))
        {
            AnimationClip clip = o as AnimationClip;
            if (clip == null || clip.name.StartsWith("__preview__")) continue;
            dict[clip.name] = clip;
        }
        return dict;
    }

    static AnimatorController BuildController(string name, Dictionary<string, AnimationClip> clips)
    {
        string path = AnimDir + "/" + name + ".controller";
        AssetDatabase.DeleteAsset(path);
        AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter("WalkSpeed", AnimatorControllerParameterType.Float);
        AnimatorControllerParameter[] ps = ctrl.parameters;
        ps[0].defaultFloat = 1f;
        ctrl.parameters = ps;

        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
        AnimatorState idle = null;
        string prefix = name + "_";
        foreach (KeyValuePair<string, AnimationClip> kv in clips)
        {
            string stateName = kv.Key.StartsWith(prefix) ? kv.Key.Substring(prefix.Length) : kv.Key;
            AnimatorState st = sm.AddState(stateName);
            st.motion = kv.Value;
            if (stateName == "Walk")
            {
                st.speedParameterActive = true;
                st.speedParameter = "WalkSpeed";
            }
            if (stateName == "Idle") idle = st;
        }
        if (idle != null) sm.defaultState = idle;
        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    static GameObject BuildEnemy(string name, Material[] mats, float height, float radius, float hp,
                                 float moveSpeed, float nativeSpeed, float staggerDamage, float aggro, AtkCfg[] atks)
    {
        string fbxPath = ModelDir + "/" + name + "/" + name + ".fbx";
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        Dictionary<string, AnimationClip> clips = LoadClips(name);
        AnimatorController ctrl = BuildController(name, clips);

        Avatar avatar = null;
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            if (o is Avatar) { avatar = (Avatar)o; break; }

        JObject info = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(ModelDir + "/" + name + "/" + name + ".info.json").text);
        float fps = (float)info["fps"];

        GameObject root = new GameObject(name);
        CharacterController cc = root.AddComponent<CharacterController>();
        cc.height = height;
        cc.radius = radius;
        cc.center = new Vector3(0f, height * 0.5f, 0f);
        cc.stepOffset = 0.3f;
        cc.slopeLimit = 50f;
        cc.skinWidth = 0.03f;

        Health health = root.AddComponent<Health>();
        health.maxHealth = hp;

        MeleeEnemyAI ai = root.AddComponent<MeleeEnemyAI>();
        ai.moveSpeed = moveSpeed;
        ai.nativeWalkSpeed = nativeSpeed;
        ai.staggerDamage = staggerDamage;
        ai.aggroRange = aggro;
        ai.loseRange = aggro * 2f;

        var defs = new List<MeleeEnemyAI.AttackDef>();
        foreach (AtkCfg a in atks)
        {
            string clipName = name + "_" + a.state;
            AnimationClip clip = clips[clipName];
            JToken ai0 = info["anims"][clipName];
            float impactFrame = (float)ai0["impact"];
            float startFrame = (float)ai0["start"];
            defs.Add(new MeleeEnemyAI.AttackDef
            {
                state = a.state,
                damage = a.damage,
                range = a.range,
                reach = a.reach,
                arc = a.arc,
                lungeSpeed = a.lunge,
                cooldown = a.cooldown,
                weight = a.weight,
                animSpeed = a.speed,
                duration = clip.length / a.speed,
                impactTime = ((impactFrame - startFrame) / fps) / a.speed,
            });
        }
        ai.attacks = defs.ToArray();

        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        Animator animator = model.GetComponent<Animator>();
        if (animator == null) animator = model.AddComponent<Animator>();
        animator.runtimeAnimatorController = ctrl;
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
        return prefab;
    }

    // ------------------------------------------------------------------ scene

    static void SpawnEnemies(GameObject goblin, GameObject skeleton)
    {
        foreach (MeleeEnemyAI old in Object.FindObjectsByType<MeleeEnemyAI>(FindObjectsSortMode.None))
            Object.DestroyImmediate(old.gameObject);

        FirstPersonMotor motor = Object.FindFirstObjectByType<FirstPersonMotor>();
        if (motor == null) return;
        Transform p = motor.transform;
        Vector3 fwd = p.forward; fwd.y = 0f; fwd.Normalize();
        Vector3 right = p.right;

        Place(goblin, p.position + fwd * 12f - right * 3f, p.position);
        Place(skeleton, p.position + fwd * 16f + right * 4f, p.position);
    }

    static void Place(GameObject prefab, Vector3 pos, Vector3 lookAt)
    {
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        RaycastHit[] hits = Physics.RaycastAll(pos + Vector3.up * 100f, Vector3.down, 300f, ~0, QueryTriggerInteraction.Ignore);
        float y = pos.y;
        bool found = false;
        foreach (RaycastHit h in hits)
            if (h.collider is TerrainCollider) { y = h.point.y; found = true; break; }
        if (!found && hits.Length > 0) y = hits[0].point.y;
        go.transform.position = new Vector3(pos.x, y + 0.05f, pos.z);
        Vector3 d = lookAt - go.transform.position; d.y = 0f;
        if (d.sqrMagnitude > 0.01f) go.transform.rotation = Quaternion.LookRotation(d);
        Undo.RegisterCreatedObjectUndo(go, "Spawn " + prefab.name);
    }

    // ------------------------------------------------------------------ player

    static void SetupPlayerSword(Material[] swordMats)
    {
        FirstPersonMotor motor = Object.FindFirstObjectByType<FirstPersonMotor>();
        if (motor == null) { Debug.LogError("[Phase1Setup] No player found."); return; }
        GameObject player = motor.gameObject;
        Camera cam = player.GetComponentInChildren<Camera>();

        Transform weapons = cam.transform.Find("Weapons");
        if (weapons == null)
        {
            GameObject w = new GameObject("Weapons");
            w.transform.SetParent(cam.transform, false);
            weapons = w.transform;
        }
        Transform swordSlot = GetOrCreateChild(weapons, "Slot_Sword");
        Transform bowSlot = GetOrCreateChild(weapons, "Slot_Bow");
        Transform spellSlot = GetOrCreateChild(weapons, "Slot_Spell");

        Transform holder = cam.transform.Find("SwordHolder");
        if (holder == null) holder = swordSlot.Find("SwordHolder");
        if (holder == null) { Debug.LogError("[Phase1Setup] SwordHolder missing; run Anthem > Combat > Setup Player Combat first."); return; }
        holder.SetParent(swordSlot, false);

        // clear the old primitive blade parts and any previous model
        for (int i = holder.childCount - 1; i >= 0; i--)
            Object.DestroyImmediate(holder.GetChild(i).gameObject);

        GameObject swordFbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + "/Sword/Sword.fbx");
        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(swordFbx, holder);
        model.name = "SwordModel";
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // blade axis: FBX Z -> holder Y
        model.transform.localScale = Vector3.one;
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterials = MapByName(r.sharedMaterials, swordMats);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        PlayerCombat combat = player.GetComponent<PlayerCombat>();
        WeaponSwitcher sw = player.GetComponent<WeaponSwitcher>();
        if (sw == null) sw = Undo.AddComponent<WeaponSwitcher>(player);
        sw.current = 0;
        sw.slots = new[]
        {
            new WeaponSwitcher.Slot { name = "Sword", root = swordSlot, behaviour = combat, available = true },
            new WeaponSwitcher.Slot { name = "Bow", root = bowSlot, behaviour = null, available = false, unavailableMessage = "arrives in the next phase" },
            new WeaponSwitcher.Slot { name = "Fireball", root = spellSlot, behaviour = null, available = false, unavailableMessage = "arrives in the next phase" },
        };
        bowSlot.gameObject.SetActive(false);
        spellSlot.gameObject.SetActive(false);
        EditorUtility.SetDirty(sw);
    }

    static Transform GetOrCreateChild(Transform parent, string name)
    {
        Transform t = parent.Find(name);
        if (t != null) return t;
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

static Material[] MapByName(Material[] current, Material[] ours)
    {
        var result = new Material[current.Length];
        for (int i = 0; i < current.Length; i++)
        {
            string n = current[i] != null ? current[i].name : "";
            result[i] = System.Array.Find(ours, m => m.name == n);
            if (result[i] == null) { Debug.LogWarning("[Phase1Setup] No material for slot '" + n + "'"); result[i] = current[i]; }
        }
        return result;
    }


    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        string leaf = System.IO.Path.GetFileName(path);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}
