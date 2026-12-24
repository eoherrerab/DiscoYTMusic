using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace DiscoYTMusic
{
    /// <summary>
    /// Translations. The mod follows the game's language (I2 Localization's current language). Each language has a
    /// lang/&lt;code&gt;.lang file embedded in the DLL, with one <c>Key = text</c> per line (<c>\n</c> for a line break).
    /// Missing keys fall back to the English text in Text.cs.
    /// </summary>
    internal static partial class Text
    {
        /// <summary>The game's language names (SettingsManager.SetLanguage) and the matching file.</summary>
        private static readonly Dictionary<string, string> Files = new Dictionary<string, string>
        {
            { "English", null },
            { "Polish", "pl" },
            { "Chinese (Simplified)", "zh-Hans" },
            { "Chinese (Traditional)", "zh-Hant" },
            { "French", "fr" },
            { "Italian", "it" },
            { "German", "de" },
            { "Spanish", "es" },
            { "Korean", "ko" },
            { "Russian", "ru" },
            { "Turkish", "tr" },
            { "Japanese", "ja" },
            { "Portugese (Brazil)", "pt-BR" }, // spelled like this in the game's settings code...
            { "Portuguese (Brazil)", "pt-BR" }, // ...and like this in I2 Localization
        };

        /// <summary>Translation file for a language: by name, else by its code (es, pt-BR, zh-TW...); null = English.</summary>
        private static string FileFor(string name, string code)
        {
            if (Files.TryGetValue(name, out var file)) return file;
            code = (code ?? "").ToLowerInvariant();
            if (code.StartsWith("zh")) return code.Contains("tw") || code.Contains("hk") || code.Contains("hant") ? "zh-Hant" : "zh-Hans";
            if (code.StartsWith("pt")) return "pt-BR";
            if (code.Length >= 2 && code != "en" && !code.StartsWith("en-")) return code.Substring(0, 2);
            return null;
        }

        // Replaced as a whole when the language changes, so the player's worker thread can read it safely.
        private static volatile Dictionary<string, string> table;

        /// <summary>The game language the texts are in.</summary>
        internal static string Language { get; private set; } = "English";

        /// <summary>Raised (on the game thread) after the language changed.</summary>
        internal static event Action Changed;

        private static volatile string file; // null: English

        /// <summary>A date and time as people of the game's language write it, e.g. "12 Dec 2026 18:34:32".</summary>
        internal static string DateTime(System.DateTime local)
        {
            System.Globalization.CultureInfo culture;
            try { culture = new System.Globalization.CultureInfo(file ?? "en-GB"); }
            catch { culture = System.Globalization.CultureInfo.InvariantCulture; }
            string month = culture.DateTimeFormat.GetAbbreviatedMonthName(local.Month).TrimEnd('.');
            if (month.Length > 0 && char.IsLower(month[0])) month = char.ToUpper(month[0], culture) + month.Substring(1);
            bool eastAsian = file == "ja" || file == "ko" || file == "zh-Hans" || file == "zh-Hant";
            return eastAsian
                ? local.ToString("yyyy/MM/dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)
                : local.Day + " " + month + " " + local.Year + " " + local.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string T(string key, string english)
        {
            var current = table;
            return current != null && current.TryGetValue(key, out var text) ? text : english;
        }

        /// <summary>Switches to the game's language if it changed. Call from the game thread.</summary>
        internal static void FollowGameLanguage(string gameLanguage, string languageCode)
        {
            if (string.IsNullOrEmpty(gameLanguage) || gameLanguage == Language) return;
            Language = gameLanguage;
            file = FileFor(gameLanguage, languageCode);
            table = file != null ? Load(file) : null;
            Plugin.LogInfo("Language: " + gameLanguage + (table != null ? " (" + table.Count + " texts)" : ""));
            try { Changed?.Invoke(); }
            catch (Exception e) { Plugin.Log.LogWarning("Could not switch the mod's language: " + e); }
        }

        private static Dictionary<string, string> Load(string file)
        {
            var result = new Dictionary<string, string>();
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DiscoYTMusic.lang." + file + ".lang"))
            {
                if (stream == null)
                {
                    Plugin.Log.LogWarning("No translation for " + file + "; using English.");
                    return null;
                }
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.Length == 0 || line[0] == '#') continue;
                        int equals = line.IndexOf(" = ", StringComparison.Ordinal);
                        if (equals <= 0) continue;
                        result[line.Substring(0, equals).Trim()] = line.Substring(equals + 3).Replace("\\n", "\n");
                    }
                }
            }
            return result;
        }
    }
}
