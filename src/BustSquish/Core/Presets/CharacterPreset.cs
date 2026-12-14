using System.Collections.Generic;
using BustSquish.Core;

namespace BustSquish.Presets
{
    /// <summary>One character's preset for one body area (breasts, butt or thighs): the preset's name (a label) and the
    /// character's own values, both saved with the scene and card. Without a preset (<see cref="Has"/> false) the character
    /// uses the global config values of that area. The values are the character's: a preset changed or deleted later, or
    /// missing on another PC, does not change them.</summary>
    public sealed class CharacterPreset
    {
        public const string KeyName = "preset";

        public CharacterPreset() : this(AreaKind.Breasts) { }

        public CharacterPreset(AreaKind kind)
        {
            Kind = kind;
            Shape = BreastShape.StandardFor(kind);
        }

        /// <summary>The area the preset is for.</summary>
        public readonly AreaKind Kind;

        /// <summary>The saved keys' prefix: none for the breasts (as before 0.3.3), "butt." and "thighs." for the others.</summary>
        public string Prefix => KeyPrefix(Kind);
        public static string KeyPrefix(AreaKind kind) => kind == AreaKind.Butt ? "butt." : kind == AreaKind.Thighs ? "thighs." : "";

        /// <summary>The preset's name; null: no preset.</summary>
        public string? Name;
        /// <summary>The character's values (meaningful when <see cref="Has"/>; only the area's own, see
        /// <see cref="BreastShape.Fields"/>).</summary>
        public BreastShape Shape;

        public bool Has => Name != null;

        /// <summary>Takes a preset's name and copies its values.</summary>
        /// <returns>False (nothing changes) when the store does not know the name.</returns>
        public bool Apply(string name, PresetStore store)
        {
            if (!store.TryArea(Kind, name, out var s)) return false;
            Name = name; Shape = s;
            return true;
        }

        public void Clear() { Name = null; Shape = BreastShape.StandardFor(Kind); }

        /// <summary>Whether BustSquish works on the character: the preset's on/off, else the character's own switch.</summary>
        public bool EffectiveOn(bool enabled) => Has ? Shape.On : enabled;

        /// <summary>Back to the global settings; the on/off shown so far moves to the character's own switch.</summary>
        public void ClearKeepingOn(ref bool enabled)
        {
            enabled = EffectiveOn(enabled);
            Clear();
        }

        /// <summary>The preset for new characters: like <see cref="Apply"/>, but a card saved with BustSquish off stays off
        /// (breasts; the other areas have no on/off of their own).</summary>
        public bool ApplyForNew(string name, PresetStore store, bool cardOn)
        {
            if (!Apply(name, store)) return false;
            if (!cardOn && Kind == AreaKind.Breasts) { var s = Shape; s.On = false; Shape = s; }
            return true;
        }

        /// <summary>Frames around a character's reload in which a scene load or import means the character came with it.</summary>
        public const int SceneWindow = 10;

        /// <summary>Whether a character reloaded in <paramref name="reloadFrame"/> came with a loaded or imported scene
        /// (whichever was raised first, the load or the reload) rather than being added.</summary>
        public static bool CameWithScene(int reloadFrame, int lastLoadFrame, bool loadingAtReload) =>
            loadingAtReload || System.Math.Abs(reloadFrame - lastLoadFrame) <= SceneWindow;

        /// <summary>Whether the values differ from the named preset's. False when the store does not know the name (a
        /// preset from another PC, or deleted): there is nothing to compare with.</summary>
        public bool Changed(PresetStore store) => Has && store.TryArea(Kind, Name, out var s) && !s.SameAs(Shape, Kind);

        public void Write(IDictionary<string, object> d)
        {
            if (!Has) return;
            d[Prefix + KeyName] = Name!;
            Shape.Write(d, Kind, Prefix);
        }

        /// <summary>Reads what <see cref="Write"/> stored; no name: no preset.</summary>
        public void Read(IDictionary<string, object>? d)
        {
            if (d != null && d.TryGetValue(Prefix + KeyName, out var n) && n is string name && name.Length > 0)
            {
                Name = name;
                BreastShape.TryRead(d, Kind, Prefix, out Shape);
            }
            else Clear();
        }
    }
}
