using System;
using Meta.XR;
using UnityEngine;

namespace ScooterHandoff
{
    /// <summary>
    /// Converts an image-space segmentation mask plus registered metric depth into a world-space
    /// surface mesh. Feed only the current task/step mask. This does not infer hidden surfaces or
    /// perform SAM inference; it creates real 3D geometry from observed depth samples.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class DepthProjectedMaskMesh : MonoBehaviour
    {
        [Min(0.001f)] public float maxNeighborDepthGapMeters = 0.035f;
        [Range(1, 12)] public int pixelStride = 8;
        public bool flipMaskY;

        private Mesh mesh;
        private MeshFilter meshFilter;

        private void Awake()
        {
            meshFilter = GetComponent<MeshFilter>();
            mesh = new Mesh { name = "Depth-projected active target mask" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            meshFilter.sharedMesh = mesh;
        }

        /// <param name="mask">One byte per image pixel; nonzero means included in the active mask.</param>
        /// <param name="depthMeters">Registered camera depth in meters, one value per image pixel; zero/NaN/Infinity are invalid.</param>
        /// <param name="cameraToWorld">Pose for the same camera that produced the image and depth.</param>
        public void UpdateSurface(byte[] mask, float[] depthMeters, int width, int height,
            float fx, float fy, float cx, float cy, Matrix4x4 cameraToWorld)
        {
            if (mask == null || depthMeters == null || width < 2 || height < 2 ||
                mask.Length != width * height || depthMeters.Length != width * height ||
                fx <= 0f || fy <= 0f)
            {
                ClearSurface();
                return;
            }

            int step = Mathf.Clamp(pixelStride, 1, 8);
            int gridWidth = (width + step - 1) / step;
            int gridHeight = (height + step - 1) / step;
            int[] vertexAt = new int[gridWidth * gridHeight];
            Array.Fill(vertexAt, -1);
            var vertices = new System.Collections.Generic.List<Vector3>();
            var vertexDepths = new System.Collections.Generic.List<float>();
            var uvs = new System.Collections.Generic.List<Vector2>();

            for (int gy = 0; gy < gridHeight; gy++)
            {
                int y = Mathf.Min(gy * step, height - 1);
                int sourceY = flipMaskY ? height - 1 - y : y;
                for (int gx = 0; gx < gridWidth; gx++)
                {
                    int x = Mathf.Min(gx * step, width - 1);
                    int pixel = sourceY * width + x;
                    float z = depthMeters[pixel];
                    if (mask[pixel] == 0 || z <= 0f || float.IsNaN(z) || float.IsInfinity(z)) continue;

                    // Pinhole-camera back projection, then transform into the headset's world frame.
                    Vector3 cameraPoint = new Vector3((x - cx) * z / fx, -(y - cy) * z / fy, z);
                    int index = vertices.Count;
                    vertices.Add(transform.InverseTransformPoint(cameraToWorld.MultiplyPoint3x4(cameraPoint)));
                    vertexDepths.Add(z);
                    uvs.Add(new Vector2((float)x / (width - 1), (float)y / (height - 1)));
                    vertexAt[gy * gridWidth + gx] = index;
                }
            }

            var triangles = new System.Collections.Generic.List<int>();
            for (int gy = 0; gy < gridHeight - 1; gy++)
            for (int gx = 0; gx < gridWidth - 1; gx++)
            {
                int a = gy * gridWidth + gx;
                int b = a + 1;
                int c = a + gridWidth;
                int d = c + 1;
                AddTriangleIfContinuous(a, b, d, vertexAt, vertexDepths, triangles);
                AddTriangleIfContinuous(a, d, c, vertexAt, vertexDepths, triangles);
            }

            mesh.Clear();
            if (vertices.Count == 0 || triangles.Count == 0) return;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        /// <summary>
        /// Reconstructs the visible mask surface by sampling Quest camera rays against MRUK's
        /// live environment depth. This is a sampled visible surface, not hidden/back-side geometry.
        /// </summary>
        public bool UpdateSurfaceFromEnvironmentRaycasts(byte[] mask, int width, int height,
            PassthroughCameraAccess cameraAccess, EnvironmentRaycastManager raycastManager,
            Pose cameraPose)
        {
            if (mask == null || width < 2 || height < 2 || mask.Length != width * height ||
                cameraAccess == null || raycastManager == null || !EnvironmentRaycastManager.IsSupported)
            {
                ClearSurface();
                return false;
            }

            int step = Mathf.Clamp(pixelStride, 1, 8);
            int gridWidth = (width + step - 1) / step;
            int gridHeight = (height + step - 1) / step;
            int[] vertexAt = new int[gridWidth * gridHeight];
            Array.Fill(vertexAt, -1);
            var vertices = new System.Collections.Generic.List<Vector3>();
            var vertexDepths = new System.Collections.Generic.List<float>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            int hitCount = 0;

            for (int gy = 0; gy < gridHeight; gy++)
            for (int gx = 0; gx < gridWidth; gx++)
            {
                int x = Mathf.Min(gx * step, width - 1);
                int y = Mathf.Min(gy * step, height - 1);
                int sourceY = flipMaskY ? height - 1 - y : y;
                if (mask[sourceY * width + x] == 0) continue;

                // PCA viewport coordinates have a bottom-left origin; image rows use top-left.
                Vector2 viewport = new Vector2((x + 0.5f) / width, 1f - (y + 0.5f) / height);
                Ray ray = cameraAccess.ViewportPointToRay(viewport, cameraPose);
                if (!raycastManager.Raycast(ray, out EnvironmentRaycastHit hit)) continue;

                float distance = Vector3.Distance(cameraPose.position, hit.point);
                if (distance <= 0f) continue;
                int vertexIndex = vertices.Count;
                vertices.Add(transform.InverseTransformPoint(hit.point));
                vertexDepths.Add(distance);
                uvs.Add(new Vector2((float)x / (width - 1), (float)y / (height - 1)));
                vertexAt[gy * gridWidth + gx] = vertexIndex;
                hitCount++;
            }

            var triangles = new System.Collections.Generic.List<int>();
            for (int gy = 0; gy < gridHeight - 1; gy++)
            for (int gx = 0; gx < gridWidth - 1; gx++)
            {
                int a = gy * gridWidth + gx;
                int b = a + 1;
                int c = a + gridWidth;
                int d = c + 1;
                AddTriangleIfContinuous(a, b, d, vertexAt, vertexDepths, triangles);
                AddTriangleIfContinuous(a, d, c, vertexAt, vertexDepths, triangles);
            }

            mesh.Clear();
            if (vertices.Count == 0 || triangles.Count == 0) return false;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return hitCount > 0;
        }

        public void ClearSurface()
        {
            if (mesh != null) mesh.Clear();
        }

        private void AddTriangleIfContinuous(int ia, int ib, int ic, int[] map,
            System.Collections.Generic.List<float> vertexDepths, System.Collections.Generic.List<int> triangles)
        {
            int a = map[ia], b = map[ib], c = map[ic];
            if (a < 0 || b < 0 || c < 0) return;
            float gap = maxNeighborDepthGapMeters;
            if (Mathf.Abs(vertexDepths[a] - vertexDepths[b]) > gap ||
                Mathf.Abs(vertexDepths[b] - vertexDepths[c]) > gap ||
                Mathf.Abs(vertexDepths[c] - vertexDepths[a]) > gap) return;
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
        }
    }
}
