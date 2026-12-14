using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using BustSquish.Presets;
using BustSquish.Unity.Ui;

namespace BustSquish.Unity
{
    /// <summary>The Settings tab's "Settings presets" card: every config value (the window's position aside) saved under
    /// a name and loaded again; "Defaults" puts them all back to the plugin's defaults.</summary>
    internal static class SettingsPresetCard
    {
        private const string CustomLabel = "Custom";
        private static bool _naming;
        private static string _name = "";
        private static string _message = "";
        private static int _matchFrame = -1;
        private static string? _match;

        /// <summary>The config entries a settings preset holds: all but the given sections (the window's).</summary>
        private static IEnumerable<KeyValuePair<string, ConfigEntryBase>> Entries(ConfigFile cfg, string skipSection) =>
            cfg.Where(kv => kv.Key.Section != skipSection).Select(kv => new KeyValuePair<string, ConfigEntryBase>(kv.Key.Section + "/" + kv.Key.Key, kv.Value));

        private static Dictionary<string, string> Capture(ConfigFile cfg, string skipSection) =>
            Entries(cfg, skipSection).ToDictionary(kv => kv.Key, kv => kv.Value.GetSerializedValue());

        private static string DefaultText(ConfigEntryBase e) => TomlTypeConverter.ConvertToString(e.DefaultValue, e.SettingType);

        /// <summary>The first preset the config matches (every value it holds equal), or null; worked out once a frame.</summary>
        private static string? Match(ConfigFile cfg, string skipSection)
        {
            if (UnityEngine.Time.frameCount == _matchFrame) return _match;
            _matchFrame = UnityEngine.Time.frameCount;
            var store = Plugin.Cfg.Presets;
            var now = Capture(cfg, skipSection);
            _match = null;
            if (Entries(cfg, skipSection).All(kv => now[kv.Key] == DefaultText(kv.Value))) _match = PresetStore.DefaultsName;
            else
                foreach (var n in store.SettingsNames)
                    if (store.TrySettings(n, out var v) && v.Count > 0 && v.All(kv => !now.TryGetValue(kv.Key, out var t) || t == kv.Value))
                    { _match = n; break; }
            return _match;
        }

        public static void Draw(Rows rows, ConfigFile cfg, string skipSection)
        {
            var store = Plugin.Cfg.Presets;
            rows.BeginCard("settings_presets", "Settings presets");
            var names = store.SettingsNames.ToList();
            string? match = Match(cfg, skipSection);
            var options = (match == null ? new[] { CustomLabel } : new string[0]).Concat(names).ToArray();
            int sel = match == null ? 0 : names.IndexOf(match);
            int pick = rows.Picker("Preset", "bs_settings_preset", options, sel,
                "All the settings below at once (General, Breasts, Butt, Thighs, What presses, Debug). Defaults: the plugin's " +
                "defaults. Custom: the settings match no preset. Characters' own presets (Character tab) stay as they are.");
            if (pick != sel && !(match == null && pick == 0))
            {
                _message = Load(names[pick - (match == null ? 1 : 0)], cfg, skipSection);
                _naming = false;
            }

            bool user = match != null && !PresetStore.IsShippedSettings(match);
            var labels = new List<string> { "Save as preset…" };
            if (user) labels.Add("Delete preset");
            int hit = rows.Buttons(labels.ToArray());
            string what = hit >= 0 ? labels[hit] : "";
            if (what == "Save as preset…") { _naming = !_naming; _name = user ? match! : ""; _message = ""; }
            else if (what == "Delete preset")
            {
                store.DeleteSettings(match!);
                Plugin.Cfg.SavePresets();
                _matchFrame = -1;
                _message = "Deleted \"" + match + "\". The settings stay as they are.";
            }
            if (_naming)
            {
                _name = rows.Field("Name", "bs_settings_preset_name", _name, "The preset's name. A preset of yours with this name is overwritten.");
                if (rows.Button("Save", primary: true))
                {
                    _message = SaveAs(_name, cfg, skipSection);
                    if (_message.StartsWith("Saved")) _naming = false;
                }
            }
            if (_message.Length > 0) rows.Paragraph(_message);
            rows.EndCard();
        }

        /// <summary>Sets every config value to the preset's (a value the preset does not hold stays), or all to their
        /// defaults for "Defaults"; saved once.</summary>
        public static string Load(string name, ConfigFile cfg, string skipSection)
        {
            bool defaults = PresetStore.IsShippedSettings(name);
            IReadOnlyDictionary<string, string> values = new Dictionary<string, string>();
            if (!defaults && !Plugin.Cfg.Presets.TrySettings(name, out values)) return "No settings preset \"" + name + "\".";
            bool save = cfg.SaveOnConfigSet;
            cfg.SaveOnConfigSet = false;
            try
            {
                foreach (var kv in Entries(cfg, skipSection).ToList())
                {
                    if (defaults) kv.Value.BoxedValue = kv.Value.DefaultValue;
                    else if (values.TryGetValue(kv.Key, out var text)) kv.Value.SetSerializedValue(text);
                }
            }
            finally { cfg.SaveOnConfigSet = save; }
            cfg.Save();
            _matchFrame = -1;
            Plugin.Log.LogInfo("settings: loaded the settings preset '" + name + "'");
            return "";
        }

        public static string SaveAs(string raw, ConfigFile cfg, string skipSection)
        {
            string name = PresetStore.CleanName(raw);
            var store = Plugin.Cfg.Presets;
            if (name.Length == 0) return "Type a name first.";
            if (PresetStore.IsShippedSettings(name)) return "\"" + name + "\" comes with BustSquish; pick another name.";
            store.SetSettings(name, Capture(cfg, skipSection));
            Plugin.Cfg.SavePresets();
            _matchFrame = -1;
            return "Saved as \"" + name + "\".";
        }
    }
}
