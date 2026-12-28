using System.Collections.Generic;
using UnityEngine;

// Marks one place where an enemy stands at the start of the game.
public class EnemySpawnPoint : MonoBehaviour
{
    public GameObject prefab;
    public float yaw;
}

// Owns every enemy in the world: spawns them at the spawn points, and lets the test station wipe or restore them.
public class EncounterManager : MonoBehaviour
{
    public static EncounterManager Instance;
    public bool spawnOnStart = true;
    public GameObject[] testPrefabs;          // Goblin, Skeleton, SkeletonArcher, Wraith, WraithMage (for the "spawn" button)

    Transform container;
    int testIndex;

    void Awake() { Instance = this; }

    void Start()
    {
        if (spawnOnStart) SpawnAll();
    }

    Transform Container()
    {
        if (container == null)
        {
            GameObject go = GameObject.Find("Enemies");
            if (go == null) go = new GameObject("Enemies");
            container = go.transform;
        }
        return container;
    }

    public static float GroundY(Vector3 p)
    {
        Terrain t = Terrain.activeTerrain;
        return t != null ? t.SampleHeight(p) + t.transform.position.y : p.y;
    }

    public void SpawnAll()
    {
        EnemySpawnPoint[] pts = FindObjectsByType<EnemySpawnPoint>(FindObjectsInactive.Exclude);
        foreach (EnemySpawnPoint sp in pts)
        {
            if (sp.prefab == null) continue;
            Vector3 p = sp.transform.position;
            p.y = GroundY(p) + 0.25f;
            GameObject e = Instantiate(sp.prefab, p, Quaternion.Euler(0f, sp.yaw, 0f), Container());
            e.name = sp.prefab.name;
        }
    }

    public int ClearAll()
    {
        Transform c = Container();
        int n = 0;
        for (int i = c.childCount - 1; i >= 0; i--)
        {
            Destroy(c.GetChild(i).gameObject);
            n++;
        }
        // stray arrows / fireballs that are still flying
        foreach (Fireball f in FindObjectsByType<Fireball>(FindObjectsInactive.Exclude)) Destroy(f.gameObject);
        return n;
    }

    public void Respawn()
    {
        ClearAll();
        SpawnAll();
    }

    public string SpawnTestEnemy(Transform player)
    {
        if (testPrefabs == null || testPrefabs.Length == 0) return "";
        GameObject prefab = testPrefabs[testIndex % testPrefabs.Length];
        testIndex++;
        Vector3 f = player.forward; f.y = 0f; f.Normalize();
        Vector3 p = player.position + f * 9f;
        p.y = GroundY(p) + 0.25f;
        GameObject e = Instantiate(prefab, p, Quaternion.LookRotation(-f), Container());
        e.name = prefab.name;
        return prefab.name;
    }
}

// Candle-like flicker for fires and lanterns.
public class FlickerLight : MonoBehaviour
{
    public float baseIntensity = 2f;
    public float amount = 0.25f;
    public float speed = 6f;
    Light l;
    float seed;

    void Awake() { l = GetComponent<Light>(); seed = Random.value * 100f; }

    void Update()
    {
        if (l == null) return;
        float n = Mathf.PerlinNoise(seed, Time.time * speed) * 2f - 1f;
        l.intensity = baseIntensity * (1f + n * amount);
    }
}
