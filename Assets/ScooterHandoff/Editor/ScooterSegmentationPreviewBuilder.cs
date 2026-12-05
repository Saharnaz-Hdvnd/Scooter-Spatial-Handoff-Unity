#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ScooterHandoff;

public static class ScooterSegmentationPreviewBuilder
{
    private const string ModelPath = "Assets/ScooterHandoff/Models/Segmented/Scooter_Segmented.obj";
    private const string LabelsPath = "Assets/ScooterHandoff/Models/Segmented/Scooter_PartLabels.json";
    private const string ScenePath = "Assets/Scenes/scooter_segmented_preview.unity";
    private const string SegmentationMaterialsPath = "Assets/ScooterHandoff/Materials/SegmentationPreview";

    [MenuItem("Scooter Handoff/Open Segmented Scooter Preview")]
    public static void CreatePreviewScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        AssetDatabase.Refresh();
        var imported = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (imported == null)
        {
            Debug.LogError("Segmented scooter model not found at " + ModelPath);
            return;
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Floor — scooter rests at y=0";
        ground.transform.position = new Vector3(0f, -0.012f, 0f);
        ground.transform.localScale = new Vector3(0.5f, 1f, 0.5f);
        var floorMaterial = new Material(Shader.Find("Standard"));
        floorMaterial.color = new Color(0.74f, 0.77f, 0.80f);
        floorMaterial.name = "Preview Floor";
        ground.GetComponent<Renderer>().sharedMaterial = floorMaterial;

        var scooter = (GameObject)PrefabUtility.InstantiatePrefab(imported, scene);
        scooter.name = "Scooter — segmented scan";
        scooter.transform.position = Vector3.zero;
        scooter.transform.rotation = Quaternion.identity;
        scooter.transform.localScale = Vector3.one;
        ApplySegmentMaterials(scooter);
        var renderers = scooter.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            scooter.transform.position += Vector3.down * bounds.min.y;
            bounds.center += Vector3.down * bounds.min.y;
        }

        var cameraObject = new GameObject("Preview Camera");
        cameraObject.tag = "MainCamera";
        var camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.Skybox;
        camera.fieldOfView = 42f;
        camera.nearClipPlane = 0.02f;
        camera.farClipPlane = 100f;
        cameraObject.transform.position = new Vector3(1.65f, 1.35f, 2.2f);
        cameraObject.transform.LookAt(new Vector3(0f, 0.5f, 0f));

        var labelsRoot = new GameObject("Part Labels");
        labelsRoot.transform.SetParent(scooter.transform, false);
        CreateLabels(labelsRoot.transform, scooter.transform, camera);

        var lightObject = new GameObject("Key Light");
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.2f;
        lightObject.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
        RenderSettings.ambientLight = new Color(0.55f, 0.57f, 0.60f);

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = scooter;
        Debug.Log("Created segmented scooter preview with its lowest point on the floor at y=0: " + ScenePath);
    }

    public static GameObject CreateSegmentedScooter(Transform parent, Vector3 localPosition,
        Quaternion localRotation, Camera labelCamera)
    {
        var imported = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (imported == null)
        {
            Debug.LogError("Segmented scooter model not found at " + ModelPath);
            return null;
        }

        var scooter = (GameObject)PrefabUtility.InstantiatePrefab(imported);
        scooter.name = "Scooter — segmented scan";
        scooter.transform.SetParent(parent, false);
        scooter.transform.localPosition = localPosition;
        scooter.transform.localRotation = localRotation;
        scooter.transform.localScale = Vector3.one;
        ApplySegmentMaterials(scooter);

        var labelsRoot = new GameObject("Part Labels");
        labelsRoot.transform.SetParent(scooter.transform, false);
        CreateLabels(labelsRoot.transform, scooter.transform, labelCamera);
        return scooter;
    }

    [Serializable]
    private class LabelFile { public LabelEntry[] labels; }
    [Serializable]
    private class LabelEntry { public string id; public string label; public string color; public float[] position; }

    private static void ApplySegmentMaterials(GameObject scooter)
    {
        var colors = new System.Collections.Generic.Dictionary<string, Color>
        {
            { "Handlebar", new Color(0.92f, 0.12f, 0.18f) },
            { "FoldingLatch", new Color(0.08f, 0.34f, 0.95f) },
            { "LatchPin", new Color(1f, 0.62f, 0.04f) },
            { "Saddle", new Color(0.02f, 0.72f, 0.28f) },
            { "SeatpostClamp", new Color(0.60f, 0.20f, 0.95f) }
        };
        if (!AssetDatabase.IsValidFolder(SegmentationMaterialsPath))
            AssetDatabase.CreateFolder("Assets/ScooterHandoff/Materials", "SegmentationPreview");

        var materials = new System.Collections.Generic.Dictionary<string, Material>();
        foreach (var item in colors)
        {
            string assetPath = SegmentationMaterialsPath + "/" + item.Key + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Unlit/Color");
                if (shader == null) shader = Shader.Find("Standard");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, assetPath);
            }
            material.color = item.Value;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", item.Value);
            if (material.HasProperty("_Color")) material.SetColor("_Color", item.Value);
            materials[item.Key] = material;
        }

        int mappedSlots = 0;
        var orderedSlots = new[] { "ScooterBase", "Handlebar", "FoldingLatch", "LatchPin", "Saddle", "SeatpostClamp" };
        foreach (var renderer in scooter.GetComponentsInChildren<Renderer>())
        {
            var slots = renderer.sharedMaterials;
            int rendererMapped = 0;
            bool changed = false;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null) continue;
                string importedName = slots[i].name.Replace(" (Instance)", "");
                foreach (var item in materials)
                {
                    if (importedName.IndexOf(item.Key, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    slots[i] = item.Value;
                    mappedSlots++;
                    rendererMapped++;
                    changed = true;
                    break;
                }
            }
            var meshFilter = renderer.GetComponent<MeshFilter>();
            var mesh = meshFilter != null ? meshFilter.sharedMesh : null;
            if (mesh != null && mesh.subMeshCount == orderedSlots.Length &&
                (slots.Length != orderedSlots.Length || rendererMapped < orderedSlots.Length - 1))
            {
                var ordered = new Material[orderedSlots.Length];
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null && slots[i].name.IndexOf("ScooterBase", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        ordered[0] = slots[i];
                        break;
                    }
                }
                if (ordered[0] == null && slots.Length > 0) ordered[0] = slots[0];
                for (int i = 1; i < ordered.Length; i++) ordered[i] = materials[orderedSlots[i]];
                renderer.sharedMaterials = ordered;
                mappedSlots += ordered.Length - 1;
                changed = false;
            }
            if (changed) renderer.sharedMaterials = slots;
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Applied segmentation colors to " + mappedSlots + " imported OBJ material slots.");
    }

    private static void CreateLabels(Transform parent, Transform scooter, Camera previewCamera)
    {
        var file = AssetDatabase.LoadAssetAtPath<TextAsset>(LabelsPath);
        if (file == null) { Debug.LogWarning("Part label positions not found: " + LabelsPath); return; }
        var parsed = JsonUtility.FromJson<LabelFile>(file.text);
        if (parsed == null || parsed.labels == null) return;
        var offsets = new System.Collections.Generic.Dictionary<string, Vector2>
        {
            { "handlebar", new Vector2(0.00f, 0.08f) },
            { "saddle", new Vector2(0.08f, 0.04f) },
            { "seatpost-clamp", new Vector2(-0.07f, 0.04f) },
            { "latch", new Vector2(0.00f, 0.06f) },
            { "pin", new Vector2(0.06f, -0.05f) }
        };
        foreach (var entry in parsed.labels)
        {
            if (entry == null || entry.position == null || entry.position.Length < 3) continue;
            var color = ColorUtility.TryParseHtmlString(entry.color, out var parsedColor) ? parsedColor : Color.white;
            var labelObject = new GameObject(entry.label + " Anchor");
            labelObject.transform.SetParent(parent, false);
            var p = new Vector3(entry.position[0], entry.position[1], entry.position[2]);
            labelObject.transform.localPosition = p;
            Vector3 towardCamera = previewCamera.transform.position - labelObject.transform.position;
            towardCamera.y = 0f;
            if (towardCamera.sqrMagnitude > 0.0001f)
                labelObject.transform.rotation = Quaternion.LookRotation(-towardCamera.normalized, Vector3.up);
            labelObject.AddComponent<FaceMainCamera>().targetCamera = previewCamera;

            Vector2 offset = offsets.ContainsKey(entry.id) ? offsets[entry.id] : new Vector2(0f, 0.12f);
            Vector3 localOffset = new Vector3(offset.x, offset.y, 0f);
            var card = new GameObject(entry.label + " Tag");
            card.transform.SetParent(labelObject.transform, false);
            card.transform.localPosition = localOffset;

            var backing = GameObject.CreatePrimitive(PrimitiveType.Quad);
            backing.name = "Label Background";
            backing.transform.SetParent(card.transform, false);
            backing.transform.localPosition = new Vector3(0f, 0f, -0.003f);
            backing.transform.localScale = new Vector3(Mathf.Max(0.10f, entry.label.Length * 0.0062f + 0.025f), 0.027f, 1f);
            var backingRenderer = backing.GetComponent<Renderer>();
            var tagShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (tagShader == null) tagShader = Shader.Find("Unlit/Color");
            if (tagShader == null) tagShader = Shader.Find("Standard");
            var tagMaterial = new Material(tagShader);
            tagMaterial.color = color;
            if (tagMaterial.HasProperty("_BaseColor")) tagMaterial.SetColor("_BaseColor", color);
            backingRenderer.sharedMaterial = tagMaterial;
            var collider = backing.GetComponent<Collider>();

            var anchorMarker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            anchorMarker.name = entry.label + " 3D Anchor";
            anchorMarker.transform.SetParent(labelObject.transform, false);
            anchorMarker.transform.localPosition = new Vector3(0f, 0f, -0.006f);
            anchorMarker.transform.localScale = Vector3.one * 0.012f;
            anchorMarker.GetComponent<Renderer>().sharedMaterial = tagMaterial;
            var markerCollider = anchorMarker.GetComponent<Collider>();
            if (markerCollider != null) UnityEngine.Object.DestroyImmediate(markerCollider);

            var textObject = new GameObject("Label Text");
            textObject.transform.SetParent(card.transform, false);
            textObject.transform.localPosition = new Vector3(0f, -0.001f, 0f);
            var text = textObject.AddComponent<TextMesh>();
            text.text = entry.label;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 56;
            text.characterSize = 0.010f;
            text.color = Color.white;
            textObject.transform.localScale = Vector3.one;
            var textMeshFilter = textObject.GetComponent<MeshFilter>();
            float measuredTextWidth = textMeshFilter != null && textMeshFilter.sharedMesh != null
                ? textMeshFilter.sharedMesh.bounds.size.x
                : 0f;
            float labelWidth = Mathf.Max(measuredTextWidth, entry.label.Length * 0.018f) + 0.025f;
            float labelHeight = 0.045f;
            if (textMeshFilter != null && textMeshFilter.sharedMesh != null)
                labelHeight = Mathf.Max(labelHeight, textMeshFilter.sharedMesh.bounds.size.y + 0.012f);
            backing.transform.localScale = new Vector3(labelWidth, labelHeight, 1f);
            var placement = labelObject.AddComponent<QuestDraggablePlacement>();
            placement.grabCollider = collider;

            var leaderObject = new GameObject("Leader Line");
            leaderObject.transform.SetParent(labelObject.transform, false);
            var leader = leaderObject.AddComponent<LineRenderer>();
            leader.useWorldSpace = false;
            leader.positionCount = 2;
            leader.SetPosition(0, new Vector3(0f, 0f, -0.006f));
            leader.SetPosition(1, localOffset);
            leader.startWidth = 0.003f;
            leader.endWidth = 0.002f;
            leader.material = tagMaterial;
            leader.startColor = color;
            leader.endColor = color;
        }
    }
}
#endif
