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
        /// <summary>Hips this close (10 cm): the other character stands inside this one (a fresh duplicate in Studio).
        /// Its colliders would push the skin every which way; no real pose puts two pelvises there.</summary>
        public const float CoincidentHips = 1f;

        public static bool Coincident(UnityEngine.Vector3 ownHips, UnityEngine.Vector3 otherHips) =>
            (ownHips - otherHips).sqrMagnitude < CoincidentHips * CoincidentHips;

        /// <summary>The game's hit colliders standing for breasts, butt, thighs and hips: they stand out of the skin by up to
        /// 50 mm, and the breast's and butt's hang under the bones the give-way moves. Fitted body shapes stand in for
        /// them when another character presses.</summary>
        public static bool IsBodyHit(string name) =>
            name.StartsWith("cf_hit_Siri", System.StringComparison.Ordinal) || name.StartsWith("cf_hit_Mune", System.StringComparison.Ordinal)
            || name.StartsWith("cf_hit_LegUp", System.StringComparison.Ordinal) || name.StartsWith("cf_hit_Kosi", System.StringComparison.Ordinal);

        /// <summary>Whether <paramref name="shape"/> holds all of <paramref name="area"/>: every corner of the area's box
        /// lies inside it. Such a collider is a backdrop or a volume the character stands in (a skybox sphere, a room
        /// box), not something pressing her: taken as solid it would push every skin point out by Max depth.</summary>
        public static bool Encloses(Shape shape, Box3 area)
        {
            var a = area.Min; var b = area.Max;
            for (int i = 0; i < 8; i++)
            {
                var corner = new UnityEngine.Vector3((i & 1) == 0 ? a.x : b.x, (i & 2) == 0 ? a.y : b.y, (i & 4) == 0 ? a.z : b.z);
                if (!shape.Push(corner, 0f, out _)) return false;
            }
            return true;
        }

        private static readonly Regex ArmOrHand = new Regex("ArmUp|ArmLow|Elbo|Wrist|Hand|Thumb|Index|Middle|Ring|Little", RegexOptions.Compiled);

        /// <summary>True when the first limb bone above the collider is an arm or hand bone (its fitted capsule replaces it).</summary>
        public static bool IsOwnArmOrHand(IReadOnlyList<string> namesFromColliderUp)
        {
            for (int i = 0; i < namesFromColliderUp.Count; i++)
            {
                string n = namesFromColliderUp[i];
                if (Torso.IsMatch(n)) return false;
                if (Limb.IsMatch(n)) return ArmOrHand.IsMatch(n);
            }
            return false;
        }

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
