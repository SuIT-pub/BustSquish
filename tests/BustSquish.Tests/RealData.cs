using System;
using System.IO;
using Xunit;

namespace BustSquish.Tests
{
    /// <summary>Data recorded from the game (a body mesh, pose recordings) is not part of the public repository: tests
    /// that need it are skipped where tests/BustSquish.Tests/Data is missing.</summary>
    internal static class RealData
    {
        public static bool Present => File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "body_luna.txt"));
        public const string Missing = "needs the game data in tests/BustSquish.Tests/Data (not in the public repository)";
    }

    public sealed class RealDataFactAttribute : FactAttribute
    {
        public RealDataFactAttribute() { if (!RealData.Present) Skip = RealData.Missing; }
    }

    public sealed class RealDataTheoryAttribute : TheoryAttribute
    {
        public RealDataTheoryAttribute() { if (!RealData.Present) Skip = RealData.Missing; }
    }
}
