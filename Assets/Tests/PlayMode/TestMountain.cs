using BikeParkResort.Gameplay;

namespace BikeParkResort.Tests
{
    /// <summary>
    /// The game draws a new mountain every time it starts. The tests need the same one every
    /// time: this one, whose lake can be seen from where the game's view starts.
    /// </summary>
    static class TestMountain
    {
        public const int Seed = 7;

        public static void MakeOn(Mountain mountain) => mountain.Generate(Seed, MountainSettings.Default);
    }
}
