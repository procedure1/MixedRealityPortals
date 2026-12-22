using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using static TMPro.SpriteAssetUtilities.TexturePacker_JsonArray;

namespace MixedRealityPortals
{
    // Set oculus openXR runtime to enable passthrough.

    // To avoid a ghosted line around portals and objects while using Meta Horizon Link Air without USB, need to alter the these settings:
    //c:\Meta Horizon\Support\oculus-diagnostics\OculusDebugTool.exe
    // Oculus Link > Video Codec > H.264
    // Oculus Link > Sliced Encoding > On 

    // Full chroma in Virtual Desktop tested best at 45% similarity and 10% smoothness.

    // One camera override per scene. Full gameplay also restores on pause.
    internal sealed class MixedRealityPassthrough : System.IDisposable
    {
        // All supported versions use this field. 1.40.8 lacks the container property.
        private const string ContainerField = "_mainEffectContainer";
        private const string SourceAlphaBlend = "_BlendSrcFactorA";

        private readonly Camera _camera;
        private readonly IGamePause _pause;
        private readonly BloomPrePass _bloom;
        private readonly MainEffectController _effects;
        private MainEffectContainerSO _originalEffects;
        private MainEffectContainerSO _plainEffects;
        private NoPostProcessMainEffectSO _nativePreset;
        private GameObject _opacityQuad;
        private Material _opacityMaterial;
        private readonly Transform _environment;
        private readonly List<GameObject> _hudMasks = new List<GameObject>();
        private Material _hudMaterial;
        private readonly SpriteRenderer _feet;
        private Material _originalFeetMaterial;
        private Material _nativeFeetMaterial;
        private readonly List<Material> _arcMaterials = new List<Material>();
        private bool _arcMaterialsCollected;
        private readonly Dictionary<GameObject, int> _effectLayers = new Dictionary<GameObject, int>();
        private readonly List<Renderer> _scenery = new List<Renderer>();
        private readonly int _environmentMask;
        private int _originalMask;
        private CameraClearFlags _originalFlags;
        private UnityEngine.Color _originalColor;
        private bool _bloomEnabled;
        private bool _active;
        private bool _native;
        private readonly bool _menu;
        internal Material PortalMaterial { get; private set; }
        private Mesh _portalMesh;
        private Material _shellStencil, _openingAlpha;
        private GameObject _openingQuad;
        private Camera _menuOverlay;
        private readonly List<(Graphic graphic, Material original)> _pauseGraphics = new List<(Graphic, Material)>();
        private readonly Dictionary<Material, Material> _pauseMaterials = new Dictionary<Material, Material>();

        internal static MixedRealityPassthrough TryCreatePortal(GameObject environment, Transform feet, bool menu)
        {
            if (!MixedRealityNativePassthrough.Available)
                return null;

            var camera = Camera.main;
            var shader = Shader.Find("Hidden/Internal-Colored");
            if (camera == null || shader == null || !shader.isSupported)
                return null;

            var portal = new MixedRealityPassthrough(camera, environment, feet, menu);
            // Gameplay needs depth so notes and walls can cross the portal.
            // The menu cutout runs on the finished image, without scene depth.
            var material = portal.PortalMaterial = new Material(shader);
            material.SetColor("_Color", UnityEngine.Color.clear);
            material.SetInt("_SrcBlend", (int)BlendMode.One);
            material.SetInt("_DstBlend", (int)BlendMode.Zero);
            material.SetInt("_ZTest", (int)(menu ? CompareFunction.Always : CompareFunction.LessEqual));
            material.SetInt("_ZWrite", menu ? 0 : 1);
            material.SetInt("_Cull", (int)CullMode.Off);
            material.renderQueue = (int)RenderQueue.GeometryLast + 2;
            if (!menu)
                portal.CollectPlayerPlatform();
            portal.Apply();
            if (portal._active && portal._opacityQuad != null &&
                (menu || portal._effects == null || !portal._effects.enabled || portal._originalEffects != null))
            {
                Plugin.Log.Info($"[MixedReality] Native portal enabled for {environment.scene.name} on {camera.name}.");
                return portal;
            }
            portal.Dispose();
            Plugin.Log.Warn("[MixedReality] Native portal unavailable. Using the green-screen portal.");
            return null;
        }

        // Transparent UI and effects can overwrite alpha after the initial depth fill.
        // Mark the shell before walls can occlude it, then make only the opening
        // opaque after effects draw. Leave the wall's own alpha outside the opening.
        internal void FinishPortal(GameObject shell)
        {
            if (PortalMaterial == null || _portalMesh != null)
                return;

            var shader = _menu ? null : Shader.Find("UI/Default");
            if (!_menu && (shader == null || !shader.isSupported))
            {
                Plugin.Log.Warn("[MixedReality] UI/Default unavailable. Portal opacity correction skipped.");
                return;
            }

            // All the panels are static relative to the shell. Combine once so the
            // depth and stencil passes draw the exact same triangles in two draws.
            var panels = shell.GetComponentsInChildren<MeshFilter>();
            if (panels.Length == 0)
                return;
            var parts = new CombineInstance[panels.Length];
            var toShell = shell.transform.worldToLocalMatrix;
            for (int i = 0; i < panels.Length; i++)
            {
                var mesh = panels[i].sharedMesh;
                if (mesh == null || !mesh.isReadable)
                {
                    Plugin.Log.Warn("[MixedReality] Portal mesh unavailable. Keeping the original panels.");
                    return;
                }
                parts[i].mesh = mesh;
                parts[i].transform = toShell * panels[i].transform.localToWorldMatrix;
            }
            _portalMesh = new Mesh { name = "MixedRealityPortals_PortalShell" };
            _portalMesh.CombineMeshes(parts);
            foreach (var panel in panels)
                panel.GetComponent<MeshRenderer>().enabled = false;

            if (_menu)
            {
                FinishMenuPortal(shell);
                return;
            }

            // The platform and Glass Desert mirrors reset stencil at 2005 and 2007.
            // Mark the shell just after them, before translucent wall cores draw.
            const int shellBit = 128;
            _shellStencil = new Material(shader) { renderQueue = (int)RenderQueue.Geometry + 8 };
            _shellStencil.SetInt("_ColorMask", 0);
            _shellStencil.SetInt("_Stencil", shellBit);
            _shellStencil.SetInt("_StencilWriteMask", shellBit);
            _shellStencil.SetInt("_StencilComp", (int)CompareFunction.Always);
            _shellStencil.SetInt("_StencilOp", (int)StencilOp.Replace);
            shell.AddComponent<MeshFilter>().sharedMesh = _portalMesh;
            var renderer = shell.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.allowOcclusionWhenDynamic = false;
            renderer.sharedMaterials = new[] { _shellStencil, PortalMaterial };

            _openingAlpha = new Material(shader) { renderQueue = 4999 };
            _openingAlpha.SetInt("_ColorMask", (int)ColorWriteMask.Alpha);
            _openingAlpha.SetInt("_Stencil", shellBit);
            _openingAlpha.SetInt("_StencilReadMask", shellBit);
            _openingAlpha.SetInt("_StencilWriteMask", 0);
            _openingAlpha.SetInt("_StencilComp", (int)CompareFunction.NotEqual);
            _openingQuad = CreateMaskQuad(_camera.transform, _openingAlpha);
            float distance = _camera.nearClipPlane * 1.1f;
            _openingQuad.transform.localPosition = Vector3.forward * distance;
            _openingQuad.transform.localScale = new Vector3(distance * 8f, distance * 8f, 1f);
            EnablePauseMenuAlpha();
            Plugin.Log.Info($"[MixedReality] Native portal: final opacity mask enabled ({panels.Length} panels).");
        }

        private void CollectPlayerPlatform()
        {
            // The mirror, construction, burn marks and glow sit on or above the
            // portal floor. Keep the feet on their own raised plane.
            foreach (Transform branch in _environment)
            {
                if (!branch.name.StartsWith("PlayersPlace", System.StringComparison.Ordinal))
                    continue;
                foreach (var renderer in branch.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer.forceRenderingOff || renderer == _feet)
                        continue;
                    switch (renderer.name)
                    {
                        case "Mirror":
                        case "Construction":
                        case "SaberBurnMarksArea":
                        case "RectangleFakeGlow":
                            _scenery.Add(renderer);
                            break;
                    }
                }
            }
        }

        private void EnablePauseMenuAlpha()
        {
            var controller = Object.FindAnyObjectByType<PauseController>();
            if (controller == null ||
                !FieldHelper.TryGet(controller, "_pauseMenuManager", out PauseMenuManager menu) || menu == null)
                return;

            int labels = 0, artwork = 0;
            foreach (var graphic in menu.GetComponentsInChildren<Graphic>(true))
            {
                var label = graphic as TMP_Text;
                var original = label != null ? label.fontSharedMaterial : graphic.material;
                if (original == null)
                    continue;
                if (!_pauseMaterials.TryGetValue(original, out var replacement))
                {
                    if (label != null)
                    {
                        // Keep the opacity of the title strip and buttons under the
                        // glyphs. The game's font shader uses alpha for bloom.
                        if (!original.HasProperty("_ColorMask"))
                            continue;
                        replacement = new Material(original);
                        replacement.SetInt("_ColorMask", (int)(ColorWriteMask.Red | ColorWriteMask.Green | ColorWriteMask.Blue));
                    }
                    else
                    {
                        // Album covers use the rounded variant. Keep its own texture,
                        // clipping and corners instead of sharing the button material.
                        if ((original.name != "UINoGlow" && original.name != "UINoGlowRoundEdge") ||
                            !original.HasProperty(SourceAlphaBlend))
                            continue;
                        replacement = new Material(original);
                        replacement.SetFloat(SourceAlphaBlend, (float)BlendMode.One);
                    }
                    _pauseMaterials.Add(original, replacement);
                }
                _pauseGraphics.Add((graphic, original));
                if (label != null)
                {
                    label.fontSharedMaterial = replacement;
                    labels++;
                }
                else
                {
                    graphic.material = replacement;
                    if (graphic.name == "SongArtwork")
                        artwork++;
                }
            }
            Plugin.LogDebug($"[MixedReality] Native portal: pause graphics={_pauseGraphics.Count}, labels={labels}, covers={artwork}.");
        }

        // Use the normal stereo camera path to composite the portal over the
        // finished menu. Layer 3 is unused in the menu and warning scenes.
        private void FinishMenuPortal(GameObject shell)
        {
            const int portalLayer = 3;
            int mask = 1 << portalLayer;
            _originalMask = _camera.cullingMask;
            _camera.cullingMask &= ~mask;

            var overlay = new GameObject("Mixed Reality Portals Menu");
            overlay.SetActive(false);
            overlay.transform.SetParent(_camera.transform, false);
            _menuOverlay = overlay.AddComponent<Camera>();
            _menuOverlay.CopyFrom(_camera);
            _menuOverlay.depth = _camera.depth + 1f;
            _menuOverlay.clearFlags = CameraClearFlags.Depth;
            _menuOverlay.cullingMask = mask;
            _menuOverlay.eventMask = 0;
            _menuOverlay.depthTextureMode = DepthTextureMode.None;
            _menuOverlay.useOcclusionCulling = false;
            _menuOverlay.stereoTargetEye = StereoTargetEyeMask.Both;

            _opacityQuad.layer = portalLayer;
            shell.layer = portalLayer;
            shell.AddComponent<MeshFilter>().sharedMesh = _portalMesh;
            var cutout = shell.AddComponent<MeshRenderer>();
            cutout.allowOcclusionWhenDynamic = false;
            cutout.shadowCastingMode = ShadowCastingMode.Off;
            cutout.receiveShadows = false;
            cutout.sharedMaterial = PortalMaterial;

            // Draw the feet once, after the portal floor clears.
            if (_feet != null)
            {
                _effectLayers[_feet.gameObject] = _feet.gameObject.layer;
                _feet.gameObject.layer = portalLayer;
                if (_nativeFeetMaterial != null)
                {
                    _nativeFeetMaterial.renderQueue = (int)RenderQueue.Transparent;
                    _feet.sharedMaterial = _nativeFeetMaterial;
                }
            }
            overlay.SetActive(true);
            Plugin.Log.Info("[MixedReality] Native menu portal: stereo overlay camera enabled.");
        }

        internal static MixedRealityPassthrough TryCreateFull(GameObject environment, Transform feet)
        {
            var camera = Camera.main;
            if (camera == null || camera.gameObject.scene.name == "MainMenu")
                return null;

            var controller = Object.FindAnyObjectByType<PauseController>();
            if (controller == null || !FieldHelper.TryGet(controller, "_gamePause", out IGamePause pause) || pause == null)
                return null;

            return new MixedRealityPassthrough(camera, pause, environment, feet);
        }

        private MixedRealityPassthrough(Camera camera, GameObject environment, Transform feet, bool menu)
        {
            _camera = camera;
            _menu = menu;
            _environment = environment.transform;
            _feet = feet != null ? feet.GetComponent<SpriteRenderer>() : null;
            _bloom = camera.GetComponent<BloomPrePass>();
            _effects = camera.GetComponent<MainEffectController>();
        }

        private MixedRealityPassthrough(Camera camera, IGamePause pause, GameObject environment, Transform feet)
            : this(camera, environment, feet, false)
        {
            _pause = pause;
            // Preserve the game's own visibility choices for sabers, debris, HUD and effects.
            // Lights, dust and stage meshes also use layers shared with walls and the HUD.
            _environmentMask = LayerMask.GetMask("Environment", "Skybox", "Water", "PlayersPlace");
            int gameplayLayers = LayerMask.GetMask("UI", "Note", "NoteDebris", "Obstacle", "Saber", "CutEffectParticles");
            var renderers = new List<Renderer>();
            // Lane rings can spawn inside or outside Environment. Treat the ring mesh
            // and its lights as one effect, independent of the stage lasers.
            var ringRenderers = new HashSet<Renderer>();
            foreach (var manager in environment.GetComponentsInChildren<TrackLaneRingsManager>(true))
            {
                if (manager.Rings == null)
                    continue;
                foreach (var ring in manager.Rings)
                {
                    if (ring == null)
                        continue;
                    ring.GetComponentsInChildren(true, renderers);
                    foreach (var renderer in renderers)
                        if (ringRenderers.Add(renderer))
                            ConfigureStageEffect(renderer, Config.Instance.MixedRealityShowRings);
                }
            }

            int lasers = 0;
            foreach (Transform branch in environment.transform)
            {
                // BasicGameHUD, FlyingGameHUD and map-specific HUD wrappers include non-UI layers.
                if (branch.name.Contains("HUD"))
                {
                    // Some HUDs have tall decorative backplates and caps behind the readouts.
                    foreach (var sprite in branch.GetComponentsInChildren<SpriteRenderer>(true))
                    {
                        if (sprite.forceRenderingOff || (sprite.name != "BG" && sprite.name != "Top"))
                            continue;

                        var panel = sprite.transform.parent;
                        if (panel != null && (panel.name == "LeftPanel" || panel.name == "RightPanel"))
                            _scenery.Add(sprite);
                    }
                    continue;
                }

                branch.GetComponentsInChildren(true, renderers);
                foreach (var renderer in renderers)
                {
                    if (ringRenderers.Contains(renderer) || renderer.forceRenderingOff)
                        continue;
                    if (IsLaserBeam(renderer))
                    {
                        ConfigureStageEffect(renderer, Config.Instance.MixedRealityShowLasers);
                        lasers++;
                        continue;
                    }
                    int layer = 1 << renderer.gameObject.layer;
                    if (((_environmentMask | gameplayLayers) & layer) != 0)
                        continue;
                    if (feet != null && renderer.transform.IsChildOf(feet))
                        continue;
                    _scenery.Add(renderer);
                }
            }

            _pause.didPauseEvent += Restore;
            _pause.didResumeEvent += Apply;
            if (!_pause.isPaused)
                Apply();
            Plugin.LogDebug($"[MixedReality] Full passthrough on {camera.name}, mask={camera.cullingMask}, scenery={_scenery.Count}, laser renderers={lasers}, ring renderers={ringRenderers.Count}, feet={_feet != null}");
        }

        private static bool IsLaserBeam(Renderer renderer)
        {
            // Keep only the beam and glow. Bases and support pillars stay hidden.
            var name = renderer.name;
            if (!name.EndsWith("BoxLight", System.StringComparison.Ordinal) &&
                !name.EndsWith("BakedBloom", System.StringComparison.Ordinal))
                return false;
            var parent = renderer.transform.parent;
            return parent != null && parent.name.IndexOf("Laser", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void ConfigureStageEffect(Renderer renderer, bool show)
        {
            if (renderer.forceRenderingOff)
                return;
            var obj = renderer.gameObject;
            // Ring bodies often use Environment. Move just those meshes to Default
            // during passthrough so the rest of the stage stays culled.
            if ((_environmentMask & (1 << obj.layer)) != 0)
            {
                if (show)
                    _effectLayers[obj] = obj.layer;
            }
            else if (!show)
                _scenery.Add(renderer);
        }

        private void BypassFinalBloom()
        {
            // BloomPrePass handles scene lights. MainEffectController separately
            // blurs the finished frame, including the entire chroma background.
            if (_effects == null || !_effects.enabled ||
                !FieldHelper.TryGet(_effects, ContainerField, out MainEffectContainerSO container) ||
                container == null || container.mainEffect == null ||
                (!container.mainEffect.hasPostProcessEffect && !_native))
                return;

            if (_plainEffects != null && _native != (_nativePreset != null))
                ReleaseCameraEffects();

            if (_plainEffects == null)
            {
                var preset = container.mainEffect as NoPostProcessMainEffectSO;
                if (preset == null)
                {
                    var presets = Resources.FindObjectsOfTypeAll<NoPostProcessMainEffectSO>();
                    if (presets.Length == 0)
                    {
                        Plugin.Log.Warn("[MixedReality] No unprocessed camera preset loaded. Final bloom may affect the key color.");
                        return;
                    }
                    preset = presets[0];
                }

                // On Oculus, OnEnable turns on a fullscreen alpha overwrite in PostRender.
                // Disable it after cloning so the compositor sees the transparent background.
                if (_native)
                {
                    _nativePreset = Object.Instantiate(preset);
                    if (FieldHelper.Set(_nativePreset, "clearScreenAlpha", false))
                        Plugin.Log.Info("[MixedReality] Native passthrough: disabled the final screen alpha overwrite.");
                    preset = _nativePreset;
                }

                // Keep the game's fade and shader setup. Do not call Init(), which
                // also writes the shared post-processing setting for other cameras.
                _plainEffects = Object.Instantiate(container);
                if (!FieldHelper.Set(_plainEffects, "_mainEffect", preset))
                {
                    ReleaseCameraEffects();
                    return;
                }
            }

            _originalEffects = container;
            if (FieldHelper.Set(_effects, ContainerField, _plainEffects))
                Plugin.LogDebug($"[MixedReality] Camera effect: {_originalEffects.mainEffect.name} -> {_plainEffects.mainEffect.name}");
        }

        // Arcs and the footprint sprite don't write depth. Their shaders have
        // independent RGB and alpha blend factors, so retain the game's colors.
        private void EnableTransparentGameplay()
        {
            if (!_menu && !_arcMaterialsCollected)
            {
                // Include inactive pools and prefabs so later spawns inherit the change.
                // Short, medium and long arcs normally share one material.
                foreach (var slider in Resources.FindObjectsOfTypeAll<SliderController>())
                {
                    var mesh = slider.GetComponentInChildren<MeshRenderer>(true);
                    var material = mesh != null ? mesh.sharedMaterial : null;
                    if (material != null && material.HasProperty(SourceAlphaBlend) &&
                        material.GetFloat(SourceAlphaBlend) == (float)BlendMode.Zero && !_arcMaterials.Contains(material))
                        _arcMaterials.Add(material);
                }
                _arcMaterialsCollected = true;
                Plugin.LogDebug($"[MixedReality] Native passthrough: {_arcMaterials.Count} arc materials.");
            }
            foreach (var material in _arcMaterials)
                if (material != null) material.SetFloat(SourceAlphaBlend, (float)BlendMode.One);

            // Other sprites use the same material as the feet. Change only this sprite.
            if (_feet == null || _feet.sharedMaterial == null || !_feet.sharedMaterial.HasProperty(SourceAlphaBlend))
                return;
            _originalFeetMaterial = _feet.sharedMaterial;
            _nativeFeetMaterial = new Material(_originalFeetMaterial);
            _nativeFeetMaterial.SetFloat(SourceAlphaBlend, (float)BlendMode.One);
            if (!_menu)
                _feet.sharedMaterial = _nativeFeetMaterial;
        }

        private void RestoreTransparentGameplay()
        {
            foreach (var material in _arcMaterials)
                if (material != null) material.SetFloat(SourceAlphaBlend, (float)BlendMode.Zero);

            if (_nativeFeetMaterial != null)
            {
                if (_feet != null && _feet.sharedMaterial == _nativeFeetMaterial)
                    _feet.sharedMaterial = _originalFeetMaterial;
                Object.Destroy(_nativeFeetMaterial);
                _nativeFeetMaterial = null;
                _originalFeetMaterial = null;
            }
        }

        // Beat Saber uses alpha for bloom. Even solid note faces can write zero alpha.
        // Draw behind opaque geometry with the depth test reversed: add (0,0,0,1)
        // only where something closer has written depth, leaving empty space clear.
        private void EnableOpaqueDepthMask()
        {
            if (_opacityQuad != null)
            {
                _opacityQuad.SetActive(true);
                return;
            }

            var shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null || !shader.isSupported)
            {
                Plugin.Log.Warn("[MixedReality] Depth mask shader unavailable. Notes may be transparent.");
                return;
            }

            _opacityMaterial = new Material(shader);
            _opacityMaterial.SetColor("_Color", UnityEngine.Color.black);
            _opacityMaterial.SetInt("_SrcBlend", (int)BlendMode.One);
            _opacityMaterial.SetInt("_DstBlend", (int)BlendMode.One);
            // Portals keep the whole view opaque until the shell cuts out the room.
            // Full passthrough keeps only pixels that have written depth.
            _opacityMaterial.SetInt("_ZTest", (int)(PortalMaterial != null ? CompareFunction.Always : CompareFunction.Greater));
            _opacityMaterial.SetInt("_ZWrite", 0);
            _opacityMaterial.SetInt("_Cull", (int)CullMode.Off);
            _opacityMaterial.renderQueue = (int)RenderQueue.GeometryLast + 1;

            _opacityQuad = CreateMaskQuad(_camera.transform, _opacityMaterial);
            float distance = _camera.farClipPlane * 0.95f;
            _opacityQuad.transform.localPosition = Vector3.forward * distance;
            _opacityQuad.transform.localScale = new Vector3(distance * 8f, distance * 8f, 1f);
            if (PortalMaterial == null)
                Plugin.Log.Info("[MixedReality] Native passthrough: opaque depth mask enabled.");
        }

        private static GameObject CreateMaskQuad(Transform parent, Material material)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "MixedRealityPortals_NativeOpacity";
            var collider = quad.GetComponent<Collider>();
            collider.enabled = false;
            Object.Destroy(collider);
            quad.transform.SetParent(parent, false);
            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.allowOcclusionWhenDynamic = false;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = material;
            return quad;
        }

        // HUD canvases don't write depth. Add opacity after transparent drawing so
        // their RGB survives compositing, leaving the room visible behind the text.
        private void EnableHudMasks()
        {
            if (_opacityMaterial == null || _environment == null)
                return;
            if (_hudMaterial != null)
            {
                foreach (var mask in _hudMasks)
                    if (mask != null) mask.SetActive(true);
                return;
            }

            _hudMaterial = new Material(_opacityMaterial);
            _hudMaterial.SetColor("_Color", new UnityEngine.Color(0f, 0f, 0f, 0.65f));
            _hudMaterial.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            _hudMaterial.renderQueue = (int)RenderQueue.Overlay + 1;

            foreach (Transform branch in _environment)
            {
                if (!branch.name.Contains("HUD"))
                    continue;

                foreach (var canvas in branch.GetComponentsInChildren<Canvas>(true))
                {
                    if (!(canvas.transform is RectTransform panel))
                        continue;
                    var bounds = panel.rect;
                    switch (panel.name)
                    {
                        case "ScoreCanvas":
                            // The rank extends below the score canvas on both HUD layouts.
                            bounds.yMin -= 20f;
                            break;
                        case "ComboPanel":
                        case "MultiplierCanvas":
                        case "SongProgressCanvas":
                        case "EnergyPanel":
                            break;
                        default:
                            continue;
                    }

                    var mask = CreateMaskQuad(panel, _hudMaterial);
                    mask.layer = panel.gameObject.layer;
                    mask.transform.localPosition = bounds.center;
                    mask.transform.localScale = new Vector3(bounds.width, bounds.height, 1f);
                    _hudMasks.Add(mask);
                }
            }
            Plugin.Log.Info($"[MixedReality] Native passthrough: {_hudMasks.Count} HUD opacity masks.");
        }

        private void Apply()
        {
            if (_active || _camera == null)
                return;

            _native = MixedRealityNativePassthrough.TryStart();
            if (PortalMaterial != null && !_native)
                return;
            if (PortalMaterial == null)
            {
                _originalMask = _camera.cullingMask;
                _originalFlags = _camera.clearFlags;
                _originalColor = _camera.backgroundColor;
                _camera.cullingMask = _originalMask & ~_environmentMask;
                _camera.clearFlags = CameraClearFlags.SolidColor;
                // Beat Saber's bloom also weights the rendered alpha channel.
                _camera.backgroundColor = _native ? UnityEngine.Color.clear :
                    Config.Instance.MixedRealityGreenScreenColor.ToUnityColor(
                        alpha: 0f, multiplier: Config.Instance.MixedRealityColorMultiplier);
            }
            if (!_menu)
                BypassFinalBloom();
            if (_native)
            {
                EnableTransparentGameplay();
                EnableOpaqueDepthMask();
                if (!_menu)
                    EnableHudMasks();
            }
            if (!_menu && _bloom != null)
            {
                _bloomEnabled = _bloom.enabled;
                _bloom.enabled = false;
            }
            foreach (var entry in _effectLayers)
                if (entry.Key != null) entry.Key.layer = 0;
            foreach (var renderer in _scenery)
                if (renderer != null) renderer.forceRenderingOff = true;
            _active = true;
        }

        private void Restore()
        {
            if (!_active)
                return;

            if (_menuOverlay != null)
            {
                _menuOverlay.enabled = false;
                Object.Destroy(_menuOverlay.gameObject);
                if (_camera != null)
                    _camera.cullingMask = _originalMask;
            }

            if (_native)
            {
                RestoreTransparentGameplay();
                if (_opacityQuad != null)
                    _opacityQuad.SetActive(false);
                foreach (var mask in _hudMasks)
                    if (mask != null) mask.SetActive(false);
                MixedRealityNativePassthrough.Stop();
                _native = false;
            }
            if (_camera != null && PortalMaterial == null)
            {
                _camera.cullingMask = _originalMask;
                _camera.clearFlags = _originalFlags;
                _camera.backgroundColor = _originalColor;
            }
            if (!_menu && _bloom != null)
                _bloom.enabled = _bloomEnabled;
            if (_effects != null && _originalEffects != null &&
                FieldHelper.TryGet(_effects, ContainerField, out MainEffectContainerSO current) && current == _plainEffects)
                FieldHelper.Set(_effects, ContainerField, _originalEffects);
            _originalEffects = null;
            foreach (var entry in _effectLayers)
                if (entry.Key != null) entry.Key.layer = entry.Value;
            foreach (var renderer in _scenery)
                if (renderer != null) renderer.forceRenderingOff = false;
            _active = false;
        }

        public void Dispose()
        {
            foreach (var (graphic, original) in _pauseGraphics)
            {
                if (graphic == null || !_pauseMaterials.TryGetValue(original, out var replacement))
                    continue;
                if (graphic is TMP_Text label)
                {
                    if (label.fontSharedMaterial == replacement)
                        label.fontSharedMaterial = original;
                }
                else if (graphic.material == replacement)
                    graphic.material = original;
            }
            foreach (var material in _pauseMaterials.Values)
                Object.Destroy(material);
            if (_pause != null)
            {
                _pause.didPauseEvent -= Restore;
                _pause.didResumeEvent -= Apply;
            }
            Restore();
            ReleaseCameraEffects();
            if (PortalMaterial != null)
                Object.Destroy(PortalMaterial);
            if (_openingQuad != null)
            {
                _openingQuad.SetActive(false);
                Object.Destroy(_openingQuad);
            }
            if (_portalMesh != null)
                Object.Destroy(_portalMesh);
            if (_shellStencil != null)
                Object.Destroy(_shellStencil);
            if (_openingAlpha != null)
                Object.Destroy(_openingAlpha);
            if (_opacityQuad != null)
                Object.Destroy(_opacityQuad);
            if (_opacityMaterial != null)
                Object.Destroy(_opacityMaterial);
            foreach (var mask in _hudMasks)
                if (mask != null) Object.Destroy(mask);
            if (_hudMaterial != null)
                Object.Destroy(_hudMaterial);
        }

        private void ReleaseCameraEffects()
        {
            if (_plainEffects != null)
                Object.Destroy(_plainEffects);
            if (_nativePreset != null)
                Object.Destroy(_nativePreset);
            _plainEffects = null;
            _nativePreset = null;
        }
    }
}
