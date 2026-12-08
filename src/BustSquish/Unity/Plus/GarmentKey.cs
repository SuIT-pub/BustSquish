#if PLUS
using System.Globalization;
using System.Runtime.CompilerServices;

namespace BustSquish.Plus
{
    /// <summary>The settings key of a garment (see <see cref="GarmentSettings"/>): "guid/id" for a mod garment (its mod's
    /// GUID and its id in the mod, as Sideloader resolved it), the game's id for a game garment. The number the game gives a
    /// mod garment changes as mods come and go; the key does not.</summary>
    internal static class GarmentKey
    {
        /// <summary>ChaListDefine.CategoryNo.fo_top; the clothing slots follow it (fo_bot = 241 .. fo_shoes = 247).</summary>
        private const int FirstClothesCategory = 240;
        private static bool _noSideloader;

        public static string Of(int slot, int id)
        {
            if (!_noSideloader)
            {
                try { var k = Resolved(slot, id); if (k != null) return k; }
                catch (System.Exception e)
                {
                    _noSideloader = true; // missing or changed: game numbers from here on
                    Plugin.Log.LogWarning("Sideloader not usable, clothing settings keyed by the game's numbers: " + e.Message);
                }
            }
            return id.ToString(CultureInfo.InvariantCulture);
        }

        // Own method: if Sideloader is missing, only this fails to compile at run time, inside Of's try.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string? Resolved(int slot, int id)
        {
            var info = Sideloader.AutoResolver.UniversalAutoResolver.TryGetResolutionInfo((AIChara.ChaListDefine.CategoryNo)(FirstClothesCategory + slot), id);
            return info != null && !string.IsNullOrEmpty(info.GUID) ? info.GUID + "/" + info.Slot.ToString(CultureInfo.InvariantCulture) : null;
        }
    }
}
#endif
