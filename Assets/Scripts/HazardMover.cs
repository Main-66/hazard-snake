using UnityEngine;

/// <summary>
/// A patrolling hazard block. It moves CONTINUOUSLY along its lane every FixedUpdate,
/// while the snake only advances one grid cell every few FixedUpdates. That mismatch is
/// deliberate: it is what forces the agent to learn genuine dodging/timing instead of
/// turn-by-turn puzzle solving.
///
/// Set one hazard to moveAlongX = true and the other to false so they sweep
/// perpendicular lanes.
/// </summary>
public class HazardMover : MonoBehaviour
{
    [Tooltip("True: sweeps along X. False: sweeps along Z.")]
    public bool moveAlongX = true;

    [Tooltip("Units per second. 4.5 is the tuned default; 2.5 is much easier for a fresh brain.")]
    public float speed = 4.5f;

    [Tooltip("Half-size used when the hazard is reset without an explicit arena size.")]
    public int defaultArenaHalfSize = 7;

    float limit = 6.5f;
    float direction = 1f;
    bool initialized;

    /// <summary>
    /// Picks a fresh random lane and direction. Called at the start of every snake episode
    /// so the 16 parallel arenas do not all see the same hazard pattern.
    /// </summary>
    public void ResetHazard(int arenaHalfSize)
    {
        int half = Mathf.Max(3, arenaHalfSize);
        limit = half - 0.5f;
        direction = Random.value > 0.5f ? 1f : -1f;

        // Keep the lane at least 2 cells from the centre row/column so a hazard can never
        // materialise on top of the freshly reset snake head at (0, 0).
        int laneMin = 2;
        int laneMax = Mathf.Max(laneMin + 1, half);   // Random.Range(int, int) is exclusive
        int lane = Random.Range(laneMin, laneMax);
        if (Random.value > 0.5f)
        {
            lane = -lane;
        }

        float startPos = Random.Range(-limit, limit);

        transform.localPosition = moveAlongX
            ? new Vector3(startPos, 0.5f, lane)
            : new Vector3(lane, 0.5f, startPos);

        initialized = true;
    }

    void FixedUpdate()
    {
        if (!initialized)
        {
            ResetHazard(defaultArenaHalfSize);
        }

        Vector3 pos = transform.localPosition;
        float delta = direction * speed * Time.fixedDeltaTime;

        if (moveAlongX)
        {
            pos.x += delta;
            if (Mathf.Abs(pos.x) >= limit)
            {
                pos.x = Mathf.Clamp(pos.x, -limit, limit);
                direction = -direction;
            }
        }
        else
        {
            pos.z += delta;
            if (Mathf.Abs(pos.z) >= limit)
            {
                pos.z = Mathf.Clamp(pos.z, -limit, limit);
                direction = -direction;
            }
        }

        transform.localPosition = pos;
    }
}
