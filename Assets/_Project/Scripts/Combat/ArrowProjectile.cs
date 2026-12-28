using System;
using System.Collections.Generic;
using UnityEngine;

// Arrow in flight (used by the player's bow and by archers). The arrow model points along +Z with its
// tail at the pivot. Every frame the TIP is swept (raycast) from its old to its new position, so fast
// arrows never tunnel through thin things. Gravity gives a slight arc.
// A "power" arrow carries a wind vortex, can pierce several enemies (losing some damage each time)
// and keeps flying until it runs out of pierces or hits the world.
public class ArrowProjectile : MonoBehaviour
{
    public float speed = 40f;
    public float damage = 20f;
    public float knockback = 3f;
    public float gravity = 9.8f;
    public float tipLength = 0.88f;
    public float maxLife = 8f;
    public float stuckLife = 14f;

    public bool fromPlayer;
    public Transform ignoreRoot;          // the shooter
    public Vector3 originPosition;

    [Header("Power shot")]
    public bool power;
    public int pierce;                    // extra enemies it may go through
    public float pierceFalloff = 0.88f;   // damage multiplier after each pierced enemy

    // raised when a PLAYER arrow damages something (health, hit point, killed?)
    public static event Action<Health, Vector3, bool> PlayerArrowHit;

    Vector3 velocity;
    float age;
    bool stuck;
    AudioSource windLoop;
    readonly HashSet<Health> alreadyHit = new HashSet<Health>();

    public void Launch(Vector3 position, Vector3 direction, float arrowSpeed, float arrowDamage, bool player, Transform shooter)
    {
        transform.position = position;
        transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
        speed = arrowSpeed;
        damage = arrowDamage;
        fromPlayer = player;
        ignoreRoot = shooter;
        originPosition = position;
        velocity = direction.normalized * arrowSpeed;
        if (!player) Sfx.Play("arrow_whoosh", position, 0.8f, UnityEngine.Random.Range(0.9f, 1.1f), 0.05f, 45f);
    }

    public void MakePower(int pierceCount, float knockbackForce)
    {
        power = true;
        pierce = pierceCount;
        knockback = knockbackForce;
        gravity = 4f;                     // flies flatter
        WindFx.AttachFlight(transform);
        windLoop = Sfx.Loop("wind_flight", transform, 0.8f, 50f);
    }

    void Update()
    {
        if (stuck) return;
        float dt = Time.deltaTime;
        age += dt;
        if (age > maxLife) { Destroy(gameObject); return; }

        Vector3 tipOld = transform.position + transform.forward * tipLength;
        velocity += Vector3.down * gravity * dt;
        Vector3 newPos = transform.position + velocity * dt;
        Quaternion newRot = velocity.sqrMagnitude > 0.01f ? Quaternion.LookRotation(velocity.normalized, Vector3.up) : transform.rotation;
        Vector3 tipNew = newPos + (newRot * Vector3.forward) * tipLength;

        Vector3 d = tipNew - tipOld;
        float dist = d.magnitude;
        if (dist > 0.0001f)
        {
            RaycastHit[] hits = Physics.RaycastAll(tipOld, d / dist, dist, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                if (ignoreRoot != null && hit.collider.transform.IsChildOf(ignoreRoot)) continue;
                if (hit.collider.GetComponentInParent<ArrowProjectile>() != null) continue;

                Health h = hit.collider.GetComponentInParent<Health>();
                if (h != null)
                {
                    bool isPlayer = h.GetComponent<FirstPersonMotor>() != null;
                    if (h.IsDead) continue;
                    if (fromPlayer == isPlayer) continue;     // no friendly fire either way
                    if (alreadyHit.Contains(h)) continue;
                    alreadyHit.Add(h);

                    bool wasAlive = !h.IsDead;
                    Sfx.Play("arrow_hit_flesh", hit.point, power ? 1f : 0.8f, 1f, 0.08f, 45f);
                    h.TakeDamage(damage, originPosition, knockback);
                    if (fromPlayer && PlayerArrowHit != null) PlayerArrowHit(h, hit.point, h.IsDead && wasAlive);

                    if (pierce > 0)
                    {
                        pierce--;
                        damage *= pierceFalloff;
                        continue;                              // keeps flying through the enemy
                    }
                    StickAt(hit, hit.collider.transform, 0.35f, 5f);
                }
                else
                {
                    StickAt(hit, null, 0.15f, stuckLife);
                }
                return;
            }
        }

        transform.position = newPos;
        transform.rotation = newRot;
    }

    void StickAt(RaycastHit hit, Transform parent, float embed, float life)
    {
        stuck = true;
        Quaternion rot = velocity.sqrMagnitude > 0.01f ? Quaternion.LookRotation(velocity.normalized, Vector3.up) : transform.rotation;
        transform.rotation = rot;
        transform.position = hit.point - rot * Vector3.forward * (tipLength - embed);
        if (parent != null) transform.SetParent(parent, true);
        WindFx.Stop(transform);
        if (windLoop != null) { Destroy(windLoop.gameObject); windLoop = null; }
        if (parent == null) Sfx.Play("arrow_hit_wood", hit.point, 0.9f, 1f, 0.08f, 45f);
        Destroy(gameObject, life);
    }
}
