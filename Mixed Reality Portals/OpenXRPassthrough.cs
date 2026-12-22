using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MixedRealityPortals
{
    // OpenXR's 64-bit C ABI. All pointers to frame data are borrowed for one xrEndFrame call.
    //XR_FB_passthrough
    //https://developers.meta.com/vr/documentation/native/android/mobile-passthrough/
    internal static unsafe class OpenXRPassthrough
    {
        private const int ProjectionType = 35;
        private const int PassthroughType = 1000118003;
        private const int ErrorHandleInvalid = -12;
        private const ulong BlendSourceAlpha = 2;
        private const ulong RunningAtCreation = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct SystemProperties
        {
            public int type;
            public IntPtr next;
            public ulong systemId;
            public uint vendor;
            public fixed byte name[256];
            public uint maxHeight, maxWidth, maxLayers, orientationTracking, positionTracking;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PassthroughProperties
        {
            public int type;
            public IntPtr next;
            public uint supported;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CreateInfo
        {
            public int type;
            public IntPtr next;
            public ulong flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LayerCreateInfo
        {
            public int type;
            public IntPtr next;
            public ulong passthrough, flags;
            public int purpose;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Frame
        {
            public int type;
            public IntPtr next;
            public long displayTime;
            public int blendMode;
            public uint count;
            public IntPtr* layers;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Projection
        {
            public int type;
            public IntPtr next;
            public ulong flags, space;
            public uint viewCount;
            public IntPtr views;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Underlay
        {
            public int type;
            public IntPtr next;
            public ulong flags, space, layer;
        }

        private delegate int GetProc(ulong instance, [MarshalAs(UnmanagedType.LPStr)] string name, out IntPtr function);
        private delegate int EndFrame(ulong session, Frame* frame);
        private delegate int GetProperties(ulong instance, ulong system, ref SystemProperties properties);
        private delegate int Create(ulong session, ref CreateInfo info, out ulong handle);
        private delegate int CreateLayer(ulong session, ref LayerCreateInfo info, out ulong handle);
        private delegate int Destroy(ulong handle);

        // Keep both reverse P/Invoke delegates rooted across Unity loader restarts.
        private static readonly GetProc Lookup = LookupFunction;
        private static readonly EndFrame Submit = SubmitFrame;
        private static readonly IntPtr SubmitPointer = Marshal.GetFunctionPointerForDelegate(Submit);
        private static readonly object Gate = new object();
        private static GetProc _nextLookup;
        private static EndFrame _nextEndFrame;
        private static Destroy _destroyLayer, _destroy;
        private static ulong _session, _passthrough, _layer;
        private static uint _maxLayers;
        private static volatile bool _active;
        private static bool _acceptedFrame, _invalidHandlePending;
        private static Action<string, bool> _onError;
        private static Action<bool> _onAccepted;

        internal static IntPtr Hook(IntPtr next)
        {
            if (next == IntPtr.Zero) return next;
            var hook = Marshal.GetFunctionPointerForDelegate(Lookup);
            if (next == hook) return next;
            _nextLookup = Marshal.GetDelegateForFunctionPointer<GetProc>(next);
            _nextEndFrame = null;
            return hook;
        }

        private static int LookupFunction(ulong instance, string name, out IntPtr function)
        {
            int result = _nextLookup(instance, name, out function);
            if (result == 0 && name == "xrEndFrame" && function != IntPtr.Zero && function != SubmitPointer)
            {
                // If another managed feature already wraps this function with a
                // different delegate type, leave its pointer alone.
                try { _nextEndFrame = Marshal.GetDelegateForFunctionPointer<EndFrame>(function); }
                catch (InvalidCastException) { return result; }
                function = SubmitPointer;
            }
            return result;
        }

        private static T Resolve<T>(ulong instance, string name) where T : Delegate
        {
            int result = _nextLookup(instance, name, out var ptr);
            if (result < 0 || ptr == IntPtr.Zero)
                throw new InvalidOperationException($"{name} unavailable ({result})");
            return Marshal.GetDelegateForFunctionPointer<T>(ptr);
        }

        internal static void Start(ulong instance, ulong system, ulong session, Action<string, bool> onError, Action<bool> onAccepted)
        {
            lock (Gate)
            {
                if (_nextEndFrame == null || system == 0 || session == 0 || _active)
                    throw new InvalidOperationException("OpenXR session or frame hook unavailable");

                var caps = new PassthroughProperties { type = 1000118000 };
                var props = new SystemProperties { type = 5, next = (IntPtr)(&caps) };
                int result = Resolve<GetProperties>(instance, "xrGetSystemProperties")(instance, system, ref props);
                if (result < 0 || caps.supported == 0 || props.maxLayers < 2)
                    throw new InvalidOperationException($"System does not support a passthrough underlay ({result})");

                var create = Resolve<Create>(instance, "xrCreatePassthroughFB");
                var createLayer = Resolve<CreateLayer>(instance, "xrCreatePassthroughLayerFB");
                _destroyLayer = Resolve<Destroy>(instance, "xrDestroyPassthroughLayerFB");
                _destroy = Resolve<Destroy>(instance, "xrDestroyPassthroughFB");
                var info = new CreateInfo { type = 1000118001, flags = RunningAtCreation };
                result = create(session, ref info, out var passthrough);
                if (result < 0 || passthrough == 0)
                    throw new InvalidOperationException($"xrCreatePassthroughFB failed ({result})");

                var layerInfo = new LayerCreateInfo
                {
                    type = 1000118002,
                    passthrough = passthrough,
                    flags = RunningAtCreation,
                    purpose = 0 // XR_PASSTHROUGH_LAYER_PURPOSE_RECONSTRUCTION_FB
                };
                try
                {
                    result = createLayer(session, ref layerInfo, out var layer);
                    if (result < 0 || layer == 0)
                        throw new InvalidOperationException($"xrCreatePassthroughLayerFB failed ({result})");
                    _layer = layer;
                }
                catch
                {
                    _destroy(passthrough);
                    throw;
                }

                _passthrough = passthrough;
                _session = session;
                _maxLayers = props.maxLayers;
                _onError = onError;
                _onAccepted = onAccepted;
                _acceptedFrame = _invalidHandlePending = false;
                _active = true;
            }
        }

        internal static void Stop()
        {
            lock (Gate)
            {
                _active = false;
                _onError = null;
                _onAccepted = null;
                if (_layer != 0) _destroyLayer(_layer);
                if (_passthrough != 0) _destroy(_passthrough);
                _layer = _passthrough = _session = 0;
            }
        }

        // Render thread. Preserve the original frame, views, extension chains and other layers.
        // Do not touch Unity objects here or resubmit a frame after an OpenXR error.
        private static int SubmitFrame(ulong session, Frame* frame)
        {
            if (!_active || frame == null || frame->count == 0 || frame->layers == null)
                return _nextEndFrame(session, frame);

            lock (Gate)
            {
                if (!_active || session != _session)
                    return _nextEndFrame(session, frame);

                int index = -1;
                for (int i = 0; i < frame->count; i++)
                {
                    int* type = (int*)frame->layers[i];
                    if (type == null) continue;
                    if (*type == PassthroughType)
                        return _nextEndFrame(session, frame);
                    if (*type == ProjectionType && index < 0) index = i;
                }
                if (index < 0) return _nextEndFrame(session, frame);
                if (frame->count >= _maxLayers || frame->count > 128)
                {
                    Fail("No free OpenXR composition layer");
                    return _nextEndFrame(session, frame);
                }

                var underlay = new Underlay { type = PassthroughType, layer = _layer };
                var projection = *(Projection*)frame->layers[index];
                projection.flags |= BlendSourceAlpha;

                Frame copy = *frame;
                IntPtr* layers = stackalloc IntPtr[(int)frame->count + 1];
                layers[0] = (IntPtr)(&underlay);
                for (int i = 0; i < frame->count; i++)
                    layers[i + 1] = i == index ? (IntPtr)(&projection) : frame->layers[i];
                copy.layers = layers;
                copy.count++;
                int result = _nextEndFrame(session, &copy);
                // Horizon recentering can invalidate a single frame. Return the real
                // result to Unity and wait for a fresh projection on the next frame.
                // A new underlay must succeed before it can request another rebuild.
                if (result == ErrorHandleInvalid && _acceptedFrame && !_invalidHandlePending)
                {
                    _invalidHandlePending = true;
                }
                else if (result < 0)
                {
                    Fail($"xrEndFrame rejected passthrough ({result})",
                        rebuild: result == ErrorHandleInvalid && _invalidHandlePending);
                }
                else if (result == 0 && (!_acceptedFrame || _invalidHandlePending))
                {
                    _onAccepted?.Invoke(_invalidHandlePending);
                    _acceptedFrame = true;
                    _invalidHandlePending = false;
                }
                return result;
            }
        }

        private static void Fail(string message, bool rebuild = false)
        {
            _active = false;
            _onError?.Invoke(message, rebuild);
        }
    }
}
