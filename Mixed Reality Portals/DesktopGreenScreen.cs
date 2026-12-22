using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace MixedRealityPortals
{
    // Optional OBS output for the game window. Only read the eye texture.
    // Never change the HMD cameras, their clear colors, or the OpenXR frame.
    internal sealed class DesktopGreenScreen : IDisposable
    {
        private readonly MonoBehaviour _owner;
        private readonly WaitForEndOfFrame _endOfFrame = new WaitForEndOfFrame();
        private Coroutine _routine;
        private XRDisplaySubsystem _display;
        private int _originalMode;
        private Material _green;
        private bool _ownsMirror;

        internal DesktopGreenScreen(MonoBehaviour owner)
        {
            _owner = owner;
            _routine = owner.StartCoroutine(DrawMirror());
        }

        private IEnumerator DrawMirror()
        {
            // Wait until both eye renders and the menu overlay have finished.
            int missingFrames = 0;
            while (true)
            {
                yield return _endOfFrame;
                try
                {
                    if (_display == null) Configure();
                    if (DrawFrame())
                    {
                        missingFrames = 0;
                        continue;
                    }

                    // Never leave the window blank if the runtime loses its mirror on recenter.
                    RestoreMirror();
                    if (++missingFrames < 30) continue;
                    Plugin.Log.Warn("[OBS] No usable XR mirror texture. Keeping the normal desktop view.");
                }
                catch (Exception ex)
                {
                    Plugin.Log.Warn("[OBS] Keeping the normal desktop view. " + ex.Message);
                }
                break;
            }
            _routine = null;
            Dispose();
        }

        private void Configure()
        {
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            _display = displays.Find(display => display.running);
            if (_display == null) throw new InvalidOperationException("No active XR display.");
            _originalMode = _display.GetPreferredMirrorBlitMode();
            if (_originalMode == XRMirrorViewBlitMode.None)
                throw new InvalidOperationException("Another setting or mod has disabled the XR mirror.");

            var shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("Green background shader unavailable.");

            // Native passthrough uses premultiplied color. Put green *behind* the copied
            // image: desktop RGB = eye RGB + green * (1 - eye alpha). Black notes stay black.
            _green = new Material(shader);
            _green.SetColor("_Color", Color.green);
            _green.SetInt("_SrcBlend", (int)BlendMode.OneMinusDstAlpha);
            _green.SetInt("_DstBlend", (int)BlendMode.One);
            _green.SetInt("_ZTest", (int)CompareFunction.Always);
            _green.SetInt("_ZWrite", 0);
            _green.SetInt("_Cull", (int)CullMode.Off);
        }

        private bool DrawFrame()
        {
            if (!_display.running || Screen.width < 1 || Screen.height < 1) return false;
            // Request the original crop explicitly, even while Unity's automatic blit is off.
            if (!_display.GetMirrorViewBlitDesc(null, out var desc, _originalMode) || desc.blitParamsCount != 1)
            {
                if (!_display.GetMirrorViewBlitDesc(null, out desc, XRMirrorViewBlitMode.LeftEye) ||
                    desc.blitParamsCount != 1) return false;
            }

            desc.GetBlitParameter(0, out var eye);
            if (eye.srcTex == null || eye.srcRect.width == 0 || eye.srcRect.height == 0) return false;
            int slice = eye.srcTex.dimension == TextureDimension.Tex2DArray ? eye.srcTexArraySlice : 0;
            if (slice < 0 || slice >= eye.srcTex.volumeDepth) return false;

            // Composite the actual eye crop at 1:1 first. Scaling directly from the XR
            // texture would inherit its sampler and could leave jagged text and edges.
            var source = eye.srcTex;
            var crop = eye.srcRect;
            int x = Mathf.RoundToInt(crop.x * source.width);
            int y = Mathf.RoundToInt(crop.y * source.height);
            int dx = Mathf.RoundToInt((crop.x + crop.width) * source.width) - x;
            int dy = Mathf.RoundToInt((crop.y + crop.height) * source.height) - y;
            int width = Mathf.Abs(dx), height = Mathf.Abs(dy);
            if (width == 0 || height == 0 || width > source.width || height > source.height)
                return false;

            var previous = RenderTexture.active;
            bool previousSRGB = GL.sRGBWrite;
            var format = source.graphicsFormat;
            var copy = RenderTexture.GetTemporary(new RenderTextureDescriptor(width, height, format, 0));
            try
            {
                // Only set texture parameters on our private copy. The headset keeps
                // its own sampling, resolution and alpha, including when using MSAA.
                copy.filterMode = FilterMode.Bilinear;
                copy.wrapMode = TextureWrapMode.Clamp;
                var scale = new Vector2((float)dx / source.width, (float)dy / source.height);
                var offset = new Vector2((float)x / source.width, (float)y / source.height);
                GL.sRGBWrite = copy.sRGB;
                Graphics.Blit(source, copy, scale, offset, slice, 0);
                Graphics.SetRenderTarget(copy);
                GL.PushMatrix();
                try
                {
                    GL.LoadOrtho();
                    if (!_green.SetPass(0)) return false;
                    GL.Begin(GL.QUADS);
                    GL.Color(Color.white);
                    GL.Vertex3(0, 0, 0);
                    GL.Vertex3(1, 0, 0);
                    GL.Vertex3(1, 1, 0);
                    GL.Vertex3(0, 1, 0);
                    GL.End();
                }
                finally { GL.PopMatrix(); }

                // Explicitly target the desktop back buffer. A Blit to null can redirect
                // to Camera.main.targetTexture when a camera mod is installed.
                Graphics.SetRenderTarget((RenderTexture)null);
                GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
                GL.PushMatrix();
                try
                {
                    GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
                    Graphics.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), copy);
                }
                finally { GL.PopMatrix(); }

                if (!_ownsMirror)
                {
                    _display.SetPreferredMirrorBlitMode(XRMirrorViewBlitMode.None);
                    _ownsMirror = true;
                    Plugin.Log.Info($"[OBS] Desktop green screen enabled. Eye {source.width}x{source.height} " +
                        $"({format}, {source.filterMode}), crop {width}x{height}, window {Screen.width}x{Screen.height}.");
                }
                return true;
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = previousSRGB;
                RenderTexture.ReleaseTemporary(copy);
            }
        }

        private void RestoreMirror()
        {
            if (!_ownsMirror) return;
            _ownsMirror = false;
            if (_display.running && _display.GetPreferredMirrorBlitMode() == XRMirrorViewBlitMode.None)
                _display.SetPreferredMirrorBlitMode(_originalMode);
        }

        public void Dispose()
        {
            if (_routine != null && _owner != null) _owner.StopCoroutine(_routine);
            _routine = null;
            RestoreMirror();
            if (_green != null) UnityEngine.Object.Destroy(_green);
            _green = null;
        }
    }
}
