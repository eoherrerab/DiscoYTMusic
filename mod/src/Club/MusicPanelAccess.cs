using HarmonyLib;

namespace DiscoYTMusic
{
    /// <summary>The game's music widget (<see cref="MusicPanel"/>): reads its private fields and calls its private methods.</summary>
    internal static class MusicPanelAccess
    {
        /// <summary>A private field of the widget (null if missing or of another type).</summary>
        public static T Get<T>(MusicPanel panel, string field) where T : class =>
            panel == null ? null : AccessTools.Field(typeof(MusicPanel), field)?.GetValue(panel) as T;

        /// <summary>Calls a private method of the widget.</summary>
        public static object Call(MusicPanel panel, string method, params object[] args) =>
            AccessTools.Method(typeof(MusicPanel), method).Invoke(panel, args);
    }
}
