using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace BustSquish.Core
{
    /// <summary>Which colliders of the squished character itself may press its breasts: limbs yes, torso no
    /// (otherwise the breast's own and the chest's colliders would dent it permanently).</summary>
    public static class ColliderFilter
    {
        private static readonly Regex Limb = new Regex("Arm|Hand|Elbo|Wrist|Thumb|Index|Middle|Ring|Little|Leg|Knee|Foot|Toe", RegexOptions.Compiled);
        private static readonly Regex Torso = new Regex("Mune|Spine|Kosi|Neck|Head|Hips|Shoulder|BodyTop|Root", RegexOptions.Compiled);

        /// <param name="namesFromColliderUp">The collider's object name, then its parents' names upward.</param>
        public static bool CountsOnOwnCharacter(IReadOnlyList<string> namesFromColliderUp)
        {
            for (int i = 0; i < namesFromColliderUp.Count; i++)
            {
                string n = namesFromColliderUp[i];
                if (Torso.IsMatch(n)) return false;
                if (Limb.IsMatch(n)) return true;
            }
            return false;
        }
    }
}
