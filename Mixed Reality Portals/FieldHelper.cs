using HarmonyLib;

namespace MixedRealityPortals
{
    // Only needed when setting up and restoring Beat Saber's effects and pause controls.
    internal static class FieldHelper
    {
        internal static bool TryGet<T>(object target, string name, out T value)
        {
            if (AccessTools.Field(target.GetType(), name)?.GetValue(target) is T fieldValue)
            {
                value = fieldValue;
                return true;
            }
            value = default;
            return false;
        }

        internal static bool Set(object target, string name, object value)
        {
            var field = AccessTools.Field(target.GetType(), name);
            if (field == null)
            {
                Plugin.Log.Warn($"Could not find {target.GetType().Name}.{name}.");
                return false;
            }
            field.SetValue(target, value);
            return true;
        }
    }
}
