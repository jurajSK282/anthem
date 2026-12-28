using UnityEngine;

// Forest ambience: wind, a low drone and crickets looping under everything, plus random one-off sounds around the
// player (owls, creaking branches, snaps in the dark, crackling embers). Also makes sure the player has PlayerAudio.
public class AmbientAudio : MonoBehaviour
{
    Transform player;
    float nextOwl, nextCreak, nextBranch, nextEmber, nextChime, nextSwell;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        FirstPersonMotor m = FindFirstObjectByType<FirstPersonMotor>();
        if (m == null) return;
        if (m.GetComponent<PlayerAudio>() == null) m.gameObject.AddComponent<PlayerAudio>();
        if (FindFirstObjectByType<AmbientAudio>() == null)
        {
            GameObject go = new GameObject("Ambience");
            go.AddComponent<AmbientAudio>();
        }
        if (FindFirstObjectByType<AudioListener>() == null && Camera.main != null)
            Camera.main.gameObject.AddComponent<AudioListener>();
    }

    void Start()
    {
        FirstPersonMotor m = FindFirstObjectByType<FirstPersonMotor>();
        if (m != null) player = m.transform;
        // the two recordings are music pieces: played one after another with long pauses (never together)
        gameObject.AddComponent<MusicDirector>();
        // quiet magical shimmer under everything
        // no constant loops (removed)
        nextChime = Time.time + Random.Range(15f, 35f);
        nextSwell = Time.time + Random.Range(30f, 60f);
        // removed
        // removed
        nextOwl = Time.time + Random.Range(8f, 25f);
        nextCreak = Time.time + Random.Range(6f, 15f);
        nextBranch = Time.time + Random.Range(10f, 30f);
        nextEmber = Time.time + Random.Range(1f, 3f);
    }

    void Update()
    {
        if (player == null) return;
        Vector3 p = player.position;
        if (Time.time >= nextChime)
        {
            nextChime = Time.time + Random.Range(25f, 55f);
            Sfx.Play("amb_magic_chime", Around(p, 6f, 18f, Random.Range(1.5f, 5f)), 0.5f, Random.Range(0.95f, 1.05f), 0.02f, 40f);
        }
        if (Time.time >= nextSwell)
        {
            nextSwell = Time.time + Random.Range(45f, 90f);
            Sfx.Play("amb_magic_swell", Around(p, 8f, 20f, 3f), 0.45f, 1f, 0.02f, 45f);
        }
        if (Time.time >= nextOwl)
        {
            nextOwl = Time.time + Random.Range(45f, 100f);
            Sfx.Play("amb_owl", Around(p, 28f, 45f, Random.Range(6f, 14f)), 0.7f, Random.Range(0.9f, 1.1f), 0.02f, 90f);
        }
        if (Time.time >= nextCreak)
        {
            nextCreak = Time.time + Random.Range(25f, 60f);
            Sfx.Play("amb_creak", Around(p, 8f, 25f, Random.Range(1f, 6f)), 0.55f, Random.Range(0.8f, 1.15f), 0.05f, 50f);
        }
        if (Time.time >= nextBranch)
        {
            nextBranch = Time.time + Random.Range(35f, 90f);
            Sfx.Play("amb_branch", Around(p, 10f, 30f, 0.5f), 0.7f, Random.Range(0.85f, 1.1f), 0.05f, 60f);
        }
        if (Time.time >= nextEmber)
        {
            nextEmber = Time.time + Random.Range(3f, 9f);
            Sfx.Play("amb_ember", Around(p, 3f, 12f, 0.3f), Random.Range(0.25f, 0.45f), Random.Range(0.8f, 1.3f), 0.1f, 25f);
        }
    }

    static Vector3 Around(Vector3 center, float minR, float maxR, float height)
    {
        float a = Random.value * Mathf.PI * 2f;
        float r = Random.Range(minR, maxR);
        return center + new Vector3(Mathf.Cos(a) * r, height, Mathf.Sin(a) * r);
    }
}
