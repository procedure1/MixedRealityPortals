using System;
using System.Threading;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace MixedRealityPortals
{
    // OpenXR Feature Manager adds this feature while restarting Unity's loader at startup.
    // No reference to the optional manager assembly is needed on ordinary installations.
    internal sealed class MixedRealityNativePassthrough : OpenXRFeature
    {
        private const string Extension = "XR_FB_passthrough";
        private const string Prefix = "[MixedReality] Native passthrough: ";
        private static ulong _instance, _system, _session;
        private static bool _failed, _running;
        private static int _generation;
        private static DesktopGreenScreen _desktop;

        internal static void RefreshDesktopMirror()
        {
            // OBS output is optional. Its lifecycle must never interrupt the XR underlay.
            try { UpdateDesktopMirror(); }
            catch (Exception ex) { Plugin.Log.Warn("[OBS] " + ex.Message); }
        }

        private static void UpdateDesktopMirror()
        {
            if (_running && Config.Instance.MixedRealityDesktopGreenScreen)
            {
                var owner = MixedRealityController.Instance;
                if (_desktop == null && owner != null)
                    _desktop = new DesktopGreenScreen(owner);
            }
            else
            {
                var previous = _desktop;
                _desktop = null;
                previous?.Dispose();
            }
        }

        internal static void Register()
        {
            try
            {
                if (IntPtr.Size != 8 || Array.IndexOf(OpenXRRuntime.GetAvailableExtensions(), Extension) < 0)
                {
                    Plugin.Log.Info($"{Prefix}{OpenXRRuntime.name} does not advertise {Extension}. Keeping the configured green screen.");
                    return;
                }

                var type = Type.GetType("OpenXRFeatureManager.FeatureManager, OpenXRFeatureManager", false);
                var manager = type?.GetProperty("instance")?.GetValue(null);
                if (manager == null)
                {
                    Plugin.Log.Warn(Prefix + "Install and enable OpenXR Feature Manager, then restart Beat Saber.");
                    return;
                }

                var factory = type.GetMethod("CreateOpenXRFeature").MakeGenericMethod(typeof(MixedRealityNativePassthrough));
                var feature = factory.Invoke(null, new object[]
                {
                    "com.procedure1.mixedrealityportals.passthrough", "Mixed Reality Portals", "1.0.0", "Procedure1", Extension, 0, false
                });
                type.GetMethod("RegisterFeature").Invoke(manager, new[] { feature });
                Plugin.Log.Info($"{Prefix}requested {Extension} on {OpenXRRuntime.name}.");
            }
            catch (Exception ex)
            {
                Plugin.Log.Warn(Prefix + "Could not register the optional feature. " + ex.GetBaseException().Message);
            }
        }

        protected override IntPtr HookGetInstanceProcAddr(IntPtr next)
        {
            return OpenXRPassthrough.Hook(next);
        }

        protected override bool OnInstanceCreate(ulong instance)
        {
            if (!OpenXRRuntime.IsExtensionEnabled(Extension))
            {
                Plugin.Log.Warn(Prefix + "Extension unavailable after OpenXR restart.");
                return false;
            }
            _instance = instance;
            return true;
        }

        protected override void OnSystemChange(ulong system) => _system = system;

        protected override void OnSessionBegin(ulong session)
        {
            _session = session;
            _failed = false;
            MixedRealityController.NotifyPassthroughChanged();
            Plugin.Log.Info(Prefix + "OpenXR session started with " + Extension + ".");
        }

        protected override void OnSessionEnd(ulong session) => EndSession(session);
        protected override void OnSessionDestroy(ulong session) => EndSession(session);

        protected override void OnInstanceDestroy(ulong instance)
        {
            EndSession(_session);
            _instance = _system = 0;
        }

        private static void EndSession(ulong session)
        {
            if (_session != session) return;
            _session = 0;
            MixedRealityController.NotifyPassthroughChanged();
            if (_running)
            {
                Stop();
                RefreshMixedReality();
            }
        }

        internal static bool Available => Config.Instance.EnablePlugin &&
            _instance != 0 && _session != 0 && !_failed;

        internal static bool TryStart()
        {
            if (!Available || _running) return false;
            var context = SynchronizationContext.Current;
            int generation = ++_generation;
            try
            {
                if (context == null)
                    throw new InvalidOperationException("Unity synchronization context unavailable.");
                OpenXRPassthrough.Start(_instance, _system, _session, (message, rebuild) =>
                    context.Post(_ =>
                    {
                        if (generation != _generation) return;
                        Stop();
                        if (rebuild && Available)
                        {
                            Plugin.Log.Warn(Prefix + "Repeated invalid frame handle. Recreating the underlay.");
                            if (TryStart()) return;
                        }
                        _failed = true;
                        MixedRealityController.NotifyPassthroughChanged();
                        Plugin.Log.Warn(Prefix + message + ". Returning to the configured green screen.");
                        RefreshMixedReality();
                    }, null),
                    recovered => context.Post(_ =>
                    {
                        if (generation == _generation)
                            Plugin.Log.Info(Prefix + (recovered
                                ? "Recovered on the next frame after XR_ERROR_HANDLE_INVALID."
                                : "First frame with passthrough accepted by OpenXR."));
                    }, null));
                _running = true;
                RefreshDesktopMirror();
                Plugin.Log.Info(Prefix + "Passthrough underlay started.");
                return true;
            }
            catch (Exception ex)
            {
                _failed = true;
                MixedRealityController.NotifyPassthroughChanged();
                Plugin.Log.Warn(Prefix + ex.Message + ". Keeping the configured green screen.");
                // The selected gameplay shape also applies to chroma. The caller
                // can finish setup immediately without restarting its scene scan.
                return false;
            }
        }

        internal static void Stop()
        {
            if (!_running) return;
            _running = false;
            _generation++;
            OpenXRPassthrough.Stop();
            RefreshDesktopMirror();
        }

        private static void RefreshMixedReality()
        {
            var controller = MixedRealityController.Instance;
            if (controller != null) controller.RefreshMixedRealityState();
        }
    }
}
