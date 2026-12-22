using MixedRealityPortals.Patches;

namespace MixedRealityPortals
{
    internal static class Utils
    {
        // Generated360Degree is a characteristic ID. It works without a reference to its creator.
        internal static bool IsRotationMap()
        {
            string characteristic = TransitionPatcher.SelectedSerializedName;
            return characteristic == "Generated360Degree" || characteristic == "360Degree" || characteristic == "90Degree";
        }

        internal static bool IsEnabledGameplayMixedReality() =>
            IsRotationMap() ? Config.Instance.EnableMixedReality360 : Config.Instance.EnableMixedRealityStandard;

        internal static bool IsMixedRealitySystemEnabled() =>
            Config.Instance.EnablePlugin && (IsEnabledGameplayMixedReality() || Config.Instance.EnableMixedRealityMenus);
    }
}
