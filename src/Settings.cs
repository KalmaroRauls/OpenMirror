using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace OpenMirror
{
    /// <summary>
    /// User preferences that outlive a run: the compact toolbar's button set, whether those
    /// buttons draw as icons, and whether minimising pops the mirror into its own window.
    /// Stored as plain JSON next to the exe, with the same JavaScriptSerializer
    /// approach the wireless address uses, so the app keeps its zero-package promise.
    /// </summary>
    internal sealed class AppSettings
    {
        /// <summary>Ids of the actions that stay visible in compact view.</summary>
        public List<string> Compact = new List<string>();

        /// <summary>Draw the compact buttons as icons instead of text.</summary>
        public bool Icons = true;

        /// <summary>
        /// Move the mirror into its own window when OpenMirror is minimised, so the phone stays
        /// visible. Off by default: the pop-out is opt-in rather than a surprise.
        /// </summary>
        public bool PopOutOnMinimize = false;

        /// <summary>
        /// When true, the phone's pop-up keyboard stays hidden while you type from the PC.
        /// It starts on, so the phone keyboard does not pop up and cover the screen.
        /// </summary>
        public bool HideKeyboard = true;

        /// <summary>What a fresh install (or an unreadable file) gets.</summary>
        public static AppSettings Defaults()
        {
            AppSettings s = new AppSettings();
            s.Compact = new List<string>(new string[]
            {
                "back", "home", "recents", "screenshot", "popout", "fullscreen"
            });
            s.Icons = true;
            s.PopOutOnMinimize = false;
            s.HideKeyboard = true;
            return s;
        }
    }

    internal static class SettingsStore
    {
        private static string FilePath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");
        }

        public static AppSettings Load()
        {
            try
            {
                string path = FilePath();
                if (!File.Exists(path)) { return AppSettings.Defaults(); }
                JavaScriptSerializer ser = new JavaScriptSerializer();
                AppSettings s = ser.Deserialize<AppSettings>(File.ReadAllText(path));
                if (s == null) { return AppSettings.Defaults(); }
                // An empty list is a legitimate choice (only the always-on buttons), so
                // only a missing list falls back to the defaults.
                if (s.Compact == null) { s.Compact = AppSettings.Defaults().Compact; }
                return s;
            }
            catch { return AppSettings.Defaults(); }
        }

        public static void Save(AppSettings settings)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText(FilePath(), ser.Serialize(settings));
            }
            catch { }
        }
    }
}
