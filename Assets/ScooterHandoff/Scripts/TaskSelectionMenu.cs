using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

namespace ScooterHandoff
{
    /// <summary>Quest entry screen: choose one task before its task graph and targets are loaded.
    /// Point at a task card and pull the right trigger. Keyboard 1/2/Return supports Editor preview.
    /// </summary>
    public sealed class TaskSelectionMenu : MonoBehaviour
    {
        private static readonly string[] SceneNames = { "folding_latch_Study", "saddle_assembly_Study" };
        private static readonly string[] TaskNames = { "Fold the handlebar", "Install the saddle" };
        private QuestRayButton[] taskButtons = new QuestRayButton[2];
        private int selected;

        private void Start()
        {
            BuildPanel();
            Refresh();
        }

        private void Update()
        {
            if (KeyPressed(Key.Digit1)) { selected = 0; Refresh(); }
            if (KeyPressed(Key.Digit2)) { selected = 1; Refresh(); }
            if (KeyPressed(Key.Enter) || KeyPressed(Key.NumpadEnter)) OpenSelected();
        }

        private void BuildPanel()
        {
            Camera camera = Camera.main;
            Vector3 forward = camera != null ? Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized : Vector3.forward;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            Quaternion facing = Quaternion.LookRotation(-forward, Vector3.up);
            // Keep the task cards within comfortable hand reach. The previous 1.75 m
            // placement made direct pinch selection physically impossible for many users.
            Vector3 eyePosition = camera != null ? camera.transform.position : new Vector3(0f, 1.6f, 0f);
            if (eyePosition.y < 0.8f || eyePosition.y > 2.5f) eyePosition.y = 1.6f;
            Vector3 center = eyePosition + forward * 0.85f;

            GameObject panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = "Task Selection Panel";
            panel.transform.SetPositionAndRotation(center, facing);
            panel.transform.localScale = new Vector3(0.96f, 0.62f, 0.025f);
            Renderer panelRenderer = panel.GetComponent<Renderer>();
            Shader glassShader = Shader.Find("Unlit/Transparent");
            if (glassShader == null) glassShader = Shader.Find("Sprites/Default");
            panelRenderer.material = new Material(glassShader);
            // Preserve passthrough hand visibility when the hand overlaps the panel.
            panelRenderer.material.color = new Color(0.82f, 0.92f, 0.91f, 0.34f);
            Collider panelCollider = panel.GetComponent<Collider>();
            if (panelCollider != null) Destroy(panelCollider);

            Transform optionRoot = new GameObject("Task Selection Options").transform;
            optionRoot.SetPositionAndRotation(center, facing);
            CreateHeading(optionRoot);
            taskButtons[0] = QuestRayButton.Create(optionRoot, TaskNames[0], new Vector3(0f, 0.055f, 0.04f),
                new Vector3(0.70f, 0.13f, 0.035f), () => OpenTask(0), new Color(0.05f, 0.40f, 0.37f), new Color(0.02f, 0.62f, 0.54f));
            taskButtons[1] = QuestRayButton.Create(optionRoot, TaskNames[1], new Vector3(0f, -0.105f, 0.04f),
                new Vector3(0.70f, 0.13f, 0.035f), () => OpenTask(1), new Color(0.66f, 0.36f, 0.08f), new Color(0.83f, 0.49f, 0.08f));
        }

        private static void CreateHeading(Transform parent)
        {
            GameObject headingObject = new GameObject("Task Heading");
            headingObject.transform.SetParent(parent, false);
            headingObject.transform.localPosition = new Vector3(0f, 0.23f, 0.045f);
            headingObject.transform.localScale = new Vector3(-1f, 1f, 1f);
            TextMesh heading = headingObject.AddComponent<TextMesh>();
            heading.text = "Choose a task";
            heading.anchor = TextAnchor.MiddleCenter;
            heading.alignment = TextAlignment.Center;
            heading.characterSize = 0.018f;
            heading.fontSize = 48;
            heading.color = new Color(0.04f, 0.16f, 0.17f);
        }

        private void Refresh()
        {
            if (taskButtons[0] != null) taskButtons[0].SetHighlighted(selected == 0);
            if (taskButtons[1] != null) taskButtons[1].SetHighlighted(selected == 1);
        }

        private static bool KeyPressed(Key key)
        {
            return Keyboard.current != null && Keyboard.current[key].wasPressedThisFrame;
        }

        private void OpenSelected() { OpenTask(selected); }

        private void OpenTask(int index)
        {
            if (index < 0 || index >= SceneNames.Length) return;
            selected = index;
            string scenePath = "Assets/Scenes/" + SceneNames[selected] + ".unity";
            int buildIndex = SceneUtility.GetBuildIndexByScenePath(scenePath);
            if (buildIndex < 0 || !Application.CanStreamedLevelBeLoaded(buildIndex))
            {
                Debug.LogError("Task scene is not included in the Quest build: " + scenePath);
                return;
            }
            Debug.Log("Loading Quest task scene " + scenePath + " (build index " + buildIndex + ").");
            StartCoroutine(LoadTaskScene(buildIndex));
        }

        private IEnumerator LoadTaskScene(int buildIndex)
        {
            AsyncOperation load = SceneManager.LoadSceneAsync(buildIndex, LoadSceneMode.Single);
            if (load == null)
            {
                Debug.LogError("Unity did not create a load operation for task build index " + buildIndex + ".");
                yield break;
            }
            while (!load.isDone) yield return null;
        }
    }
}
