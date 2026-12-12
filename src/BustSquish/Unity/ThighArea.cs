using BustSquish.Core;

namespace BustSquish.Unity
{
    /// <summary>One thigh, hip to just above the knee, all round: dents only, no give-way. One area per side, so a leg
    /// never presses its own thigh but may press the other (see <see cref="LegPress"/>).</summary>
    internal sealed class ThighArea : Area
    {
        public readonly int Side;
        private readonly string _sfx;
        public ThighArea(int side) { Side = side; _sfx = side == 0 ? "_L" : "_R"; }
        public override bool GarmentBone(string bone)
        {
            var b = BaseBone(bone);
            return b.StartsWith("cf_J_LegUp", System.StringComparison.Ordinal) && b.EndsWith(_sfx, System.StringComparison.Ordinal);
        }

        public override AreaKind Kind => AreaKind.Thighs;
        protected override string[] AnchorBones => new[] { "cf_J_LegUp00" + _sfx, "cf_J_LegLow01" + _sfx };

        /// <summary>How far past the thigh's own skin the area reaches across it (world units: 30 mm).</summary>
        private const float Band = 0.3f;

        protected override RegionResult? Select(BodyMesh body) => body.SelectArea(
            n => n.EndsWith(_sfx, System.StringComparison.Ordinal) && (n.StartsWith("cf_J_LegUp0", System.StringComparison.Ordinal) || n.StartsWith("cf_J_LegUpDam_s", System.StringComparison.Ordinal)),
            n => n.StartsWith("cf_J_LegKnee", System.StringComparison.Ordinal) || n.StartsWith("cf_J_LegLow", System.StringComparison.Ordinal)
                || n.StartsWith("cf_J_Kokan", System.StringComparison.Ordinal) || n.StartsWith("cf_J_Ana", System.StringComparison.Ordinal),
            Band);
    }
}
