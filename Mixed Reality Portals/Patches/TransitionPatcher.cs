using HarmonyLib;
using System.Collections.Generic;
using System.Reflection;

namespace MixedRealityPortals.Patches
{
    // Same transition as AutoBS. Read the user's characteristic before any map conversions.
    [HarmonyPatch(typeof(MenuTransitionsHelper))]
    public class TransitionPatcher
    {
        public static string SelectedSerializedName { get; private set; }

        // 1.40.8 has two independent entry points (with and without IBeatmapLevelData).
        // Both have the same in BeatmapKey argument. 1.44.1 and 1.47.0 each have one matching method.
        [HarmonyTargetMethods]
        static IEnumerable<MethodBase> TargetMethods()
        {
            var keyType = typeof(BeatmapKey).MakeByRefType();
            foreach (var method in AccessTools.GetDeclaredMethods(typeof(MenuTransitionsHelper)))
            {
                if (method.Name != nameof(MenuTransitionsHelper.StartStandardLevel)) continue;
                var args = method.GetParameters();
                if (args.Length > 1 && args[1].Name == "beatmapKey" && args[1].ParameterType == keyType)
                    yield return method;
            }
        }
        [HarmonyPriority(Priority.First)]
        static void Prefix(in BeatmapKey beatmapKey)
        {
#if BS1470
            SelectedSerializedName = beatmapKey.characteristic.SerializedName();
#else
            SelectedSerializedName = beatmapKey.beatmapCharacteristic?.serializedName;
#endif
        }
    }
}
