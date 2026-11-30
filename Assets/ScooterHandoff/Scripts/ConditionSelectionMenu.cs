using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace ScooterHandoff
{
    public sealed class ConditionSelectionMenu : MonoBehaviour
    {
        private QuestRayButton[] buttons = new QuestRayButton[2];
        private int selected;

        private void Start()
        {
            BuildPanel();
            Refresh();
        }

        private void Update()
        {
            if (Keyboard.current == null) return;
            if (Keyboard.current.digit1Key.wasPressedThisFrame) { selected = 0; Refresh(); }
            if (Keyboard.current.digit2Key.wasPressedThisFrame) { selected = 1; Refresh(); }
            if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame)
                OpenCondition(selected);
        }

        private void BuildPanel()
        {
            Camera camera = Camera.main;
            Vector3 forward = camera != null
                ? Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized
                : Vector3.forward;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            Quaternion facing = Quaternion.LookRotation(-forward, Vector3.up);
            Vector3 eye = camera != null ? camera.transform.position : new Vector3(0f, 1.6f, 0f);
            if (eye.y < 0.8f || eye.y > 2.5f) eye.y = 1.6f;
            Vector3 center = eye + forward * 0.85f;

            GameObject panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = "Condition Selection Panel";
            panel.transform.SetPositionAndRotation(center, facing);
            panel.transform.localScale = new Vector3(1.02f, 0.78f, 0.025f);
            Renderer panelRenderer = panel.GetComponent<Renderer>();
            Shader glassShader = Shader.Find("Unlit/Transparent");
            if (glassShader == null) glassShader = Shader.Find("Sprites/Default");
            panelRenderer.material = new Material(glassShader);
            panelRenderer.material.color = new Color(0.82f, 0.92f, 0.91f, 0.34f);
            Collider panelCollider = panel.GetComponent<Collider>();
            if (panelCollider != null) Destroy(panelCollider);

            Transform options = new GameObject("Condition Options").transform;
            options.SetPositionAndRotation(center, facing);
            CreateHeading(options);
            Color normal = new Color(0.05f, 0.40f, 0.37f);
            Color highlight = new Color(0.02f, 0.62f, 0.54f);
            buttons[0] = QuestRayButton.Create(options, "Handoffs Under User Control",
                new Vector3(0f, 0.07f, 0.04f), new Vector3(0.88f, 0.15f, 0.035f),
                () => OpenCondition(0), normal, highlight);
            buttons[1] = QuestRayButton.Create(options, "Handoffs Under Computer Control",
                new Vector3(0f, -0.13f, 0.04f), new Vector3(0.88f, 0.15f, 0.035f),
                () => OpenCondition(1), new Color(0.23f, 0.35f, 0.67f), new Color(0.28f, 0.48f, 0.82f));
        }

        private static void CreateHeading(Transform parent)
        {
            GameObject headingObject = new GameObject("Condition Heading");
            headingObject.transform.SetParent(parent, false);
            headingObject.transform.localPosition = new Vector3(0f, 0.27f, 0.045f);
            headingObject.transform.localScale = new Vector3(-1f, 1f, 1f);
            TextMesh heading = headingObject.AddComponent<TextMesh>();
            heading.text = "Choose a handoff condition";
            heading.anchor = TextAnchor.MiddleCenter;
            heading.alignment = TextAlignment.Center;
            heading.characterSize = 0.018f;
            heading.fontSize = 48;
            heading.color = new Color(0.04f, 0.16f, 0.17f);
        }

        private void Refresh()
        {
            if (buttons[0] != null) buttons[0].SetHighlighted(selected == 0);
            if (buttons[1] != null) buttons[1].SetHighlighted(selected == 1);
        }

        private static void OpenCondition(int index)
        {
            StudySessionState.SelectCondition(index == 0
                ? StudyCondition.UserControlled
                : StudyCondition.ComputerControlled);
            SceneManager.LoadScene("task_selection");
        }
    }
}
