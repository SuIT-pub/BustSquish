using System.Collections.Generic;

namespace BustSquish.Core
{
    /// <summary>A character's area switches in its scene/card data: keys "breasts", "butt" and "thighs", written only
    /// when off, so old data (and characters left as they are) has every area on. Under the character's main switch.</summary>
    public static class AreaSwitches
    {
        public const string BreastsKey = "breasts", ButtKey = "butt", ThighsKey = "thighs";

        public static AreaMask Load(IDictionary<string, object>? data)
        {
            var on = AreaMask.None;
            if (!Off(data, BreastsKey)) on |= AreaMask.Breasts;
            if (!Off(data, ButtKey)) on |= AreaMask.Butt;
            if (!Off(data, ThighsKey)) on |= AreaMask.Thighs;
            return on;
        }

        public static void Save(AreaMask on, IDictionary<string, object> data)
        {
            if ((on & AreaMask.Breasts) == 0) data[BreastsKey] = false;
            if ((on & AreaMask.Butt) == 0) data[ButtKey] = false;
            if ((on & AreaMask.Thighs) == 0) data[ThighsKey] = false;
        }

        public const string FinerKey = "finerMesh";

        /// <summary>The finer mesh over butt and thighs: on unless saved off.</summary>
        public static bool LoadFiner(IDictionary<string, object>? data) => !Off(data, FinerKey);

        public static void SaveFiner(bool on, IDictionary<string, object> data)
        {
            if (!on) data[FinerKey] = false;
        }

        private static bool Off(IDictionary<string, object>? data, string key)
            => data != null && data.TryGetValue(key, out var v) && v is bool b && !b;
    }
}
