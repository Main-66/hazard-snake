using System.Collections.Generic;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;

/// <summary>
/// Top-down, integer-grid snake agent.
///
/// Design notes (why this is not a plain "move every frame" agent):
///  * The head only ever moves ONE unit per decision and is snapped to the integer
///    grid, so the tail can simply replay the head's previous cells. No physics
///    interpolation, no float drift, no tail book-keeping bugs.
///  * Hazards (HazardMover) keep moving every FixedUpdate, i.e. *between* the snake's
///    discrete steps. That is what turns "step on a square" into "dodge a moving thing".
///  * The agent drives its own decision clock (a fixed number of FixedUpdates per grid
///    step) instead of using a DecisionRequester, so snake steps and hazard motion stay
///    in a stable ratio.
///
/// Action space (Behavior Parameters -> 1 discrete branch, size 4):
///   0 = Up (+Z), 1 = Right (+X), 2 = Down (-Z), 3 = Left (-X)
/// The head never rotates: the ray sensor and the vector observations therefore stay in
/// arena axes, so the policy can map an absolute move directly onto "food is that way".
/// Reversing into the snake's own body is masked out while it has a tail.
///
/// Observation vector (Behavior Parameters -> Vector Observation Space Size = 4):
///   0) food direction X in arena space
///   1) food direction Z in arena space
///   2) normalized straight-line distance to food
///   3) normalized tail length (progress / score proxy)
/// Everything spatial is handled by the stacked Ray Perception Sensor 3D.
/// </summary>
public class SnakeAgent : Agent
{
    [Header("References")]
    [Tooltip("The single food transform that lives inside this arena.")]
    public Transform food;

    [Tooltip("Tail segment prefab (tagged 'Tail', non-trigger BoxCollider).")]
    public GameObject tailPrefab;

    [Tooltip("Root of this arena. Tail segments are parented here so an arena can be moved/duplicated freely.")]
    public Transform arenaTransform;

    [Tooltip("Hazards belonging to THIS arena only.")]
    public HazardMover[] hazards;

    [Header("Grid Settings")]
    [Tooltip("Playable coordinates run from -arenaHalfSize to +arenaHalfSize.")]
    public int arenaHalfSize = 7;

    [Tooltip("How many FixedUpdates pass between two grid steps. Higher = slower snake.")]
    public int fixedUpdatesPerMove = 5;

    [Header("Rewards")]
    public float foodReward = 1.0f;
    public float deathReward = -1.0f;
    public float approachReward = 0.02f;
    public float retreatPenalty = -0.025f;

    [Header("Debug")]
    public bool logEpisodes = false;

    // Tail segments, index 0 = closest to the head.
    readonly List<Transform> tailSegments = new List<Transform>();
    readonly List<Vector3> freeCells = new List<Vector3>();

    // Absolute grid directions, indexed by the discrete action value.
    static readonly Vector3[] Directions =
    {
        new Vector3(0f, 0f, 1f),    // 0 Up
        new Vector3(1f, 0f, 0f),    // 1 Right
        new Vector3(0f, 0f, -1f),   // 2 Down
        new Vector3(-1f, 0f, 0f),   // 3 Left
    };

    int stepCounter;
    bool growNextMove;
    float prevDistanceToFood;
    int queuedHeuristicAction = -1;   // -1 means "keep going in currentDirection"
    int currentDirection;             // 0 Up, 1 Right, 2 Down, 3 Left
    bool episodeOver;
    int movesThisEpisode;

    // EndEpisode() runs OnEpisodeBegin() synchronously, so `episodeOver` is already back to
    // false when other trigger callbacks of the same physics step fire. This flag keeps the
    // remaining callbacks from terminating (and logging) the freshly started episode again.
    bool terminatedThisPhysicsStep;

    public int TailLength { get { return tailSegments.Count; } }
    public int MovesThisEpisode { get { return movesThisEpisode; } }
    public bool IsEpisodeOver { get { return episodeOver; } }

    public override void OnEpisodeBegin()
    {
        // 1. Remove the old tail.
        for (int i = 0; i < tailSegments.Count; i++)
        {
            if (tailSegments[i] != null)
            {
                Destroy(tailSegments[i].gameObject);
            }
        }
        tailSegments.Clear();

        // 2. Reset the head to the middle of the arena. The head never rotates; movement is
        // absolute (up/right/down/left), which is what the grid arena is shaped for.
        transform.localPosition = new Vector3(0f, 0.5f, 0f);
        transform.localRotation = Quaternion.identity;

        stepCounter = 0;
        growNextMove = false;
        queuedHeuristicAction = -1;
        currentDirection = 0;
        episodeOver = false;
        movesThisEpisode = 0;

        // 3. Reset the hazards and let a curriculum YAML override their speed.
        float hazardSpeed = 4.5f;
        if (Academy.IsInitialized)
        {
            hazardSpeed = Academy.Instance.EnvironmentParameters.GetWithDefault("hazard_speed", hazardSpeed);
        }

        if (hazards != null)
        {
            for (int i = 0; i < hazards.Length; i++)
            {
                if (hazards[i] == null)
                {
                    continue;
                }
                hazards[i].speed = hazardSpeed;
                hazards[i].ResetHazard(arenaHalfSize);
            }
        }

        // 4. Place the food and remember the starting distance for reward shaping.
        SpawnFood();
        if (food != null)
        {
            prevDistanceToFood = Vector3.Distance(transform.localPosition, food.localPosition);
        }

        if (logEpisodes)
        {
            Debug.Log(name + ": episode begin (tail " + tailSegments.Count + ")");
        }
    }

    void Update()
    {
        // Buffer one key press so manual play still feels responsive between grid steps.
        // W/Up = up, D/Right = right, S/Down = down, A/Left = left.
        if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow))
        {
            queuedHeuristicAction = 0;
        }
        else if (Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow))
        {
            queuedHeuristicAction = 1;
        }
        else if (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow))
        {
            queuedHeuristicAction = 2;
        }
        else if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow))
        {
            queuedHeuristicAction = 3;
        }
    }

    void FixedUpdate()
    {
        terminatedThisPhysicsStep = false;

        if (episodeOver)
        {
            return;
        }

        stepCounter++;
        if (stepCounter >= Mathf.Max(1, fixedUpdatesPerMove))
        {
            stepCounter = 0;
            RequestDecision();
        }
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        if (food == null)
        {
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(1f);
            sensor.AddObservation(Mathf.Clamp01(tailSegments.Count / 30f));
            return;
        }

        // Positions are arena-local and the head never rotates, so this direction is already
        // in the same frame as the discrete Up/Right/Down/Left actions.
        Vector3 deltaArena = food.localPosition - transform.localPosition;
        float distance = deltaArena.magnitude;

        Vector3 directionArena = Vector3.zero;
        if (distance > 0.0001f)
        {
            directionArena = deltaArena / distance;
        }

        sensor.AddObservation(directionArena.x);
        sensor.AddObservation(directionArena.z);
        sensor.AddObservation(Mathf.Clamp01(distance / (arenaHalfSize * 2f)));
        sensor.AddObservation(Mathf.Clamp01(tailSegments.Count / 30f));
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        if (episodeOver)
        {
            return; // A trigger already ended this episode earlier in the step.
        }

        int moveAction = Mathf.Clamp(actions.DiscreteActions[0], 0, 3);

        // Standard snake rule: you cannot move straight back into your own body. The action
        // mask below hides it from the policy; this clamp also protects keyboard input.
        if (tailSegments.Count > 0 && moveAction == (currentDirection + 2) % 4)
        {
            moveAction = currentDirection;
        }
        currentDirection = moveAction;

        Vector3 previousHeadPos = transform.localPosition;

        // Move exactly one grid cell in the chosen absolute direction, then snap to integers
        // to kill float drift.
        Vector3 nextPos = previousHeadPos + Directions[moveAction];
        transform.localPosition = new Vector3(
            Mathf.Round(nextPos.x),
            0.5f,
            Mathf.Round(nextPos.z)
        );

        movesThisEpisode++;

        // Tail: either grow by one at the old head cell, or recycle the last segment.
        if (growNextMove && tailPrefab != null)
        {
            GameObject newSegment = Instantiate(tailPrefab, arenaTransform);
            newSegment.transform.localPosition = previousHeadPos;
            newSegment.transform.localRotation = Quaternion.identity;
            tailSegments.Insert(0, newSegment.transform);
            growNextMove = false;
        }
        else if (tailSegments.Count > 0)
        {
            Transform lastSegment = tailSegments[tailSegments.Count - 1];
            tailSegments.RemoveAt(tailSegments.Count - 1);
            lastSegment.localPosition = previousHeadPos;
            tailSegments.Insert(0, lastSegment);
        }

        // Distance shaping. Slightly harsher on retreat so the agent cannot farm reward
        // by oscillating back and forth between two cells.
        if (food != null)
        {
            float currentDistance = Vector3.Distance(transform.localPosition, food.localPosition);
            AddReward(currentDistance < prevDistanceToFood ? approachReward : retreatPenalty);
            prevDistanceToFood = currentDistance;
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (episodeOver || terminatedThisPhysicsStep)
        {
            return;
        }

        if (other.CompareTag("Food"))
        {
            AddReward(foodReward);
            growNextMove = true;
            SpawnFood();

            if (food != null)
            {
                prevDistanceToFood = Vector3.Distance(transform.localPosition, food.localPosition);
            }
        }
        else if (other.CompareTag("Wall") || other.CompareTag("Tail") || other.CompareTag("Hazard"))
        {
            episodeOver = true;
            terminatedThisPhysicsStep = true;
            SetReward(deathReward); // Replace this step's shaping with a clean terminal signal.
            EndEpisode();           // Calls OnEpisodeBegin() synchronously.
        }
    }

    /// <summary>
    /// Spawns food on a uniformly chosen free cell (not on the head, the tail, or in a
    /// hazard's current lane block). Falls back gracefully when the arena is almost full.
    /// </summary>
    void SpawnFood()
    {
        if (food == null)
        {
            return;
        }

        freeCells.Clear();
        Vector3 headCell = transform.localPosition;

        for (int x = -arenaHalfSize; x <= arenaHalfSize; x++)
        {
            for (int z = -arenaHalfSize; z <= arenaHalfSize; z++)
            {
                Vector3 cell = new Vector3(x, 0.5f, z);

                if (Vector3.Distance(cell, headCell) < 0.5f)
                {
                    continue;
                }

                bool blocked = false;

                for (int i = 0; i < tailSegments.Count; i++)
                {
                    if (tailSegments[i] != null &&
                        Vector3.Distance(cell, tailSegments[i].localPosition) < 0.5f)
                    {
                        blocked = true;
                        break;
                    }
                }

                if (!blocked && hazards != null)
                {
                    for (int i = 0; i < hazards.Length; i++)
                    {
                        if (hazards[i] == null)
                        {
                            continue;
                        }

                        Vector3 hazardPos = hazards[i].transform.localPosition;
                        if (Mathf.Abs(hazardPos.x - cell.x) < 1.0f &&
                            Mathf.Abs(hazardPos.z - cell.z) < 1.0f)
                        {
                            blocked = true;
                            break;
                        }
                    }
                }

                if (!blocked)
                {
                    freeCells.Add(cell);
                }
            }
        }

        if (freeCells.Count == 0)
        {
            // Board is full; leave the food where it is rather than throwing.
            return;
        }

        food.localPosition = freeCells[Random.Range(0, freeCells.Count)];
    }

    public override void WriteDiscreteActionMask(IDiscreteActionMask actionMask)
    {
        // While the snake has a body, moving straight back into it is not a legal move.
        if (tailSegments.Count > 0)
        {
            actionMask.SetActionEnabled(0, (currentDirection + 2) % 4, false);
        }
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        // DiscreteActions is a read-only property returning a struct wrapper around the real
        // action array. Copy it into a local (the wrapper still points at the same array) before
        // writing: `actionsOut.DiscreteActions[0] = x` does not compile (CS1612).
        var discreteActions = actionsOut.DiscreteActions;
        discreteActions[0] = queuedHeuristicAction >= 0 ? queuedHeuristicAction : currentDirection;
        queuedHeuristicAction = -1;
    }
}
