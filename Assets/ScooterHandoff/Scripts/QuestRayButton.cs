using System;
using UnityEngine;

namespace ScooterHandoff
{
    /// <summary>A collider-backed 3D option that can be selected by the Quest controller ray.</summary>
    public sealed class QuestRayButton : MonoBehaviour
    {
        public Renderer buttonRenderer;
        public Color normalColor = new Color(0.12f, 0.28f, 0.30f);
        public Color highlightColor = new Color(0.08f, 0.62f, 0.55f);
        private Action selected;

        public static QuestRayButton Create(Transform parent, string label, Vector3 localPosition, Vector3 size, Action onSelected, Color normal, Color highlight)
        {
            GameObject button = GameObject.CreatePrimitive(PrimitiveType.Cube);
            button.name = "Option - " + label;
            button.transform.SetParent(parent, false);
            button.transform.localPosition = localPosition;
            button.transform.localScale = size;
            QuestRayButton choice = button.AddComponent<QuestRayButton>();
            choice.buttonRenderer = button.GetComponent<Renderer>();
            choice.normalColor = normal;
            choice.highlightColor = highlight;
            choice.selected = onSelected;
            choice.SetHighlighted(false);

            GameObject textObject = new GameObject("Option Label");
            textObject.transform.SetParent(button.transform, false);
            textObject.transform.localPosition = new Vector3(0f, 0f, 0.58f);
            textObject.transform.localScale = new Vector3(-1f / size.x, 1f / size.y, 1f / size.z);
            TextMesh text = textObject.AddComponent<TextMesh>();
            text.text = label;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.characterSize = label.Length > 15 ? 0.014f : 0.019f;
            text.fontSize = 48;
            text.color = new Color(0.98f, 1f, 1f);
            return choice;
        }

        public void SetHighlighted(bool highlighted)
        {
            if (buttonRenderer != null) buttonRenderer.material.color = highlighted ? highlightColor : normalColor;
        }

        public void Select()
        {
            if (selected != null) selected();
        }
    }
}
