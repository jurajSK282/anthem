using UnityEngine;

// Plays the ambient music pieces one after another, never on top of each other: a piece fades in, plays twice,
// fades out, then there is a long silence (only the quiet ambience stays) before the next, different piece.
public class MusicDirector : MonoBehaviour
{
    public string[] tracks = { "amb_rec_a", "amb_rec_b" };
    public int repeats = 1;
    public float volume = 0.7f;
    public float fadeIn = 4f;
    public float fadeOut = 6f;
    public Vector2 silence = new Vector2(7f, 15f);
    public float firstDelay = 3f;

    AudioSource src;
    float nextStart;
    float startedAt, duration;
    bool playing;
    int last = -1;

    void Awake()
    {
        src = gameObject.AddComponent<AudioSource>();
        src.spatialBlend = 0f;
        src.playOnAwake = false;
        src.loop = true;
        src.volume = 0f;
    }

    void Start() { nextStart = Time.time + firstDelay; }

    void Update()
    {
        if (!playing)
        {
            if (Time.time >= nextStart) Begin();
            return;
        }
        float t = Time.time - startedAt;
        if (t >= duration) { src.Stop(); playing = false; nextStart = Time.time + Random.Range(silence.x, silence.y); return; }
        float v = Mathf.Min(Mathf.Clamp01(t / fadeIn), Mathf.Clamp01((duration - t) / fadeOut));
        src.volume = volume * v * v * (3f - 2f * v);   // smoothstep
    }

    void Begin()
    {
        int i;
        do { i = Random.Range(0, tracks.Length); } while (tracks.Length > 1 && i == last);
        last = i;
        AudioClip c = Sfx.Pick(tracks[i]);
        if (c == null) { nextStart = Time.time + 30f; return; }
        src.clip = c;
        src.volume = 0f;
        src.loop = true;
        src.Play();
        startedAt = Time.time;
        duration = c.length * repeats;
        playing = true;
    }
}
