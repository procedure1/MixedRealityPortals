using BeatSaberMarkupLanguage.Attributes;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;

namespace MixedRealityPortals.UI
{
    // A BSML tab binds directly to this view model. No extra GameObject or polling.
    public class GameplaySetupView : INotifyPropertyChanged
    {
        private const string OnColor = "#dddddd";
        private const string OffColor = "#444444";
        public event PropertyChangedEventHandler PropertyChanged;

        private void SafeNotify([CallerMemberName] string propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        [UIValue("LegacyPortalsActive")]
        public bool LegacyPortalsActive => Plugin.LegacyPortalsActive;

        [UIValue("PassthroughStatus")]
        public string PassthroughStatus
        {
            get
            {
                if (LegacyPortalsActive || !EnablePlugin || (!EnableMixedRealityMenus && !EnablerMixedRealityGameplayControls))
                    return "Passthrough is off";

                // Use the actual menu portal, even when OBS is compositing green on the desktop.
                if (EnableMixedRealityMenus)
                {
                    var controller = MixedRealityController.Instance;
                    if (controller == null || !controller.HasMenuPortal)
                        return "Waiting for the menu portal";
                    return controller.HasNativeMenuPortal
                        ? "Using native XR passthrough"
                        : "Using green screen passthrough";
                }

                // A gameplay-only configuration has no active underlay while in the menu.
                return MixedRealityNativePassthrough.Available
                    ? "Native XR passthrough available for gameplay"
                    : "Green screen passthrough for gameplay";
            }
        }

        internal void RefreshPassthroughStatus() => SafeNotify(nameof(PassthroughStatus));

        [UIValue("EnablePlugin")]
        public bool EnablePlugin
        {
            get => Config.Instance.EnablePlugin;
            set
            {
                if (EnablePlugin == value) return;
                Config.Instance.EnablePlugin = value;
                SafeNotify();
                UpdateMixedRealityPortalsUI();
                MixedRealityController.Instance?.RefreshMixedRealityState();
            }
        }

        public string DistanceFormatterFloat(float value) => $"{value:F1}m";

        // Gameplay choices apply on the next song. Avoid rebuilding a live menu portal for those changes.
        [UIValue("MixedRealityDesktopGreenScreen")]
        public bool MixedRealityDesktopGreenScreen
        {
            get => Config.Instance.MixedRealityDesktopGreenScreen;
            set
            {
                Config.Instance.MixedRealityDesktopGreenScreen = value;
                MixedRealityNativePassthrough.RefreshDesktopMirror();
            }
        }
        [UIValue("EnableMixedRealityMenus")]
        public bool EnableMixedRealityMenus
        {
            get => Config.Instance.EnableMixedRealityMenus;
            set
            {
                if (EnableMixedRealityMenus == value) return;
                Config.Instance.EnableMixedRealityMenus = value;
                UpdateMixedRealityPortalsUI();
                MixedRealityController.Instance?.RefreshMixedRealityState();
            }
        }

        [UIValue("EnableMixedRealityStandard")]
        public bool EnableMixedRealityStandard
        {
            get => Config.Instance.EnableMixedRealityStandard;
            set
            {
                if (EnableMixedRealityStandard == value) return;
                Config.Instance.EnableMixedRealityStandard = value;
                UpdateMixedRealityPortalsUI();
            }
        }

        [UIValue("EnableMixedReality360")]
        public bool EnableMixedReality360
        {
            get => Config.Instance.EnableMixedReality360;
            set
            {
                if (EnableMixedReality360 == value) return;
                Config.Instance.EnableMixedReality360 = value;
                UpdateMixedRealityPortalsUI();
            }
        }

        [UIValue("EnablerMixedRealitySection")]
        public bool EnablerMixedRealitySection => Config.Instance.EnablePlugin;

        [UIValue("EnablerMixedRealityMenusControls")]
        public bool EnablerMixedRealityMenusControls => EnablerMixedRealitySection && EnableMixedRealityMenus;

        [UIValue("EnablerMixedRealityGameplayControls")]
        public bool EnablerMixedRealityGameplayControls =>
            EnablerMixedRealitySection && (EnableMixedRealityStandard || EnableMixedReality360);

        [UIValue("EnablerMixedReality360Controls")]
        public bool EnablerMixedReality360Controls =>
            EnablerMixedRealitySection && EnableMixedReality360 && !ShowFullPassthroughSettings;

        [UIValue("FontColorMixedRealityMenus")]
        public string FontColorMixedRealityMenus => EnablerMixedRealityMenusControls ? OnColor : OffColor;

        [UIValue("FontColorMixedRealityStandard")]
        public string FontColorMixedRealityStandard => EnablerMixedRealitySection && EnableMixedRealityStandard ? OnColor : OffColor;

        [UIValue("FontColorMixedReality360")]
        public string FontColorMixedReality360 => EnablerMixedRealitySection && EnableMixedReality360 ? OnColor : OffColor;

        [UIValue("FontColorMixedRealityPortals")]
        public string FontColorMixedRealityPortals => EnablerMixedRealityGameplayControls ? OnColor : OffColor;

        private const string Round = "Round";
        private const string Rectangular = "Rectangular";
        private const string FullPassthrough = "Full Passthrough";

        [UIValue("available-portal-shapes")]
        private readonly List<object> _portalShapes = new List<object> { Round, Rectangular, FullPassthrough };

        [UIValue("MixedRealityPortalShape")]
        public string MixedRealityPortalShape
        {
            get => Config.Instance.MixedRealityPortalShape == Config.PortalShape.FullPassthrough ? FullPassthrough :
                   Config.Instance.MixedRealityPortalShape == Config.PortalShape.Rectangular ? Rectangular : Round;
            set
            {
                if (value == MixedRealityPortalShape || !_portalShapes.Contains(value)) return;
                Config.Instance.MixedRealityPortalShape = value == FullPassthrough ? Config.PortalShape.FullPassthrough :
                    value == Rectangular ? Config.PortalShape.Rectangular : Config.PortalShape.Round;
                NotifyGameplayShape();
            }
        }

        // Glass Desert uses its own circular floor and ceiling in either portal mode.
        [UIValue("ShowRoundPortalSettings")]
        public bool ShowRoundPortalSettings =>
            EnablerMixedRealityGameplayControls && Config.Instance.MixedRealityPortalShape == Config.PortalShape.Round;

        [UIValue("ShowRectPortalSettings")]
        public bool ShowRectPortalSettings =>
            EnablerMixedRealityGameplayControls && Config.Instance.MixedRealityPortalShape == Config.PortalShape.Rectangular;

        [UIValue("ShowFullPassthroughSettings")]
        public bool ShowFullPassthroughSettings =>
            EnablerMixedRealityGameplayControls && Config.Instance.MixedRealityPortalShape == Config.PortalShape.FullPassthrough;

        [UIValue("FontColorFullPassthrough")]
        public string FontColorFullPassthrough => ShowFullPassthroughSettings ? OnColor : OffColor;

        [UIValue("MixedRealityShowLasers")]
        public bool MixedRealityShowLasers
        {
            get => Config.Instance.MixedRealityShowLasers;
            set => Config.Instance.MixedRealityShowLasers = value;
        }

        [UIValue("MixedRealityShowRings")]
        public bool MixedRealityShowRings
        {
            get => Config.Instance.MixedRealityShowRings;
            set => Config.Instance.MixedRealityShowRings = value;
        }

        private void NotifyGameplayShape()
        {
            SafeNotify(nameof(MixedRealityPortalShape));
            SafeNotify(nameof(ShowRoundPortalSettings));
            SafeNotify(nameof(ShowRectPortalSettings));
            SafeNotify(nameof(EnablerMixedReality360Controls));
            SafeNotify(nameof(ShowFullPassthroughSettings));
            SafeNotify(nameof(FontColorFullPassthrough));
        }

        [UIValue("MixedRealityRoundDiameter")]
        public float MixedRealityRoundDiameter
        {
            get => Config.Instance.MixedRealityRoundDiameter;
            set => Config.Instance.MixedRealityRoundDiameter = value;
        }

        [UIValue("MixedRealityRectWidth")]
        public float MixedRealityRectWidth
        {
            get => Config.Instance.MixedRealityRectWidth;
            set => Config.Instance.MixedRealityRectWidth = value;
        }

        [UIValue("MixedRealityRectHeight")]
        public float MixedRealityRectHeight
        {
            get => Config.Instance.MixedRealityRectHeight;
            set => Config.Instance.MixedRealityRectHeight = value;
        }

        [UIValue("MixedReality360Diameter")]
        public float MixedReality360Diameter
        {
            get => Config.Instance.MixedReality360Diameter;
            set => Config.Instance.MixedReality360Diameter = value;
        }
        [UIValue("MixedReality360CeilingHeight")]
        public float MixedReality360CeilingHeight
        {
            get => Config.Instance.MixedReality360CeilingHeight;
            set => Config.Instance.MixedReality360CeilingHeight = value;
        }

        private readonly Dictionary<Config.MixedRealityMenuModeType, string> _mixedRealityMenuStyleLabels =
            new Dictionary<Config.MixedRealityMenuModeType, string>
        {
            { Config.MixedRealityMenuModeType.Style1, "Style 1" },
            { Config.MixedRealityMenuModeType.Style2, "Style 2" },
            { Config.MixedRealityMenuModeType.Style3, "Style 3" }
        };

        [UIValue("MixedRealityMenuStyleChoices")]
        public List<object> MixedRealityMenuStyleChoices { get; } = new List<object> { "Style 1", "Style 2", "Style 3" };

        [UIValue("MixedRealityMenuStyle")]
        public string MixedRealityMenuStyle
        {
            get
            {
                if (!_mixedRealityMenuStyleLabels.TryGetValue(Config.Instance.MixedRealityMenuStyle, out var label))
                {
                    Config.Instance.MixedRealityMenuStyle = Config.MixedRealityMenuModeType.Style1;
                    return _mixedRealityMenuStyleLabels[Config.MixedRealityMenuModeType.Style1];
                }

                return label;
            }
            set
            {
                if (_mixedRealityMenuStyleLabels.ContainsValue(value))
                {
                    var mode = _mixedRealityMenuStyleLabels.First(kv => kv.Value == value).Key;
                    if (Config.Instance.MixedRealityMenuStyle == mode) return;
                    Config.Instance.MixedRealityMenuStyle = mode;
                    SafeNotify(nameof(MixedRealityMenuStyle));

                    MixedRealityController.Instance?.RefreshMixedRealityState();
                }
            }
        }

        [UIValue("MixedRealityMenuZOffset")]
        public float MixedRealityMenuZOffset
        {
            get => Config.Instance.MixedRealityMenuZOffset;
            set => Config.Instance.MixedRealityMenuZOffset = value;
        }

        [UIValue("MixedRealityGamePlayRoundZOffset")]
        public float MixedRealityGamePlayRoundZOffset
        {
            get => Config.Instance.MixedRealityGamePlayRoundZOffset;
            set => Config.Instance.MixedRealityGamePlayRoundZOffset = value;
        }

        [UIValue("MixedRealityGamePlayRectZOffset")]
        public float MixedRealityGamePlayRectZOffset
        {
            get => Config.Instance.MixedRealityGamePlayRectZOffset;
            set => Config.Instance.MixedRealityGamePlayRectZOffset = value;
        }

        [UIValue("MixedRealityRoundYOffset")]
        public float MixedRealityRoundYOffset
        {
            get => Config.Instance.MixedRealityRoundYOffset;
            set => Config.Instance.MixedRealityRoundYOffset = value;
        }

        [UIValue("MixedRealityRectYOffset")]
        public float MixedRealityRectYOffset
        {
            get => Config.Instance.MixedRealityRectYOffset;
            set => Config.Instance.MixedRealityRectYOffset = value;
        }

        private void UpdateMixedRealityPortalsUI()
        {
            RefreshPassthroughStatus();
            SafeNotify(nameof(MixedRealityDesktopGreenScreen));
            SafeNotify(nameof(MixedRealityShowLasers));
            SafeNotify(nameof(MixedRealityShowRings));
            SafeNotify(nameof(EnableMixedRealityMenus));
            SafeNotify(nameof(EnableMixedRealityStandard));
            SafeNotify(nameof(EnableMixedReality360));

            SafeNotify(nameof(EnablerMixedRealitySection));
            SafeNotify(nameof(EnablerMixedRealityMenusControls));
            SafeNotify(nameof(EnablerMixedRealityGameplayControls));
            NotifyGameplayShape();

            SafeNotify(nameof(FontColorMixedRealityMenus));
            SafeNotify(nameof(FontColorMixedRealityStandard));
            SafeNotify(nameof(FontColorMixedReality360));
            SafeNotify(nameof(FontColorMixedRealityPortals));

            SafeNotify(nameof(MixedRealityRoundDiameter));
            SafeNotify(nameof(MixedRealityRectWidth));
            SafeNotify(nameof(MixedRealityRectHeight));
            SafeNotify(nameof(MixedReality360Diameter));
            SafeNotify(nameof(MixedReality360CeilingHeight));
            SafeNotify(nameof(MixedRealityMenuZOffset));
            SafeNotify(nameof(MixedRealityGamePlayRoundZOffset));
            SafeNotify(nameof(MixedRealityGamePlayRectZOffset));
            SafeNotify(nameof(MixedRealityRoundYOffset));
            SafeNotify(nameof(MixedRealityRectYOffset));
            SafeNotify(nameof(MixedRealityMenuStyle));
            SafeNotify(nameof(MixedRealityMenuStyleChoices));
        }
    }
}
