using System;
using System.Collections.Generic;

namespace DiscoYTMusic
{
    /// <summary>The self-check of the YouTube Music page: the controls the mod relies on are there.</summary>
    internal sealed partial class YtPlayer
    {
        /// <summary>Self-check result: essential page controls that are missing (the mod turns itself off).</summary>
        public volatile string DiagError;

        /// <summary>Self-check result: optional page controls that are missing.</summary>
        public volatile string DiagWarning;

        private DateTime diagAt = DateTime.MaxValue;
        private bool diagRetried;
        private volatile string loggedPageVersion;

        /// <summary>YouTube Music's page version (from the self-check), or null.</summary>
        public string PageVersion => loggedPageVersion;

        /// <summary>
        /// Self-check, shortly after a playlist opens: the page controls the mod relies on must exist. Retried once,
        /// since the page may still be building.
        /// </summary>
        private void RunDiagnostics()
        {
            diagAt = DateTime.MaxValue;
            object report = Json.Parse(page.Evaluate(PlayerScripts.DiagJs));
            var missing = Strings(Json.Get(report, "missing"));
            var optional = Strings(Json.Get(report, "optional"));
            var notes = Strings(Json.Get(report, "notes"));
            if (missing.Count > 0 && !diagRetried)
            {
                diagRetried = true;
                diagAt = DateTime.UtcNow.AddSeconds(5);
                return;
            }
            DiagWarning = optional.Count > 0 ? string.Join(", ", optional.ToArray()) : null;
            string version = Json.Str(report, "version");
            if (!string.IsNullOrEmpty(version) && version != loggedPageVersion)
            {
                loggedPageVersion = version;
                log("YouTube Music page version " + version + ".");
            }
            if (missing.Count > 0)
            {
                DiagError = string.Join(", ", missing.ToArray());
                logWarn("Self-check failed: missing " + string.Join(", ", missing.ToArray()));
            }
            else
            {
                try { log("Audio capture: " + page.Evaluate(PlayerScripts.CaptureModeJs)); } catch { }
                log("Self-check OK" + (optional.Count > 0 ? " (optional missing: " + string.Join(", ", optional.ToArray()) + ")" : "") + ".");
                if (notes.Count > 0) log("Self-check notes (each has its own way round): not found " + string.Join(", ", notes.ToArray()) + ".");
            }
        }

        private static List<string> Strings(object array)
        {
            var list = new List<string>();
            foreach (var item in Json.Arr(array) ?? new List<object>()) list.Add(item as string);
            return list;
        }
    }
}
