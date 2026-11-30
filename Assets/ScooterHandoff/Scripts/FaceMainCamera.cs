using UnityEngine;

namespace ScooterHandoff
{
    [ExecuteAlways]
    public class FaceMainCamera : MonoBehaviour
    {
        public Camera targetCamera;

        private void LateUpdate()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            if (targetCamera == null) return;

            Vector3 towardCamera = targetCamera.transform.position - transform.position;
            towardCamera.y = 0f;
            if (towardCamera.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(-towardCamera.normalized, Vector3.up);
        }
    }
}
