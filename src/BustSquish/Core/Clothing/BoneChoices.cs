namespace BustSquish.Clothing
{
    /// <summary>A garment the game draws far from where its own bones place it is shaped by another plugin (a skirt
    /// moved as a whole): it is left alone. Its bone copies are updated after us (up to about 3 cm behind in an
    /// animation), so a smaller distance is still a match.</summary>
    public static class BoneChoices
    {
        /// <summary>Mean distance (world units: 50 mm) between the computed and the drawn garment beyond which it is left alone.</summary>
        public const float Tolerance = 0.5f;

        public static bool Keep(float meanWithOwnBones) => meanWithOwnBones <= Tolerance;
    }
}
