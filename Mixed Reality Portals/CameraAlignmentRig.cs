using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MixedRealityPortals
{
    internal sealed class CameraAlignmentRig : System.IDisposable
    {
        private const float CameraAlignmentLineThickness = 0.0075f;
        private const float CameraAlignmentAlpha = 0.5f;
        private readonly float CameraAlignmentMarkerDiameter = Config.Instance.CameraAlignmentMarkerDiameterFeet;
        private float CameraAlignmentLineEndInset => CameraAlignmentMarkerDiameter * 2f;

        private GameObject _root;
        private Material _template;
        private readonly List<Material> _materials = new List<Material>();

        internal static bool IsEnabled =>
            Config.Instance.EnableCameraAlignmentGrid1 ||
            Config.Instance.EnableCameraAlignmentGrid2 ||
            Config.Instance.EnableCameraAlignmentVerticalMarkerSet1 ||
            Config.Instance.EnableCameraAlignmentVerticalMarkerSet2 ||
            Config.Instance.EnableCameraAlignmentVerticalMarkerSet3;

        internal void Clear()
        {
            if (_root != null)
            {
                Object.Destroy(_root);
                _root = null;
                Plugin.LogDebug("[CameraAlignmentTool] Cleared calibration tool");
            }

            // The scene may already have unloaded the root. Release our material copies either way.
            foreach (var material in _materials)
                if (material != null) Object.Destroy(material);
            _materials.Clear();
        }

        public void Dispose()
        {
            Clear();
            if (_template != null)
            {
                Object.Destroy(_template);
                _template = null;
            }
        }

        private float GetCameraAlignmentGridUnitSizeMeters()
        {
            return Mathf.Max(0.01f, Config.Instance.CameraAlignmentGridUnitSizeFeet * 0.3048f);
        }

        private Vector3 GetCameraAlignmentGrid1OriginMeters()
        {
            return Config.Instance.CameraAlignmentGrid1OriginFeet.ToMetersFromFeet();
        }

        private Vector3 GetCameraAlignmentGrid2OriginMeters()
        {
            return Config.Instance.CameraAlignmentGrid2OriginFeet.ToMetersFromFeet();
        }

        internal void Create(Transform parent)
        {
            _root = new GameObject("MixedRealityPortals_CameraAlignmentGrids");
            _root.transform.SetParent(parent, false);
            _root.transform.localPosition = Vector3.zero;
            _root.transform.localRotation = Quaternion.identity;
            _root.transform.localScale = Vector3.one;

            Plugin.LogDebug($"[CameraAlignmentGrid] Creating under parent={parent.name} scene={parent.gameObject.scene.name}");

            if (Config.Instance.EnableCameraAlignmentGrid1)
            {
                CreateAlignmentGrid(
                    _root.transform,
                    "Grid1",
                    GetCameraAlignmentGrid1OriginMeters(),
                    Color.white);
            }

            if (Config.Instance.EnableCameraAlignmentGrid2)
            {
                CreateAlignmentGrid(
                    _root.transform,
                    "Grid2",
                    GetCameraAlignmentGrid2OriginMeters(),
                    Color.yellow);
            }

            if (Config.Instance.EnableCameraAlignmentVerticalMarkerSet1)
            {
                CreateVerticalMarkerSet(
                    _root.transform,
                    "VerticalMarkers1",
                    Config.Instance.CameraAlignmentVerticalMarkerSet1OriginFeet.ToMetersFromFeet(),
                    Color.white);
            }

            if (Config.Instance.EnableCameraAlignmentVerticalMarkerSet2)
            {
                CreateVerticalMarkerSet(
                    _root.transform,
                    "VerticalMarkers2",
                    Config.Instance.CameraAlignmentVerticalMarkerSet2OriginFeet.ToMetersFromFeet(),
                    Color.yellow);
            }

            if (Config.Instance.EnableCameraAlignmentVerticalMarkerSet3)
            {
                CreateVerticalMarkerSet(
                    _root.transform,
                    "VerticalMarkers3",
                    Config.Instance.CameraAlignmentVerticalMarkerSet3OriginFeet.ToMetersFromFeet(),
                    Color.magenta);
            }

            if (!HasGridAtOrigin())
            {
                CreateOriginFloorReference(_root.transform);
            }
        }

        /// <summary>
        /// Creates a 3x3 grid of lines and markers with the specified local origin.
        /// </summary>
        private void CreateAlignmentGrid(Transform parent, string gridName, Vector3 localOrigin, Color color)
        {
            GameObject gridRoot = new GameObject(gridName);
            gridRoot.transform.SetParent(parent, false);
            gridRoot.transform.localPosition = localOrigin;
            gridRoot.transform.localRotation = Quaternion.identity;
            gridRoot.transform.localScale = Vector3.one;

            float step = GetCameraAlignmentGridUnitSizeMeters();

            float xLeft = -step;
            float xMid = 0f;
            float xRight = step;

            float y0 = 0f;
            float y1 = step;
            float y2 = step * 2f;

            Plugin.LogDebug($"[CameraAlignmentGrids] Create {gridName} origin={localOrigin} step={step:F3}m lines={Config.Instance.CameraAlignmentGridDisplayLines}");

            if (Config.Instance.CameraAlignmentGridDisplayLines)
            {
                // Vertical segments at xLeft
                CreateLine(gridRoot.transform,
                    new Vector3(xLeft, y0 + CameraAlignmentLineEndInset, 0f),
                    new Vector3(xLeft, y1 - CameraAlignmentLineEndInset, 0f),
                    color, "V_Left_Bottom");

                CreateLine(gridRoot.transform,
                    new Vector3(xLeft, y1 + CameraAlignmentLineEndInset, 0f),
                    new Vector3(xLeft, y2 - CameraAlignmentLineEndInset, 0f),
                    color, "V_Left_Top");

                // Vertical segments at xMid
                CreateLine(gridRoot.transform,
                    new Vector3(xMid, y0 + CameraAlignmentLineEndInset, 0f),
                    new Vector3(xMid, y1 - CameraAlignmentLineEndInset, 0f),
                    color, "V_Mid_Bottom");

                CreateLine(gridRoot.transform,
                    new Vector3(xMid, y1 + CameraAlignmentLineEndInset, 0f),
                    new Vector3(xMid, y2 - CameraAlignmentLineEndInset, 0f),
                    color, "V_Mid_Top");

                // Vertical segments at xRight
                CreateLine(gridRoot.transform,
                    new Vector3(xRight, y0 + CameraAlignmentLineEndInset, 0f),
                    new Vector3(xRight, y1 - CameraAlignmentLineEndInset, 0f),
                    color, "V_Right_Bottom");

                CreateLine(gridRoot.transform,
                    new Vector3(xRight, y1 + CameraAlignmentLineEndInset, 0f),
                    new Vector3(xRight, y2 - CameraAlignmentLineEndInset, 0f),
                    color, "V_Right_Top");

                // Horizontal segments at y0
                CreateLine(gridRoot.transform,
                    new Vector3(xLeft + CameraAlignmentLineEndInset, y0, 0f),
                    new Vector3(xMid - CameraAlignmentLineEndInset, y0, 0f),
                    color, "H_Bottom_Left");

                CreateLine(gridRoot.transform,
                    new Vector3(xMid + CameraAlignmentLineEndInset, y0, 0f),
                    new Vector3(xRight - CameraAlignmentLineEndInset, y0, 0f),
                    color, "H_Bottom_Right");

                // Horizontal segments at y1
                CreateLine(gridRoot.transform,
                    new Vector3(xLeft + CameraAlignmentLineEndInset, y1, 0f),
                    new Vector3(xMid - CameraAlignmentLineEndInset, y1, 0f),
                    color, "H_Mid_Left");

                CreateLine(gridRoot.transform,
                    new Vector3(xMid + CameraAlignmentLineEndInset, y1, 0f),
                    new Vector3(xRight - CameraAlignmentLineEndInset, y1, 0f),
                    color, "H_Mid_Right");

                // Horizontal segments at y2
                CreateLine(gridRoot.transform,
                    new Vector3(xLeft + CameraAlignmentLineEndInset, y2, 0f),
                    new Vector3(xMid - CameraAlignmentLineEndInset, y2, 0f),
                    color, "H_Top_Left");

                CreateLine(gridRoot.transform,
                    new Vector3(xMid + CameraAlignmentLineEndInset, y2, 0f),
                    new Vector3(xRight - CameraAlignmentLineEndInset, y2, 0f),
                    color, "H_Top_Right");
            }

            // Always show markers if lines mode is on, and also when markers-only mode is selected
            float[] xs = { xLeft, xMid, xRight };
            float[] ys = { y0, y1, y2 };

            foreach (float x in xs)
            {
                foreach (float y in ys)
                {
                    CreateAlignmentMarker(gridRoot.transform, new Vector3(x, y, 0f), color, $"Marker_{x:F2}_{y:F2}");
                }
            }
        }

        /// <summary>
        /// Creates a set of vertical alignment markers as opposed to a full grid with the specified local origin.
        /// </summary>
        /// <remarks>Connecting lines between markers are created only if the camera alignment grid
        /// display lines option is enabled in the configuration.</remarks>
        /// <param name="parent">The parent transform to which the marker set root will be attached.</param>
        /// <param name="setName">The name to assign to the root GameObject of the marker set.</param>
        /// <param name="localOrigin">The local position, relative to the parent, at which to place the marker set root.</param>
        /// <param name="color">The color to use for the markers and lines.</param>
        private void CreateVerticalMarkerSet(Transform parent, string setName, Vector3 localOrigin, Color color)
        {
            GameObject setRoot = new GameObject(setName);
            setRoot.transform.SetParent(parent, false);
            setRoot.transform.localPosition = localOrigin;
            setRoot.transform.localRotation = Quaternion.identity;
            setRoot.transform.localScale = Vector3.one;

            float step = GetCameraAlignmentGridUnitSizeMeters();

            Vector3 bottom = new Vector3(0f, 0f, 0f);
            Vector3 middle = new Vector3(0f, step, 0f);
            Vector3 top = new Vector3(0f, step * 2f, 0f);

            if (Config.Instance.CameraAlignmentGridDisplayLines)
            {
                CreateLine(
                    setRoot.transform,
                    bottom + Vector3.up * CameraAlignmentLineEndInset,
                    middle - Vector3.up * CameraAlignmentLineEndInset,
                    color,
                    "Line_BottomToMiddle");

                CreateLine(
                    setRoot.transform,
                    middle + Vector3.up * CameraAlignmentLineEndInset,
                    top - Vector3.up * CameraAlignmentLineEndInset,
                    color,
                    "Line_MiddleToTop");
            }

            CreateAlignmentMarker(setRoot.transform, bottom, color, "Marker_Bottom");
            CreateAlignmentMarker(setRoot.transform, middle, color, "Marker_Middle");
            CreateAlignmentMarker(setRoot.transform, top, color, "Marker_Top");
        }

        /// <summary>
        /// This is a center space and orientation marker set on the floor so the user has a reference when resetting their space.
        /// </summary>
        private void CreateOriginFloorReference(Transform parent)
        {
            GameObject root = new GameObject("OriginFloorReference");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            float step = .5f;// half a meter // GetCameraAlignmentGridUnitSizeMeters();

            Vector3 left = new Vector3(-step, 0f, 0f);
            Vector3 center = Vector3.zero;
            Vector3 right = new Vector3(step, 0f, 0f);

            Color color = Color.white;

            // Always show lines for this set.
            CreateLine(
                root.transform,
                left + Vector3.right * CameraAlignmentLineEndInset,
                center - Vector3.right * CameraAlignmentLineEndInset,
                color,
                "OriginLine_Left");

            CreateLine(
                root.transform,
                center + Vector3.right * CameraAlignmentLineEndInset,
                right - Vector3.right * CameraAlignmentLineEndInset,
                color,
                "OriginLine_Right");

            CreateAlignmentMarker(root.transform, left, color, "OriginMarker_Left");
            CreateAlignmentMarker(root.transform, center, color, "OriginMarker_Center");
            CreateAlignmentMarker(root.transform, right, color, "OriginMarker_Right");
        }

        private bool IsOriginZeroFeet(SerializableVector3 v)
        {
            const float eps = 0.05f;
            return Mathf.Abs(v.x) < eps && Mathf.Abs(v.y) < eps && Mathf.Abs(v.z) < eps;
        }

        private bool HasGridAtOrigin()
        {
            return
                Config.Instance.EnableCameraAlignmentGrid1 &&
                IsOriginZeroFeet(Config.Instance.CameraAlignmentGrid1OriginFeet)
                ||
                Config.Instance.EnableCameraAlignmentGrid2 &&
                IsOriginZeroFeet(Config.Instance.CameraAlignmentGrid2OriginFeet);
        }

        private void CreateLine(Transform parent, Vector3 start, Vector3 end, Color color, string name)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);

            Vector3 delta = end - start;
            float length = delta.magnitude;
            Vector3 center = (start + end) * 0.5f;

            go.transform.localPosition = center;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, delta.normalized);
            go.transform.localScale = new Vector3(CameraAlignmentLineThickness, length, CameraAlignmentLineThickness);

            ApplyAlignmentMaterial(go, color);
            RemoveCollider(go);
        }

        private void CreateAlignmentMarker(Transform parent, Vector3 localPos, Color color, string name)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * CameraAlignmentMarkerDiameter;

            ApplyAlignmentMaterial(go, color);
            RemoveCollider(go);
        }

        private Material GetAlignmentMaterial(Color color)
        {
            Color transparentColor = GetTransparentAlignmentColor(color);

            if (_template == null)
            {
                Renderer noteArrowRenderer = MixedRealityController.FindRendererByNameAcrossScenes("NoteArrow");
                if (noteArrowRenderer != null && noteArrowRenderer.sharedMaterial != null)
                {
                    _template = new Material(noteArrowRenderer.sharedMaterial);
                    Plugin.LogDebug("[CameraAlignmentGrids] Using NoteArrow material as calibration template");
                }
                else
                {
                    Shader shader =
                        Shader.Find("Custom/SimpleLit") ??
                        Shader.Find("Sprites/Default") ??
                        Shader.Find("UI/Default") ??
                        Shader.Find("Unlit/Color");

                    if (shader == null)
                    {
                        Plugin.LogDebug("[CameraAlignmentGrids] Could not find fallback shader for alignment grids");
                        return null;
                    }

                    _template = new Material(shader);
                    Plugin.LogDebug($"[CameraAlignmentGrids] Using fallback shader: {shader.name}");
                }
            }

            Material mat = new Material(_template);

            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", transparentColor);

            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", transparentColor);

            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", transparentColor * 0.5f);
            }

            return mat;
        }

        private Color GetTransparentAlignmentColor(Color color)
        {
            color.a = CameraAlignmentAlpha;
            return color;
        }

        private void ApplyAlignmentMaterial(GameObject go, Color color)
        {
            var renderer = go.GetComponent<Renderer>();
            if (renderer == null)
                return;

            Material mat = GetAlignmentMaterial(color);
            if (mat == null)
            {
                Plugin.LogDebug($"[CameraAlignmentTool] Failed to create material for {go.name}");
                return;
            }

            _materials.Add(mat);
            renderer.material = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void RemoveCollider(GameObject go)
        {
            var collider = go.GetComponent<Collider>();
            if (collider != null)
                Object.Destroy(collider);
        }
    }
}
