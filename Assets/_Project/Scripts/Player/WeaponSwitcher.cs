using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// Number keys 1 / 2 / 3 switch weapons (sword / bow / spell). The held weapon dips out of view,
// the next one rises in. Each slot owns the Behaviour that handles its attacks (PlayerCombat for the
// sword); only the equipped slot's behaviour is enabled. Slots marked unavailable show a short message.
public class WeaponSwitcher : MonoBehaviour
{
    [System.Serializable]
    public class Slot
    {
        public string name = "Weapon";
        public Transform root;                 // moved/hidden while switching
        public Behaviour behaviour;            // enabled only while equipped
        public bool available = true;
        public string unavailableMessage = "Not available yet";
    }

    public Slot[] slots;
    public int current = 0;
    public float switchTime = 0.24f;
    public Vector3 loweredPosition = new Vector3(0.04f, -0.65f, -0.05f);
    public Vector3 loweredEuler = new Vector3(50f, 0f, -12f);

    public bool IsSwitching { get; private set; }
    public string CurrentName => slots != null && current >= 0 && current < slots.Length ? slots[current].name : "";

    string message;
    float messageTimer;
    GUIStyle style;

    void Start()
    {
        if (slots == null) return;
        for (int i = 0; i < slots.Length; i++)
        {
            bool on = i == current && slots[i].available;
            if (slots[i].root != null) slots[i].root.gameObject.SetActive(on);
            if (slots[i].behaviour != null) slots[i].behaviour.enabled = on;
        }
    }

    void Update()
    {
        if (messageTimer > 0f) messageTimer -= Time.unscaledDeltaTime;

        Keyboard kb = Keyboard.current;
        if (kb == null || slots == null || IsSwitching) return;

        if (kb.digit1Key.wasPressedThisFrame) TrySwitch(0);
        else if (kb.digit2Key.wasPressedThisFrame) TrySwitch(1);
        else if (kb.digit3Key.wasPressedThisFrame) TrySwitch(2);
    }

    void TrySwitch(int index)
    {
        if (index < 0 || index >= slots.Length || index == current) return;

        // don't swap in the middle of a swing
        IWeaponBusy busy = slots[current].behaviour as IWeaponBusy;
        if (busy != null && busy.IsBusy) return;

        Slot target = slots[index];
        if (!target.available)
        {
            message = target.name + ": " + target.unavailableMessage;
            messageTimer = 1.8f;
            return;
        }
        StartCoroutine(Switch(index));
    }

    IEnumerator Switch(int to)
    {
        IsSwitching = true;
        Slot from = slots[current];
        Slot next = slots[to];

        if (from.behaviour != null) from.behaviour.enabled = false;

        // lower the current weapon
        yield return Move(from.root, Vector3.zero, Quaternion.identity, loweredPosition, Quaternion.Euler(loweredEuler), switchTime * 0.5f);
        if (from.root != null)
        {
            from.root.gameObject.SetActive(false);
            from.root.localPosition = Vector3.zero;
            from.root.localRotation = Quaternion.identity;
        }

        current = to;
        Sfx.Play2D("weapon_switch", 0.7f);

        // raise the new one
        if (next.root != null)
        {
            next.root.localPosition = loweredPosition;
            next.root.localRotation = Quaternion.Euler(loweredEuler);
            next.root.gameObject.SetActive(true);
        }
        yield return Move(next.root, loweredPosition, Quaternion.Euler(loweredEuler), Vector3.zero, Quaternion.identity, switchTime * 0.5f);

        if (next.behaviour != null) next.behaviour.enabled = true;
        IsSwitching = false;
    }

    IEnumerator Move(Transform t, Vector3 p0, Quaternion r0, Vector3 p1, Quaternion r1, float time)
    {
        if (t == null) yield break;
        float e = 0f;
        while (e < time)
        {
            e += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(e / time);
            k = k * k * (3f - 2f * k);
            t.localPosition = Vector3.Lerp(p0, p1, k);
            t.localRotation = Quaternion.Slerp(r0, r1, k);
            yield return null;
        }
        t.localPosition = p1;
        t.localRotation = r1;
    }

    void OnGUI()
    {
        if (slots == null) return;

        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label);
            style.fontSize = 16;
            style.fontStyle = FontStyle.Bold;
            style.alignment = TextAnchor.MiddleLeft;
        }

        // slot indicator, bottom-left above the health bar
        float x = 24f;
        float y = Screen.height - 78f;
        for (int i = 0; i < slots.Length; i++)
        {
            bool active = i == current;
            GUI.color = active ? new Color(1f, 0.75f, 0.3f, 1f) : new Color(1f, 1f, 1f, slots[i].available ? 0.45f : 0.2f);
            GUI.Label(new Rect(x, y, 140f, 24f), (i + 1) + "  " + slots[i].name, style);
            x += 110f;
        }

        if (messageTimer > 0f)
        {
            GUI.color = new Color(1f, 0.8f, 0.5f, Mathf.Clamp01(messageTimer));
            GUI.Label(new Rect(24f, y - 28f, 500f, 24f), message, style);
        }
        GUI.color = Color.white;
    }
}
