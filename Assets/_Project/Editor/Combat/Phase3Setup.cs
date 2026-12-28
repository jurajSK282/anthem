using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Phase 3: wraith, wraith mage, fireball spell + mana. Safe to re-run.   Anthem > Combat > Phase 3 - Build Wraiths And Fireball
public static class Phase3Setup
{
    const string ModelDir = "Assets/_Project/Art/Models";
    const string AnimDir = "Assets/_Project/Animations/Enemies";
    const string PrefabDir = "Assets/_Project/Prefabs";

    [MenuItem("Anthem/Combat/Phase 3 - Build Wraiths And Fireball")]
    public static void Run()
    {
        Phase2Setup.EnsureFolder(AnimDir);
        Phase2Setup.EnsureFolder(PrefabDir);

        foreach (string n in new[] { "Wraith", "WraithMage" }) Phase2Setup.ConfigureImporter(n);
        AssetDatabase.Refresh();

        Material[] wraithMats = Phase2Setup.BuildMaterials("Wraith");
        Material[] mageMats = Phase2Setup.BuildMaterials("WraithMage");

        GameObject wraith = BuildWraith(wraithMats);
        GameObject mage = BuildMage(mageMats);
        SpawnEnemies(wraith, mage);
        SetupPlayerSpell();

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[Phase3Setup] Done: wraith, wraith mage, fireball spell (key 3) with mana.");
    }

    // ------------------------------------------------------------------ shared

    static GameObject BuildModel(string name, string prefix, Material[] mats, GameObject root, out AnimatorController ctrl, out Animator animator, out Dictionary<string, AnimationClip> clips)
    {
        string fbxPath = ModelDir + "/" + name + "/" + name + ".fbx";
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        clips = Phase2Setup.LoadClips(name);
        AssetDatabase.DeleteAsset(AnimDir + "/" + name + ".controller");   // old name
        ctrl = Phase2Setup.BuildController(AnimDir + "/" + name + "_Anim.controller", prefix, clips, true);

        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        model.transform.localPosition = new Vector3(0f, 0.35f, 0f);     // wraiths hover
        animator = model.GetComponent<Animator>();
        if (animator == null) animator = model.AddComponent<Animator>();
        animator.runtimeAnimatorController = ctrl;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        foreach (SkinnedMeshRenderer smr in model.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            smr.sharedMaterials = Phase2Setup.MapByName(smr.sharedMaterials, mats);
            smr.updateWhenOffscreen = true;
            smr.shadowCastingMode = ShadowCastingMode.On;
        }
        return model;
    }

    static GameObject NewRoot(string name, float hp)
    {
        GameObject root = new GameObject(name);
        CharacterController cc = root.AddComponent<CharacterController>();
        cc.height = 1.9f; cc.radius = 0.4f;
        cc.center = new Vector3(0f, 1.15f, 0f);
        cc.stepOffset = 0.3f; cc.slopeLimit = 50f; cc.skinWidth = 0.03f;
        Health h = root.AddComponent<Health>();
        h.maxHealth = hp;
        return root;
    }

    static string Save(GameObject root, string name, RuntimeAnimatorController ctrl)
    {
        string path = PrefabDir + "/" + name + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return path;
    }

    // ------------------------------------------------------------------ wraith (melee)

    static GameObject BuildWraith(Material[] mats)
    {
        string name = "Wraith";
        GameObject root = NewRoot(name, 55f);
        MeleeEnemyAI ai = root.AddComponent<MeleeEnemyAI>();

        AnimatorController ctrl; Animator animator; Dictionary<string, AnimationClip> clips;
        BuildModel(name, "Wraith_", mats, root, out ctrl, out animator, out clips);

        JObject info = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(ModelDir + "/" + name + "/" + name + ".info.json").text);
        float fps = (float)info["fps"];

        ai.animator = animator;
        ai.controller = ctrl;
        ai.aggroRange = 18f;
        ai.loseRange = 34f;
        ai.moveSpeed = 4.4f;
        ai.nativeWalkSpeed = 2.6f;
        ai.turnSpeed = 420f;
        ai.staggerDamage = 35f;
        ai.knockbackDrag = 7f;

        ai.attacks = new[]
        {
            MakeAttack("Attack1", clips["Wraith_Attack1"], info, "Wraith_Attack1", fps, 14f, 2.0f, 2.5f, 75f, 3.6f, 0.5f, 1.4f),
            MakeAttack("Attack2", clips["Wraith_Attack2"], info, "Wraith_Attack2", fps, 24f, 2.3f, 2.8f, 70f, 4.8f, 0.8f, 0.8f),
        };

        string path = Save(root, name, ctrl);
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    static MeleeEnemyAI.AttackDef MakeAttack(string state, AnimationClip clip, JObject info, string key, float fps, float damage,
                                             float range, float reach, float arc, float lunge, float cooldown, float weight)
    {
        float start = (float)info["anims"][key]["start"];
        float impact = (float)info["anims"][key]["impact"];
        var a = new MeleeEnemyAI.AttackDef();
        a.state = state;
        a.damage = damage; a.range = range; a.reach = reach; a.arc = arc;
        a.lungeSpeed = lunge; a.cooldown = cooldown; a.weight = weight;
        a.animSpeed = 1f;
        a.duration = clip.length;
        a.impactTime = (impact - start) / fps;
        return a;
    }

    // ------------------------------------------------------------------ wraith mage

    static GameObject BuildMage(Material[] mats)
    {
        string name = "WraithMage";
        GameObject root = NewRoot(name, 45f);
        WraithMageAI ai = root.AddComponent<WraithMageAI>();

        AnimatorController ctrl; Animator animator; Dictionary<string, AnimationClip> clips;
        BuildModel(name, "WraithMage_", mats, root, out ctrl, out animator, out clips);

        JObject info = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(ModelDir + "/" + name + "/" + name + ".info.json").text);
        float fps = (float)info["fps"];
        AnimationClip cast = clips["WraithMage_Cast"];
        float start = (float)info["anims"]["WraithMage_Cast"]["start"];
        float impact = (float)info["anims"]["WraithMage_Cast"]["impact"];

        ai.animator = animator;
        ai.controller = ctrl;
        ai.releaseTime = (impact - start) / fps;
        ai.castDuration = cast.length;

        string path = Save(root, name, ctrl);
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    // ------------------------------------------------------------------ scene

    static void SpawnEnemies(GameObject wraith, GameObject mage)
    {
        foreach (MeleeEnemyAI m in Object.FindObjectsByType<MeleeEnemyAI>(FindObjectsSortMode.None))
            if (m.name.StartsWith("Wraith")) Object.DestroyImmediate(m.gameObject);
        foreach (WraithMageAI m in Object.FindObjectsByType<WraithMageAI>(FindObjectsSortMode.None))
            Object.DestroyImmediate(m.gameObject);

        FirstPersonMotor motor = Object.FindFirstObjectByType<FirstPersonMotor>();
        if (motor == null) return;
        Transform p = motor.transform;
        Vector3 fwd = p.forward; fwd.y = 0f; fwd.Normalize();

        Place(wraith, p, p.position + fwd * 19f - p.right * 7f);
        Place(wraith, p, p.position + fwd * 24f - p.right * 1f);
        Place(mage, p, p.position + fwd * 25f - p.right * 9f);
    }

    static void Place(GameObject prefab, Transform player, Vector3 pos)
    {
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        RaycastHit[] hits = Physics.RaycastAll(pos + Vector3.up * 100f, Vector3.down, 300f, ~0, QueryTriggerInteraction.Ignore);
        float y = pos.y;
        bool found = false;
        foreach (RaycastHit h in hits)
            if (h.collider is TerrainCollider) { y = h.point.y; found = true; break; }
        if (!found && hits.Length > 0) y = hits[0].point.y;
        go.transform.position = new Vector3(pos.x, y + 0.05f, pos.z);
        Vector3 d = player.position - go.transform.position; d.y = 0f;
        if (d.sqrMagnitude > 0.01f) go.transform.rotation = Quaternion.LookRotation(d);
        Undo.RegisterCreatedObjectUndo(go, "Spawn " + prefab.name);
    }

    static void SetupPlayerSpell()
    {
        FirstPersonMotor motor = Object.FindFirstObjectByType<FirstPersonMotor>();
        if (motor == null) { Debug.LogError("[Phase3Setup] No player found."); return; }
        GameObject player = motor.gameObject;
        Camera cam = player.GetComponentInChildren<Camera>();

        Transform weapons = cam.transform.Find("Weapons");
        if (weapons == null) { Debug.LogError("[Phase3Setup] Run Phase 1 first (no Weapons root)."); return; }
        Transform spellSlot = weapons.Find("Slot_Spell");
        if (spellSlot == null)
        {
            GameObject s = new GameObject("Slot_Spell");
            s.transform.SetParent(weapons, false);
            spellSlot = s.transform;
        }
        // the hand is rebuilt at runtime, so make sure nothing stale hangs here
        for (int i = spellSlot.childCount - 1; i >= 0; i--) Object.DestroyImmediate(spellSlot.GetChild(i).gameObject);

        ManaPool mana = player.GetComponent<ManaPool>();
        if (mana == null) mana = Undo.AddComponent<ManaPool>(player);

        SpellCombat spell = player.GetComponent<SpellCombat>();
        if (spell == null) spell = Undo.AddComponent<SpellCombat>(player);
        spell.slotRoot = spellSlot;
        spell.cameraTransform = cam.transform;
        spell.enabled = false;
        EditorUtility.SetDirty(spell);

        WeaponSwitcher sw = player.GetComponent<WeaponSwitcher>();
        if (sw != null && sw.slots != null && sw.slots.Length > 2)
        {
            sw.slots[2].name = "Fireball";
            sw.slots[2].root = spellSlot;
            sw.slots[2].behaviour = spell;
            sw.slots[2].available = true;
            EditorUtility.SetDirty(sw);
        }
        spellSlot.gameObject.SetActive(false);
    }
}
