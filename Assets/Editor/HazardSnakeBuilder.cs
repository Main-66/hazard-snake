using System.Collections.Generic;
using System.IO;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using Unity.InferenceEngine;
using UnityEngine;


/// <summary>
/// One-click scene/prefab generator for the Hazard Snake environment.
///
/// Why an editor script instead of hand-made .unity/.prefab files?
/// Unity scene YAML hard-codes component GUIDs and fileIDs, so a generated scene is far
/// more reliable than a hand-written one. This builder produces exactly the hierarchy the
/// written guide describes (tags, materials, prefab, 16-arena training scene) in a few
/// seconds and can be re-run any time.
///
/// Menu: Tools > Hazard Snake > Build Everything
/// </summary>
public static class HazardSnakeBuilder
{
    const string PrefabDir = "Assets/Prefabs";
    const string SceneDir = "Assets/Scenes";
    const string MaterialDir = "Assets/Materials";

    const string ArenaPrefabPath = PrefabDir + "/Arena.prefab";
    const string TailPrefabPath = PrefabDir + "/TailSegment.prefab";
    const string TestScenePath = SceneDir + "/SnakeArena.unity";
    const string TrainingScenePath = SceneDir + "/SnakeTraining.unity";

    // Optional committed inference model. SnakeArena.unity plays the trained policy when this
    // exists and falls back to heuristic controls when it does not.
    const string DemoModelPath = "Assets/Models/SnakeBrain.onnx";

    const int ArenaHalfSize = 7;
    const int TrainingArenaCount = 16;   // 4 x 4
    const float TrainingArenaSpacing = 25f;

    class ArenaMaterials
    {
        public Material floor;
        public Material wall;
        public Material food;
        public Material hazard;
        public Material head;
        public Material tail;
    }

    [MenuItem("Tools/Hazard Snake/Build Everything (Prefabs + Scenes)", false, 0)]
    public static void BuildEverything()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        EnsureFolder("Assets", "Prefabs");
        EnsureFolder("Assets", "Scenes");
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets", "Models");

        EnsureTags("Wall", "Food", "Tail", "Hazard");
        WarnAboutMissingTags("Wall", "Food", "Tail", "Hazard");
        EnsureBothInputHandlers();

        ArenaMaterials materials = CreateMaterials();
        GameObject tailPrefab = BuildTailPrefab(materials.tail);
        GameObject arenaPrefab = BuildArenaPrefab(materials, tailPrefab);

        if (arenaPrefab == null)
        {
            EditorUtility.DisplayDialog(
                "Hazard Snake",
                "Arena prefab could not be built. Check the Console for the first error and re-run the menu item.",
                "OK");
            return;
        }

        BuildSingleArenaScene(arenaPrefab);
        BuildTrainingScene(arenaPrefab);
        AddScenesToBuildSettings();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (!File.Exists(DemoModelPath))
        {
            Debug.LogWarning("[HazardSnake] No trained model at " + DemoModelPath + ". " +
                             "SnakeArena.unity stays on Behavior Type = Default (keyboard play). " +
                             "Train first, then copy results/<run-id>/SnakeBrain.onnx there.");
        }

        Debug.Log("[HazardSnake] Built " + ArenaPrefabPath + ", " + TailPrefabPath + ", " +
                  TestScenePath + " and " + TrainingScenePath + " (" + TrainingArenaCount + " arenas).");

        EditorUtility.DisplayDialog(
            "Hazard Snake",
            "Environment built.\n\n" +
            "1. Open Assets/Scenes/SnakeArena.unity and press Play to watch the trained policy.\n" +
            "2. To steer manually, select SnakeHead and set Behavior Type = Heuristic Only.\n" +
            "3. Open Assets/Scenes/SnakeTraining.unity (16 arenas, Behavior Type = Default) to train.",
            "OK");
    }

    [MenuItem("Tools/Hazard Snake/Rebuild Arena Prefab Only", false, 1)]
    public static void RebuildPrefabOnly()
    {
        EnsureFolder("Assets", "Prefabs");
        EnsureFolder("Assets", "Materials");
        EnsureTags("Wall", "Food", "Tail", "Hazard");
        WarnAboutMissingTags("Wall", "Food", "Tail", "Hazard");

        ArenaMaterials materials = CreateMaterials();
        GameObject tailPrefab = BuildTailPrefab(materials.tail);
        BuildArenaPrefab(materials, tailPrefab);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[HazardSnake] Rebuilt " + ArenaPrefabPath + " and " + TailPrefabPath + ".");
    }

    [MenuItem("Tools/Hazard Snake/Open Training Scene", false, 20)]
    public static void OpenTrainingScene()
    {
        if (!File.Exists(TrainingScenePath))
        {
            EditorUtility.DisplayDialog("Hazard Snake", "Training scene not found. Run 'Build Everything' first.", "OK");
            return;
        }

        EditorSceneManager.OpenScene(TrainingScenePath);
    }

    // ------------------------------------------------------------------ assets

    static void EnsureFolder(string parent, string child)
    {
        string path = parent + "/" + child;
        if (!AssetDatabase.IsValidFolder(path))
        {
            AssetDatabase.CreateFolder(parent, child);
        }
    }

    static ArenaMaterials CreateMaterials()
    {
        ArenaMaterials m = new ArenaMaterials();
        m.floor = GetOrCreateMaterial("Floor", new Color(0.13f, 0.14f, 0.17f));
        m.wall = GetOrCreateMaterial("Wall", new Color(0.38f, 0.40f, 0.46f));
        m.food = GetOrCreateMaterial("Food", new Color(0.20f, 0.85f, 0.30f));
        m.hazard = GetOrCreateMaterial("Hazard", new Color(0.90f, 0.16f, 0.16f));
        m.head = GetOrCreateMaterial("SnakeHead", new Color(0.20f, 0.55f, 1.00f));
        m.tail = GetOrCreateMaterial("SnakeTail", new Color(0.55f, 0.80f, 1.00f));
        return m;
    }

    static Material GetOrCreateMaterial(string name, Color color)
    {
        string path = MaterialDir + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }
            if (shader == null)
            {
                shader = Shader.Find("Legacy Shaders/Diffuse");
            }
            if (shader == null)
            {
                Debug.LogError("[HazardSnake] No usable shader found for materials.");
                return null;
            }

            material = new Material(shader);
            material.name = name;
            AssetDatabase.CreateAsset(material, path);
        }

        if (material.HasProperty("_BaseColor"))
        {
            material.SetColor("_BaseColor", color);
        }
        if (material.HasProperty("_Color"))
        {
            material.SetColor("_Color", color);
        }

        EditorUtility.SetDirty(material);
        return material;
    }

    static GameObject CreateCube(string name, Transform parent, Vector3 localPosition,
        Vector3 localScale, Material material, string tag)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = localScale;

        MeshRenderer renderer = go.GetComponent<MeshRenderer>();
        if (renderer != null && material != null)
        {
            renderer.sharedMaterial = material;
        }

        if (!string.IsNullOrEmpty(tag))
        {
            SetTag(go, tag);
        }

        return go;
    }

    // ------------------------------------------------------------------ tags

    static void EnsureTags(params string[] tags)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0)
        {
            Debug.LogWarning("[HazardSnake] Could not open TagManager.asset; tags must be added manually.");
            return;
        }

        SerializedObject tagManager = new SerializedObject(assets[0]);
        SerializedProperty tagsProperty = tagManager.FindProperty("tags");
        if (tagsProperty == null)
        {
            Debug.LogWarning("[HazardSnake] TagManager has no 'tags' property; add tags manually.");
            return;
        }

        bool changed = false;

        for (int i = 0; i < tags.Length; i++)
        {
            bool exists = false;
            for (int j = 0; j < tagsProperty.arraySize; j++)
            {
                if (tagsProperty.GetArrayElementAtIndex(j).stringValue == tags[i])
                {
                    exists = true;
                    break;
                }
            }

            if (!exists)
            {
                tagsProperty.InsertArrayElementAtIndex(tagsProperty.arraySize);
                tagsProperty.GetArrayElementAtIndex(tagsProperty.arraySize - 1).stringValue = tags[i];
                changed = true;
            }
        }

        if (changed)
        {
            tagManager.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            Debug.Log("[HazardSnake] Added missing tags: " + string.Join(", ", tags));
        }
    }

    /// <summary>
    /// Returns the index of a user layer, creating it at <paramref name="preferredIndex"/> when free.
    /// Returns 0 (the Default layer) if it cannot be created.
    /// </summary>
    static int GetOrCreateLayer(string layerName, int preferredIndex)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0)
        {
            return 0;
        }

        SerializedObject tagManager = new SerializedObject(assets[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");
        if (layers == null)
        {
            return 0;
        }

        for (int i = 0; i < layers.arraySize; i++)
        {
            if (layers.GetArrayElementAtIndex(i).stringValue == layerName)
            {
                return i;
            }
        }

        if (preferredIndex < 8 || preferredIndex >= layers.arraySize)
        {
            return 0;
        }

        SerializedProperty slot = layers.GetArrayElementAtIndex(preferredIndex);
        if (!string.IsNullOrEmpty(slot.stringValue))
        {
            Debug.LogWarning("[HazardSnake] Layer " + preferredIndex + " is already used by '" +
                             slot.stringValue + "'. Raycasts will fall back to all layers.");
            return 0;
        }

        slot.stringValue = layerName;
        tagManager.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
        return preferredIndex;
    }

    static void SetTag(GameObject go, string tag)
    {
        try
        {
            go.tag = tag;
        }
        catch (UnityException)
        {
            Debug.LogWarning("[HazardSnake] Tag '" + tag + "' is not registered yet. " +
                             "Re-run Tools > Hazard Snake > Build Everything once the Editor finishes importing.");
        }
    }

    static bool TagExists(string tag)
    {
        string[] tags = UnityEditorInternal.InternalEditorUtility.tags;
        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i] == tag)
            {
                return true;
            }
        }
        return false;
    }

    static void WarnAboutMissingTags(params string[] tags)
    {
        for (int i = 0; i < tags.Length; i++)
        {
            if (!TagExists(tags[i]))
            {
                Debug.LogWarning("[HazardSnake] Tag '" + tags[i] + "' is still missing. " +
                                 "Add it in Project Settings > Tags and Layers, then re-run Build Everything.");
            }
        }
    }

    /// <summary>
    /// The keyboard heuristic uses the legacy Input class, so make sure the project accepts
    /// both input backends (0 = old, 1 = new Input System, 2 = both).
    /// </summary>
    static void EnsureBothInputHandlers()
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
        if (assets == null || assets.Length == 0)
        {
            return;
        }

        SerializedObject settings = new SerializedObject(assets[0]);
        SerializedProperty handler = settings.FindProperty("activeInputHandler");
        if (handler != null && handler.intValue == 1)
        {
            handler.intValue = 2;
            settings.ApplyModifiedProperties();
            Debug.Log("[HazardSnake] Active input handling set to 'Both' (legacy Input + Input System).");
        }
    }

    // ------------------------------------------------------------------ prefabs

    static GameObject BuildTailPrefab(Material tailMaterial)
    {
        GameObject tail = CreateCube("TailSegment", null, Vector3.zero,
            new Vector3(0.8f, 0.8f, 0.8f), tailMaterial, "Tail");

        // Non-trigger collider: the head's trigger collider reports the hit when the snake
        // runs into its own body.
        BoxCollider collider = tail.GetComponent<BoxCollider>();
        if (collider != null)
        {
            collider.isTrigger = false;
        }

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(tail, TailPrefabPath);
        Object.DestroyImmediate(tail);
        return prefab;
    }

    static GameObject BuildArenaPrefab(ArenaMaterials materials, GameObject tailPrefab)
    {
        GameObject arena = new GameObject("Arena");
        arena.transform.position = Vector3.zero;
        arena.transform.rotation = Quaternion.identity;
        arena.transform.localScale = Vector3.one;

        // Floor.
        CreateCube("Floor", arena.transform, new Vector3(0f, -0.1f, 0f),
            new Vector3(15f, 0.2f, 15f), materials.floor, null);

        // Perimeter walls (1 unit tall, tagged Wall).
        CreateCube("Wall_North", arena.transform, new Vector3(0f, 0.5f, 8f),
            new Vector3(17f, 1f, 0.6f), materials.wall, "Wall");
        CreateCube("Wall_South", arena.transform, new Vector3(0f, 0.5f, -8f),
            new Vector3(17f, 1f, 0.6f), materials.wall, "Wall");
        CreateCube("Wall_East", arena.transform, new Vector3(8f, 0.5f, 0f),
            new Vector3(0.6f, 1f, 17f), materials.wall, "Wall");
        CreateCube("Wall_West", arena.transform, new Vector3(-8f, 0.5f, 0f),
            new Vector3(0.6f, 1f, 17f), materials.wall, "Wall");

        // Food (green, solid collider, tagged Food).
        GameObject food = CreateCube("Food", arena.transform, new Vector3(0f, 0.5f, 3f),
            new Vector3(0.8f, 0.8f, 0.8f), materials.food, "Food");
        BoxCollider foodCollider = food.GetComponent<BoxCollider>();
        if (foodCollider != null)
        {
            foodCollider.isTrigger = false;
        }

        // Two perpendicular patrolling hazards.
        GameObject hazardX = CreateCube("Hazard_X", arena.transform, new Vector3(2f, 0.5f, 4f),
            new Vector3(0.85f, 0.85f, 0.85f), materials.hazard, "Hazard");
        HazardMover hazardXMover = hazardX.AddComponent<HazardMover>();
        hazardXMover.moveAlongX = true;
        hazardXMover.speed = 4.5f;
        hazardXMover.defaultArenaHalfSize = ArenaHalfSize;
        hazardXMover.ResetHazard(ArenaHalfSize);

        GameObject hazardZ = CreateCube("Hazard_Z", arena.transform, new Vector3(4f, 0.5f, 2f),
            new Vector3(0.85f, 0.85f, 0.85f), materials.hazard, "Hazard");
        HazardMover hazardZMover = hazardZ.AddComponent<HazardMover>();
        hazardZMover.moveAlongX = false;
        hazardZMover.speed = 4.5f;
        hazardZMover.defaultArenaHalfSize = ArenaHalfSize;
        hazardZMover.ResetHazard(ArenaHalfSize);

        // Snake head.
        GameObject head = CreateCube("SnakeHead", arena.transform, new Vector3(0f, 0.5f, 0f),
            new Vector3(0.85f, 0.85f, 0.85f), materials.head, null);

        // A dedicated layer keeps the head's own collider out of its raycasts no matter how
        // Unity resolves casts that start inside a collider. Falls back to layer 0 if unavailable.
        int agentLayer = GetOrCreateLayer("SnakeAgent", 8);
        if (agentLayer > 0)
        {
            head.layer = agentLayer;
        }

        BoxCollider headCollider = head.GetComponent<BoxCollider>();
        headCollider.isTrigger = true; // Trigger-only so the head passes through, we react in OnTriggerEnter.

        Rigidbody body = head.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.isKinematic = true;       // Kinematic + trigger = reliable trigger events, no bouncing.
        body.collisionDetectionMode = CollisionDetectionMode.Discrete;

        // Agent (auto-adds BehaviorParameters through [RequireComponent]).
        SnakeAgent agent = head.AddComponent<SnakeAgent>();
        agent.food = food.transform;
        agent.tailPrefab = tailPrefab;
        agent.arenaTransform = arena.transform;
        agent.hazards = new HazardMover[] { hazardXMover, hazardZMover };
        agent.arenaHalfSize = ArenaHalfSize;
        agent.fixedUpdatesPerMove = 5;
        agent.MaxStep = 1000;
        agent.logEpisodes = false;

        // Behavior: name, 4 float observations, one discrete branch with 4 absolute moves
        // (0 = up, 1 = right, 2 = down, 3 = left).
        BehaviorParameters behavior = head.GetComponent<BehaviorParameters>();
        if (behavior == null)
        {
            behavior = head.AddComponent<BehaviorParameters>();
        }
        behavior.BehaviorName = "SnakeBrain";
        behavior.BehaviorType = BehaviorType.Default;
        behavior.BrainParameters.VectorObservationSize = 4;
        behavior.BrainParameters.NumStackedVectorObservations = 1;
        behavior.BrainParameters.ActionSpec = new ActionSpec(0, new int[] { 4 });

        // Rays: 6 per direction (13 total), 150 degree cone, 14 units, stacked 3 frames.
        // Stacking is what lets the network infer hazard velocity without explicit velocity inputs.
        RayPerceptionSensorComponent3D rays = head.GetComponent<RayPerceptionSensorComponent3D>();
        if (rays == null)
        {
            rays = head.AddComponent<RayPerceptionSensorComponent3D>();
        }
        rays.DetectableTags = new List<string> { "Wall", "Tail", "Food", "Hazard" };
        rays.RaysPerDirection = 6;
        rays.MaxRayDegrees = 150f;
        rays.RayLength = 14f;
        rays.SphereCastRadius = 0.25f;
        rays.ObservationStacks = 3;
        rays.RayLayerMask = agentLayer > 0 ? ~(1 << agentLayer) : ~0;

        // Intentionally NO DecisionRequester: SnakeAgent calls RequestDecision() on its own
        // grid timer so movement stays synchronised with hazard motion.

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(arena, ArenaPrefabPath);
        Object.DestroyImmediate(arena);
        return prefab;
    }

    // ------------------------------------------------------------------ scenes

    static void BuildSingleArenaScene(GameObject arenaPrefab)
    {
        UnityEngine.SceneManagement.Scene scene =
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        CreateCamera(new Vector3(0f, 19f, -12.5f), new Vector3(58f, 0f, 0f), 500f);
        CreateDirectionalLight(new Vector3(50f, -30f, 0f));

        GameObject arena = (GameObject)PrefabUtility.InstantiatePrefab(arenaPrefab);
        arena.name = "Arena";
        arena.transform.position = Vector3.zero;

        // Play the committed policy when one exists; otherwise leave Behavior Type = Default,
        // which falls back to keyboard control when no trainer is connected.
        ModelAsset model = AssetDatabase.LoadAssetAtPath<ModelAsset>(DemoModelPath);
        if (model != null)
        {
            SetBehavior(arena, BehaviorType.InferenceOnly, model);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, TestScenePath);
    }

    /// <summary>
    /// Applies BehaviorType/Model on every BehaviorParameters under one arena instance. Used on
    /// the scene instance only, so the shared Arena prefab keeps its training defaults.
    /// </summary>
    static void SetBehavior(GameObject arena, BehaviorType behaviorType, ModelAsset model)
    {
        BehaviorParameters[] behaviors = arena.GetComponentsInChildren<BehaviorParameters>(true);
        for (int i = 0; i < behaviors.Length; i++)
        {
            behaviors[i].BehaviorType = behaviorType;
            behaviors[i].Model = model;
        }
    }

    static void BuildTrainingScene(GameObject arenaPrefab)
    {
        UnityEngine.SceneManagement.Scene scene =
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Pull the camera back far enough to see the whole 4x4 grid.
        CreateCamera(new Vector3(0f, 95f, -95f), new Vector3(45f, 0f, 0f), 500f);
        CreateDirectionalLight(new Vector3(50f, -30f, 0f));

        GameObject parent = new GameObject("TrainingArenas");
        parent.transform.position = Vector3.zero;

        int columns = Mathf.CeilToInt(Mathf.Sqrt(TrainingArenaCount));
        float offset = (columns - 1) * 0.5f * TrainingArenaSpacing;

        for (int i = 0; i < TrainingArenaCount; i++)
        {
            int column = i % columns;
            int row = i / columns;

            GameObject arena = (GameObject)PrefabUtility.InstantiatePrefab(arenaPrefab);
            arena.name = "Arena_" + i.ToString("00");
            arena.transform.SetParent(parent.transform, false);
            arena.transform.position = new Vector3(
                column * TrainingArenaSpacing - offset,
                0f,
                row * TrainingArenaSpacing - offset
            );

            // Training must stay on the trainer: no model, Behavior Type = Default.
            SetBehavior(arena, BehaviorType.Default, null);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, TrainingScenePath);
    }

    static void CreateCamera(Vector3 position, Vector3 eulerAngles, float farClip)
    {
        GameObject cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";

        Camera camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.07f, 0.08f, 0.10f);
        camera.farClipPlane = farClip;
        camera.fieldOfView = 60f;

        cameraObject.transform.position = position;
        cameraObject.transform.rotation = Quaternion.Euler(eulerAngles);

        cameraObject.AddComponent<AudioListener>();
    }

    static void CreateDirectionalLight(Vector3 eulerAngles)
    {
        GameObject lightObject = new GameObject("Directional Light");
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.1f;
        light.shadows = LightShadows.Soft;

        lightObject.transform.rotation = Quaternion.Euler(eulerAngles);
    }

    static void AddScenesToBuildSettings()
    {
        List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>();
        scenes.Add(new EditorBuildSettingsScene(TestScenePath, true));
        scenes.Add(new EditorBuildSettingsScene(TrainingScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    [MenuItem("Tools/Hazard Snake/Build Training Player (Windows, headless)", false, 30)]
    public static void BuildTrainingPlayer()
    {
        string outputPath = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "SnakeTraining", "SnakeTraining.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

        // Training scene FIRST so the built player boots straight into the 16 arenas.
        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new[]
            {
                TrainingScenePath,
                TestScenePath,
            },
            locationPathName = outputPath,
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None,
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        Debug.Log("[HazardSnake] Training player build: " + summary.result +
                  " (" + summary.totalSize + " bytes) -> " + outputPath);

        if (summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
        {
            // Batch-mode callers rely on a thrown exception to fail the process.
            throw new System.InvalidOperationException(
                "Training player build failed: " + summary.result);
        }
    }
}
