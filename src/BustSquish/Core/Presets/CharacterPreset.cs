using System.Collections.Generic;

namespace BustSquish.Presets
{
    /// <summary>One character's breast preset: the preset's name (a label) and the character's own values, both saved with
    /// the scene and card. Without a preset (<see cref="Has"/> false) the character uses the global config values. The
    /// values are the character's: a preset changed or deleted later, or missing on another PC, does not change them.</summary>
    public sealed class CharacterPreset
    {
        public const string KeyName = "preset";

        /// <summary>The preset's name; null: no preset.</summary>
        public string? Name;
        /// <summary>The character's values (meaningful when <see cref="Has"/>).</summary>
        public BreastShape Shape = BreastShape.Standard;

        public bool Has => Name != null;

        /// <summary>Takes a preset's name and copies its values.</summary>
        /// <returns>False (nothing changes) when the store does not know the name.</returns>
        public bool Apply(string name, PresetStore store)
        {
            if (!store.TryBreast(name, out var s)) return false;
            Name = name; Shape = s;
            return true;
        }

        public void Clear() { Name = null; Shape = BreastShape.Standard; }

        /// <summary>Whether the values differ from the named preset's. False when the store does not know the name (a
        /// preset from another PC, or deleted): there is nothing to compare with.</summary>
        public bool Changed(PresetStore store) => Has && store.TryBreast(Name, out var s) && !s.SameAs(Shape);

        public void Write(IDictionary<string, object> d)
        {
            if (!Has) return;
            d[KeyName] = Name!;
            Shape.Write(d);
        }

        /// <summary>Reads what <see cref="Write"/> stored; no name: no preset.</summary>
        public void Read(IDictionary<string, object>? d)
        {
            if (d != null && d.TryGetValue(KeyName, out var n) && n is string name && name.Length > 0)
            {
                Name = name;
                BreastShape.TryRead(d, out Shape);
            }
            else Clear();
        }
    }
}
