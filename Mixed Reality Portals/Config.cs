using IPA.Config.Stores;
using IPA.Config.Stores.Attributes;
using IPA.Config.Stores.Converters;
using System;
using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo(GeneratedStore.AssemblyVisibilityTarget)]
namespace MixedRealityPortals
{
    internal class Config
    {
        public static Config Instance { get; set; }
        public virtual bool EnablePlugin { get; set; } = true;

        // Mixed reality. The gameplay shape is independent of the menu style and the compositor.

        public virtual bool EnableMixedRealityMenus { get; set; } = false;
        public virtual bool EnableMixedRealityStandard { get; set; } = false;
        public virtual bool EnableMixedReality360 { get; set; } = false;

        // Composite the native alpha channel over green in the desktop mirror for OBS.
        public virtual bool MixedRealityDesktopGreenScreen { get; set; } = false;

        public enum PortalShape { Round, Rectangular, FullPassthrough }

        [UseConverter(typeof(EnumConverter<PortalShape>))]
        public virtual PortalShape MixedRealityPortalShape { get; set; } = PortalShape.Round;

        // Stage effects in native and full chroma gameplay passthrough.
        public virtual bool MixedRealityShowLasers { get; set; } = true;
        public virtual bool MixedRealityShowRings { get; set; } = true;

        public virtual float MixedRealityRoundDiameter { get; set; } = 3.5f;
        public virtual float MixedRealityRectWidth { get; set; } = 3.8f;
        public virtual float MixedRealityRectHeight { get; set; } = 3.1f;

        public virtual float MixedReality360Diameter { get; set; } = 10f; // set to 0 to turn off

        public virtual float MixedReality360CeilingHeight { get; set; } = 3.5f; // set to 0 to turn off

        public enum MixedRealityMenuModeType
        {
            Style1,
            Style2,
            Style3
        }
        public virtual MixedRealityMenuModeType MixedRealityMenuStyle { get; set; } = MixedRealityMenuModeType.Style1;

        public virtual float MixedRealityMenuZOffset { get; set; } = 0.3f;

        public virtual float MixedRealityGamePlayRoundZOffset { get; set; } = 3.0f;
        public virtual float MixedRealityGamePlayRectZOffset { get; set; } = 3.0f;

        public virtual float MixedRealityRoundYOffset { get; set; } = .2f; //meters - for centering passthrough portal. use player height 1.8f
        public virtual float MixedRealityRectYOffset { get; set; } = 0f; //meters - for centering passthrough portal. use player height 1.8f

        public virtual VirtualDesktopColor MixedRealityGreenScreenColor { get; set; } = new VirtualDesktopColor
        {
            r = 0,
            g = 255,
            b = 0
        };

        public virtual float MixedRealityColorMultiplier { get; set; } = 1f;

        // Virtual Camera and Real Camera Alignment Grid for Mixed Reality Setup

        public virtual bool EnableCameraAlignmentGrid1 { get; set; } = false;

        public virtual SerializableVector3 CameraAlignmentGrid1OriginFeet { get; set; } = new SerializableVector3(0f, 0f, 0f);

        public virtual bool EnableCameraAlignmentGrid2 { get; set; } = false;

        public virtual SerializableVector3 CameraAlignmentGrid2OriginFeet { get; set; } = new SerializableVector3(0f, 0f, -3f);

        public virtual bool EnableCameraAlignmentVerticalMarkerSet1 { get; set; } = false;
        public virtual SerializableVector3 CameraAlignmentVerticalMarkerSet1OriginFeet { get; set; } = new SerializableVector3(-3f, 0f, 0f);

        public virtual bool EnableCameraAlignmentVerticalMarkerSet2 { get; set; } = false;
        public virtual SerializableVector3 CameraAlignmentVerticalMarkerSet2OriginFeet { get; set; } = new SerializableVector3(0, 0f, -3f);

        public virtual bool EnableCameraAlignmentVerticalMarkerSet3 { get; set; } = false;
        public virtual SerializableVector3 CameraAlignmentVerticalMarkerSet3OriginFeet { get; set; } = new SerializableVector3(3f, 0f, -3f);

        public virtual bool CameraAlignmentGridDisplayLines { get; set; } = true;

        public virtual float CameraAlignmentMarkerDiameterFeet { get; set; } = 0.02f;

        public virtual float CameraAlignmentGridUnitSizeFeet { get; set; } = 3f;

    }

    public class VirtualDesktopColor
    {
        public int r { get; set; } = 0;
        public int g { get; set; } = 255;
        public int b { get; set; } = 0;

        /// <summary>
        /// multiplier will brighten color only (not change hue). Can make HDR brightness levels.
        /// For example unity (0,1,0) is full green green. but (0,2,0) is HDR green and will remove some shadows
        /// </summary>
        /// <param name="alpha"></param>
        /// <param name="multiplier"></param>
        /// <returns></returns>
        public Color ToUnityColor(float alpha = 1f, float multiplier = 1f)
        {
            return new Color(
                Mathf.Clamp(r, 0, 255) / 255f * multiplier,
                Mathf.Clamp(g, 0, 255) / 255f * multiplier,
                Mathf.Clamp(b, 0, 255) / 255f * multiplier,
                alpha);
        }
    }
    [Serializable]
    public struct SerializableVector3
    {
        public float x;
        public float y;
        public float z;

        public SerializableVector3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public Vector3 ToMeters()
        {
            return new Vector3(x, y, z);
        }

        public Vector3 ToMetersFromFeet()
        {
            return new Vector3(x * 0.3048f, y * 0.3048f, z * 0.3048f);
        }

        public static SerializableVector3 FromVector3(Vector3 v)
        {
            return new SerializableVector3(v.x, v.y, v.z);
        }

        public static SerializableVector3 Zero => new SerializableVector3(0f, 0f, 0f);
    }
}
