using UnityEngine;
using UnityEngine.InputSystem;

// A pressable button on the start-area test board. Look at it and press E.
public class TestButton : MonoBehaviour
{
    public enum Act { ClearEnemies, RespawnEnemies, SpawnOne, HealAll, GodMode }
    public Act action;
    public string label = "";
    public Renderer lamp;                // lights up while the mode is on
    public Color onColor = Color.green;
    public Color offColor = Color.black;
}

// Handles E on those buttons, shows the prompt and a short message. Also F1/F2 as shortcuts.
public class TestStation : MonoBehaviour
{
    public float reach = 4f;
    Transform cam, player;
    Health health;
    ManaPool mana;
    TestButton looked;
    string message; float messageUntil;
    bool god;

    void Start()
    {
        FirstPersonMotor m = FindFirstObjectByType<FirstPersonMotor>();
        if (m != null)
        {
            player = m.transform;
            health = m.GetComponent<Health>();
            mana = m.GetComponent<ManaPool>();
        }
        if (Camera.main != null) cam = Camera.main.transform;
    }

    void Update()
    {
        if (cam == null || player == null) { Start(); return; }
        looked = null;
        RaycastHit hit;
        if (Physics.Raycast(cam.position, cam.forward, out hit, reach, ~0, QueryTriggerInteraction.Ignore))
            looked = hit.collider.GetComponentInParent<TestButton>();

        Keyboard kb = Keyboard.current;
        if (kb == null) return;
        if (looked != null && kb.eKey.wasPressedThisFrame) Press(looked);
        if (kb.f1Key.wasPressedThisFrame) Press(TestButton.Act.ClearEnemies);
        if (kb.f2Key.wasPressedThisFrame) Press(TestButton.Act.RespawnEnemies);
    }

    void Press(TestButton b) { Press(b.action); }

    void Press(TestButton.Act a)
    {
        EncounterManager em = EncounterManager.Instance;
        switch (a)
        {
            case TestButton.Act.ClearEnemies:
                int n = em != null ? em.ClearAll() : 0;
                Say("Nepřátelé odstraněni (" + n + ")");
                break;
            case TestButton.Act.RespawnEnemies:
                if (em != null) em.Respawn();
                Say("Nepřátelé obnoveni na původních místech");
                break;
            case TestButton.Act.SpawnOne:
                string s = em != null ? em.SpawnTestEnemy(player) : "";
                Say(s != "" ? "Vyvolán: " + s : "Žádný nepřítel k vyvolání");
                break;
            case TestButton.Act.HealAll:
                if (health != null) health.ResetHealth();
                if (mana != null) mana.Refill();
                Say("Zdraví a mana doplněny");
                break;
            case TestButton.Act.GodMode:
                god = !god;
                if (health != null) health.invulnerable = god;
                Say(god ? "Nesmrtelnost ZAPNUTA" : "Nesmrtelnost vypnuta");
                foreach (TestButton tb in FindObjectsByType<TestButton>(FindObjectsInactive.Exclude))
                    if (tb.action == TestButton.Act.GodMode && tb.lamp != null) SetLamp(tb, god);
                break;
        }
        Sfx.Play2D("weapon_switch", 0.8f, 0.8f, 0.03f);
    }

    static void SetLamp(TestButton tb, bool on)
    {
        Color c = on ? tb.onColor : tb.offColor;
        Material m = tb.lamp.material;
        m.SetColor("_BaseColor", c);
        m.SetColor("_EmissionColor", c * (on ? 3f : 0f));
    }

    void Say(string s) { message = s; messageUntil = Time.time + 2.5f; }

    void OnGUI()
    {
        GUIStyle st = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18, fontStyle = FontStyle.Bold };
        st.normal.textColor = new Color(1f, 0.85f, 0.55f);
        float w = Screen.width, h = Screen.height;
        if (looked != null)
            GUI.Label(new Rect(0, h * 0.58f, w, 30), "[E]  " + looked.label, st);
        if (Time.time < messageUntil)
            GUI.Label(new Rect(0, h * 0.12f, w, 30), message, st);
    }
}
