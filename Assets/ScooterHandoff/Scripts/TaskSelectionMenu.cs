using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace ScooterHandoff
{
    /// <summary>Quest entry screen: choose one task before its task graph and targets are loaded.
    /// Left X toggles the choice, right A opens it. Keyboard 1/2/Return supports Editor preview.
    /// </summary>
    public sealed class TaskSelectionMenu : MonoBehaviour
    {
        private static readonly string[] SceneNames = { "folding_latch_Study", "saddle_assembly_Study" };
        private static readonly string[] TaskNames = { "Fold the handlebar", "Install the saddle" };
        private InputAction toggle;
        private InputAction choose;
        private TextMesh title;
        private TextMesh options;
        private TextMesh help;
        private QuestRayButton[] taskButtons = new QuestRayButton[2];
        private int selected;

        private void OnEnable()
        {
            toggle = new InputAction("Select task", InputActionType.Button, "<XRController>{LeftHand}/primaryButton");
            choose = new InputAction("Open task", InputActionType.Button, "<XRController>{RightHand}/primaryButton");
            toggle.Enable(); choose.Enable();
        }

        private void OnDisable()
        {
            toggle?.Dispose(); choose?.Dispose();
        }

        private void Start()
        {
            BuildPanel();
            Refresh();
        }

        private void Update()
        {
            if ((toggle != null && toggle.WasPressedThisFrame()) || KeyPressed(Key.Tab))
            { selected = 1 - selected; Refresh(); }
            if (choose != null && choose.WasPressedThisFrame()) OpenSelected();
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
            Vector3 center = camera != null ? camera.transform.position + forward * 1.75f : new Vector3(0f, 1.55f, 1.75f);

            GameObject panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = "Task Selection Panel";
            panel.transform.SetPositionAndRotation(center, facing);
            panel.transform.localScale = new Vector3(0.96f, 0.62f, 0.025f);
            Renderer panelRenderer = panel.GetComponent<Renderer>();
            Shader glassShader = Shader.Find("Unlit/Transparent");
            if (glassShader == null) glassShader = Shader.Find("Sprites/Default");
            panelRenderer.material = new Material(glassShader);
            panelRenderer.material.color = new Color(0.82f, 0.92f, 0.91f, 0.78f);
            Collider panelCollider = panel.GetComponent<Collider>();
            if (panelCollider != null) Destroy(panelCollider);

            title = MakeText("Choose a task", 0.052f, center + facing * new Vector3(0f, 0.20f, 0.022f), facing, new Color(0.03f, 0.20f, 0.19f));
            options = MakeText("", 0.055f, center + facing * new Vector3(0f, 0.02f, 0.035f), facing, Color.white);
            Transform optionRoot = new GameObject("Task Selection Options").transform;
            optionRoot.SetPositionAndRotation(center, facing);
            taskButtons[0] = QuestRayButton.Create(optionRoot, TaskNames[0], new Vector3(0f, 0.055f, 0.04f),
                new Vector3(0.70f, 0.13f, 0.035f), () => OpenTask(0), new Color(0.05f, 0.40f, 0.37f), new Color(0.02f, 0.62f, 0.54f));
            taskButtons[1] = QuestRayButton.Create(optionRoot, TaskNames[1], new Vector3(0f, -0.105f, 0.04f),
                new Vector3(0.70f, 0.13f, 0.035f), () => OpenTask(1), new Color(0.66f, 0.36f, 0.08f), new Color(0.83f, 0.49f, 0.08f));
            help = MakeText("Point with the right controller and pull the trigger", 0.021f, center + facing * new Vector3(0f, -0.235f, 0.022f), facing, new Color(0.10f, 0.22f, 0.22f));
        }

        private TextMesh MakeText(string value, float size, Vector3 position, Quaternion rotation, Color color)
        {
            GameObject go = new GameObject("Task Menu Text");
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = new Vector3(-1f, 1f, 1f);
            TextMesh mesh = go.AddComponent<TextMesh>();
            mesh.text = value; mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center;
            mesh.characterSize = size; mesh.fontSize = 48; mesh.color = color;
            return mesh;
        }

        private void Refresh()
        {
            if (options == null) return;
            string first = (selected == 0 ? ">  " : "   ") + TaskNames[0];
            string second = (selected == 1 ? ">  " : "   ") + TaskNames[1];
            options.text = "";
            options.gameObject.SetActive(false);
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
            selected = index;
            SceneManager.LoadScene(SceneNames[selected]);
        }
    }
}
